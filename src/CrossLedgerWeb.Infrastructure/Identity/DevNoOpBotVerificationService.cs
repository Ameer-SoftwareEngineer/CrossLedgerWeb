using CrossLedgerWeb.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace CrossLedgerWeb.Infrastructure.Identity;

/// <summary>No CAPTCHA-style provider (Turnstile, reCAPTCHA, or otherwise) is configured
/// anywhere in this project, so there is nothing to actually verify against - this always
/// passes, the same dev-only transparency as DevLogEmailSender/DevLogSmsSender. Selected
/// whenever BotVerificationOptions.Enabled is false (the default today), mirroring
/// ICardIssuer's UseStripe selection in DependencyInjection.cs. Swapping in a real provider
/// later only means setting Enabled/VerifyUrl/SecretKey - HttpBotVerificationService is
/// already built and takes over automatically.</summary>
public sealed class DevNoOpBotVerificationService : IBotVerificationService
{
    private readonly ILogger<DevNoOpBotVerificationService> _logger;

    public DevNoOpBotVerificationService(ILogger<DevNoOpBotVerificationService> logger)
    {
        _logger = logger;
    }

    public Task<bool> VerifyAsync(string? token, CancellationToken cancellationToken)
    {
        _logger.LogDebug("[DEV BOT VERIFICATION - no real provider configured] Always passing.");
        return Task.FromResult(true);
    }
}
