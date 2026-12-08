using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Flags one admin whose action count in the window is unusually high - a signal
/// against insider misuse (a compromised or malicious admin account), not against an
/// external attacker. UserId on these events is the ACTING admin, exactly as
/// SecurityEventType's own doc comment on the admin-action block describes.</summary>
public sealed class AdminAnomalyDetector : IFraudDetector
{
    private static readonly SecurityEventType[] AdminActionEventTypes =
    [
        SecurityEventType.RoleChanged,
        SecurityEventType.RegistrationApproved,
        SecurityEventType.RegistrationRejected,
        SecurityEventType.CardRequestApproved,
        SecurityEventType.CardRequestRejected,
        SecurityEventType.ManualTransferPosted,
        SecurityEventType.ManualReviewResolved,
        SecurityEventType.CardMarkedShipped,
        SecurityEventType.CardMarkedDelivered,
        SecurityEventType.WebAuthnCredentialRegistered,
        SecurityEventType.WebAuthnCredentialRemoved,
    ];

    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IOptions<FraudDetectionOptions> _options;

    public AdminAnomalyDetector(ISecurityAuditLogRepository auditLog, IOptions<FraudDetectionOptions> options)
    {
        _auditLog = auditLog;
        _options = options;
    }

    public async Task<IReadOnlyList<FraudSignal>> DetectAsync(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var actions = await _auditLog.ListInWindowAsync(AdminActionEventTypes, succeeded: null, since, cancellationToken);
        if (actions.Count == 0)
            return [];

        var threshold = _options.Value.AdminAnomalyActionCount;
        var signals = new List<FraudSignal>();

        foreach (var group in actions.Where(a => a.UserId is not null).GroupBy(a => a.UserId!.Value))
        {
            var count = group.Count();
            if (count < threshold)
                continue;

            signals.Add(new FraudSignal(
                FraudFlagType.AdminAnomaly, FraudFlagSeverity.Medium,
                $"{count} admin actions by one account in the last {(now - since).TotalMinutes:F0} minutes.",
                group.Key, WalletId: null, SourceIpAddress: null));
        }

        return signals;
    }
}
