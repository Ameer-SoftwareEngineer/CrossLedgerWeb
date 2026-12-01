namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>Best-effort, coarse country-level IP geolocation for ImpossibleTravelDetector -
/// never a precise location, never an SLA, and never called from a latency-sensitive
/// request path (only from the fraud-monitoring background cycle). Never throws: a failed
/// or throttled lookup returns null, and the detector simply skips that signal for this
/// tick rather than treating "unknown" as "safe" or "suspicious."</summary>
public interface IGeoIpLookupService
{
    Task<string?> LookupCountryAsync(string ipAddress, CancellationToken cancellationToken);
}
