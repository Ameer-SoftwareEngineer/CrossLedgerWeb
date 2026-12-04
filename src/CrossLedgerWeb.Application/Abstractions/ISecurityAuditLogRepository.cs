using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>Deliberately its own store rather than routing through IUnitOfWork's
/// batched SaveChanges: RecordAsync persists immediately, so an audit row for a failed
/// login or step-up attempt is durable even though the handler that wrote it goes on to
/// throw and abort the rest of the pipeline.</summary>
public interface ISecurityAuditLogRepository
{
    Task RecordAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken);

    /// <summary>Backs the Admin Console's security log (specification 9).</summary>
    Task<SecurityAuditEventPage> ListRecentAsync(int pageNumber, int pageSize, CancellationToken cancellationToken);

    /// <summary>This user's own history only, newest-first, capped at <paramref name="limit"/> -
    /// VerifyTwoFactorLoginCommandHandler's new-device check and ImpossibleTravelDetector's
    /// "this login vs. the one before it" read both need this; neither needs
    /// ListRecentAsync's global admin-paged shape.</summary>
    Task<IReadOnlyList<SecurityAuditEventOrigin>> ListRecentForUserAsync(
        UserId userId, SecurityEventType eventType, bool succeededOnly, int limit, CancellationToken cancellationToken);

    /// <summary>Every matching event across ALL users in [since, now) - CredentialStuffingDetector,
    /// AdminAnomalyDetector, and ImpossibleTravelDetector's "who logged in at all in this
    /// window" step each group this one differently.</summary>
    Task<IReadOnlyList<SecurityAuditEventOrigin>> ListInWindowAsync(
        IReadOnlyCollection<SecurityEventType> eventTypes, bool? succeeded, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>This user's failed-event count in [since, now) for one event type -
    /// VerifyTwoFactorLoginCommandHandler's lockout check needs only a count, not the
    /// rows themselves, and neither ListRecentForUserAsync (no success/failure filter on
    /// the returned rows) nor ListInWindowAsync (cross-user) fits that shape. Like
    /// ListAsync/ListRecentForUserAsync/ListInWindowAsync (see FraudMonitoringPersistenceTests'
    /// own comment), a DateTimeOffset comparison here doesn't translate under SQLite's EF
    /// provider either - covered instead by VerifyTwoFactorLoginCommandHandlerTests'
    /// mocked-repository lockout cases, not a SQLite persistence test.</summary>
    Task<int> CountFailuresSinceAsync(UserId userId, SecurityEventType eventType, DateTimeOffset since, CancellationToken cancellationToken);
}

public sealed record SecurityAuditEventOrigin(
    UserId? UserId, string Subject, string? IpAddress, string? UserAgent, SecurityEventType EventType, DateTimeOffset OccurredAt);
