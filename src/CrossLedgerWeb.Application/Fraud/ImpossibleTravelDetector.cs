using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Flags a user whose current and immediately-prior successful login came from
/// different countries closer together in time than physically plausible. Deliberately
/// coarse (country-level only, no real distance/speed calculation) and structurally
/// cannot fire for a loopback/private IP (IGeoIpLookupService returns null for those) -
/// this never fires in local dev, only against a real client IP.</summary>
public sealed class ImpossibleTravelDetector : IFraudDetector
{
    private static readonly SecurityEventType[] LoginEventTypes = [SecurityEventType.TwoFactorChallenge];

    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IGeoIpLookupService _geoIp;
    private readonly IOptions<FraudDetectionOptions> _options;

    public ImpossibleTravelDetector(ISecurityAuditLogRepository auditLog, IGeoIpLookupService geoIp, IOptions<FraudDetectionOptions> options)
    {
        _auditLog = auditLog;
        _geoIp = geoIp;
        _options = options;
    }

    public async Task<IReadOnlyList<FraudSignal>> DetectAsync(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var loginsInWindow = await _auditLog.ListInWindowAsync(LoginEventTypes, succeeded: true, since, cancellationToken);
        var usersToCheck = loginsInWindow.Where(e => e.UserId is not null).Select(e => e.UserId!.Value).Distinct().ToList();
        if (usersToCheck.Count == 0)
            return [];

        var windowThreshold = TimeSpan.FromHours(_options.Value.ImpossibleTravelWindowHours);
        var signals = new List<FraudSignal>();

        foreach (var userId in usersToCheck)
        {
            var recentLogins = await _auditLog.ListRecentForUserAsync(
                userId, SecurityEventType.TwoFactorChallenge, succeededOnly: true, limit: 2, cancellationToken);
            if (recentLogins.Count < 2)
                continue;

            var current = recentLogins[0];
            var previous = recentLogins[1];
            if (current.IpAddress is null || previous.IpAddress is null)
                continue;

            var elapsed = current.OccurredAt - previous.OccurredAt;
            if (elapsed > windowThreshold)
                continue;

            var currentCountry = await _geoIp.LookupCountryAsync(current.IpAddress, cancellationToken);
            var previousCountry = await _geoIp.LookupCountryAsync(previous.IpAddress, cancellationToken);
            if (currentCountry is null || previousCountry is null || currentCountry == previousCountry)
                continue;

            signals.Add(new FraudSignal(
                FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High,
                $"Logins from {previousCountry} and {currentCountry} only {elapsed.TotalMinutes:F0} minutes apart.",
                userId, WalletId: null, SourceIpAddress: current.IpAddress));
        }

        return signals;
    }
}
