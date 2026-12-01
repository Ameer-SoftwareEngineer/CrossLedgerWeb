using CrossLedgerWeb.Domain.Exceptions;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;

namespace CrossLedgerWeb.Domain.Fraud;

/// <summary>An audit record of one fraud/threat-monitoring signal, raised by
/// RunFraudDetectionCycleCommandHandler - mirrors CardAuthorization's PendingManualReview
/// pattern (same append-then-resolve shape, same "make the stuck state queryable and
/// admin-actionable" spirit). Not every flag identifies the same thing: CredentialStuffing
/// only ever has a SourceIpAddress (no single account to blame), ImpossibleTravel and
/// AdminAnomaly only ever have a UserId, and VelocitySpike is the only detector that ever
/// identifies a WalletId at all.</summary>
public sealed class FraudFlag
{
    public FraudFlagId Id { get; }
    public UserId? UserId { get; }
    public WalletId? WalletId { get; }
    public string? SourceIpAddress { get; }
    public FraudFlagType FlagType { get; }
    public FraudFlagSeverity Severity { get; }
    public string Reason { get; }
    public DateTimeOffset RaisedAt { get; }
    public FraudFlagStatus Status { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public UserId? ResolvedByAdminId { get; private set; }
    public string? ResolutionNotes { get; private set; }

    /// <summary>What the detection cycle actually did automatically for this signal -
    /// "WalletFrozen", "TrustedDevicesRevoked", both joined with "+", or null for a
    /// Medium/Low-severity signal that took no action - same spirit as
    /// CardAuthorization.AttemptedCaptureAmount making a stuck state inspectable.</summary>
    public string? AutoActionTaken { get; private set; }

    public FraudFlag(
        FraudFlagId id,
        FraudFlagType flagType,
        FraudFlagSeverity severity,
        string reason,
        DateTimeOffset raisedAt,
        UserId? userId,
        WalletId? walletId,
        string? sourceIpAddress)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A fraud flag requires a reason.", nameof(reason));

        if (userId is null && walletId is null && sourceIpAddress is null)
            throw new ArgumentException("A fraud flag must identify at least a user, a wallet, or a source IP.", nameof(userId));

        Id = id;
        FlagType = flagType;
        Severity = severity;
        Reason = reason;
        RaisedAt = raisedAt;
        UserId = userId;
        WalletId = walletId;
        SourceIpAddress = sourceIpAddress;
        Status = FraudFlagStatus.Open;
    }

    public void RecordAutoAction(string autoActionTaken)
    {
        if (string.IsNullOrWhiteSpace(autoActionTaken))
            throw new ArgumentException("An auto-action description is required.", nameof(autoActionTaken));

        AutoActionTaken = AutoActionTaken is null ? autoActionTaken : $"{AutoActionTaken}+{autoActionTaken}";
    }

    /// <summary>An admin acknowledging an Open flag - deliberately simple, same spirit as
    /// CardAuthorization.ResolveManualReview: no automatic money movement happens here,
    /// unfreezing a wallet (if any) is the caller's explicit, separate choice.</summary>
    public void Resolve(UserId resolvedByAdminId, string? resolutionNotes, DateTimeOffset resolvedAt)
    {
        if (Status != FraudFlagStatus.Open)
            throw new InvalidFraudFlagStateException(Id, Status, "resolve");

        Status = FraudFlagStatus.Resolved;
        ResolvedAt = resolvedAt;
        ResolvedByAdminId = resolvedByAdminId;
        ResolutionNotes = resolutionNotes;
    }
}
