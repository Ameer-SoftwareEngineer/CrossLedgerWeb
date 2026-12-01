using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CrossLedgerWeb.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CrossLedgerWeb.Infrastructure.Fraud;

/// <summary>Backs ImpossibleTravelDetector with ip-api.com's free, keyless tier (no API
/// key configured anywhere in this project, ~45 req/min) - coarse country-level only, no
/// SLA, and never called from a latency-sensitive request path (only from the
/// fraud-monitoring background cycle). Deliberately simpler than
/// ResilientExchangeRateProvider's Polly-based composition: a single try/catch plus a
/// day-long IMemoryCache entry is enough for a best-effort heuristic at this call volume -
/// an offline IP-range dataset was considered and rejected as strictly more moving parts
/// (bundling and keeping a database current) for a feature this deliberately best-effort.
/// Private/loopback addresses (always the case in local dev, since
/// HttpRequestContextAccessor reads straight off the connection) are skipped before any
/// network call - ip-api.com has no useful answer for those anyway.</summary>
public sealed class IpApiGeoIpLookupService : IGeoIpLookupService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly ILogger<IpApiGeoIpLookupService> _logger;

    public IpApiGeoIpLookupService(HttpClient httpClient, IMemoryCache cache, ILogger<IpApiGeoIpLookupService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _logger = logger;
    }

    public async Task<string?> LookupCountryAsync(string ipAddress, CancellationToken cancellationToken)
    {
        if (!IPAddress.TryParse(ipAddress, out var parsed) || IsPrivateOrLoopback(parsed))
            return null;

        var cacheKey = $"geoip:{ipAddress}";
        if (_cache.TryGetValue(cacheKey, out string? cached))
            return cached;

        try
        {
            var response = await _httpClient.GetFromJsonAsync<IpApiResponse>($"json/{ipAddress}?fields=status,countryCode", cancellationToken);
            var countryCode = response?.Status == "success" ? response.CountryCode : null;

            _cache.Set(cacheKey, countryCode, CacheTtl);
            return countryCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "GeoIP lookup failed for {IpAddress} - skipping this signal for this detection cycle.", ipAddress);
            return null;
        }
    }

    private static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
            return true;

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    private sealed record IpApiResponse(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("countryCode")] string? CountryCode);
}
