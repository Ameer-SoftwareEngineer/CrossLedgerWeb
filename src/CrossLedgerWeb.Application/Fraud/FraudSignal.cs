using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>What one IFraudDetector found - not yet a FraudFlag (that's
/// RunFraudDetectionCycleCommandHandler's job, after the dedup check).</summary>
public sealed record FraudSignal(
    FraudFlagType FlagType, FraudFlagSeverity Severity, string Reason, UserId? UserId, WalletId? WalletId, string? SourceIpAddress);
