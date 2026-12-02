using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Infrastructure.Identity;

/// <summary>Real CAPTCHA-style verification, posted against whichever provider
/// BotVerificationOptions.VerifyUrl points at (Cloudflare Turnstile and reCAPTCHA both
/// accept secret+response and return {"success": bool} from the same shape, so one
/// implementation covers either without hardcoding a vendor). Only ever resolved when
/// BotVerificationOptions.Enabled is true (see DependencyInjection.cs's IBotVerificationService
/// factory) - no real VerifyUrl/SecretKey is configured anywhere in this project today, so
/// this never actually runs outside of its own unit tests.
///
/// Fails CLOSED deliberately: a timeout, network error, non-success status code, or
/// malformed response all return false, not true. If this is ever turned on, a verifier
/// outage blocks auth rather than silently letting every attempt through - an explicit
/// trade-off against this threat model, not an oversight.</summary>
public sealed class HttpBotVerificationService : IBotVerificationService
{
    private readonly HttpClient _httpClient;
    private readonly IOptions<BotVerificationOptions> _options;
    private readonly ILogger<HttpBotVerificationService> _logger;

    public HttpBotVerificationService(HttpClient httpClient, IOptions<BotVerificationOptions> options, ILogger<HttpBotVerificationService> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _logger = logger;
    }

    public async Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var options = _options.Value;

        try
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["secret"] = options.SecretKey,
                ["response"] = token,
            });

            using var response = await _httpClient.PostAsync(options.VerifyUrl, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Bot verification provider returned {StatusCode} - treating this attempt as a failure.", response.StatusCode);
                return false;
            }

            var result = await response.Content.ReadFromJsonAsync<VerifyResponse>(cancellationToken);
            return result?.Success ?? false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never logs the secret key or the caller's token - only the fact that the
            // call failed. See this file's own doc comment for why a failure here means
            // "treat as not verified", not "skip the check."
            _logger.LogWarning(ex, "Bot verification call failed - treating this attempt as a failure, not a pass.");
            return false;
        }
    }

    private sealed record VerifyResponse([property: JsonPropertyName("success")] bool Success);
}
