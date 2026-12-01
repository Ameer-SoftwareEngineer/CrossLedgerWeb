using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Flags one IP address trying many distinct accounts' passwords in the window -
/// counts distinct Subject (the attempted email), not UserId, since a guessed email that
/// matches no real account has no UserId but is still part of the same attack pattern.</summary>
public sealed class CredentialStuffingDetector : IFraudDetector
{
    private static readonly SecurityEventType[] FailedLoginEventTypes = [SecurityEventType.LoginPassword];

    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IOptions<FraudDetectionOptions> _options;

    public CredentialStuffingDetector(ISecurityAuditLogRepository auditLog, IOptions<FraudDetectionOptions> options)
    {
        _auditLog = auditLog;
        _options = options;
    }

    public async Task<IReadOnlyList<FraudSignal>> DetectAsync(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var failures = await _auditLog.ListInWindowAsync(FailedLoginEventTypes, succeeded: false, since, cancellationToken);
        if (failures.Count == 0)
            return [];

        var threshold = _options.Value.CredentialStuffingDistinctAccounts;
        var signals = new List<FraudSignal>();

        foreach (var group in failures.Where(f => f.IpAddress is not null).GroupBy(f => f.IpAddress))
        {
            var distinctAccounts = group.Select(f => f.Subject).Distinct().Count();
            if (distinctAccounts < threshold)
                continue;

            signals.Add(new FraudSignal(
                FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium,
                $"{distinctAccounts} distinct accounts guessed from {group.Key} in the last {(now - since).TotalMinutes:F0} minutes.",
                UserId: null, WalletId: null, SourceIpAddress: group.Key));
        }

        return signals;
    }
}
