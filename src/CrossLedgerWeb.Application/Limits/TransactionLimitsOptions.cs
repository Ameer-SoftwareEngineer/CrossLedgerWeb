namespace CrossLedgerWeb.Application.Limits;

/// <summary>Lives in Application, not Infrastructure, for the same reason
/// FraudDetectionOptions does (see its own doc comment) - the validators that need these
/// values are all Application-layer; Infrastructure still binds this exact type via
/// services.Configure against the same "Limits" section Limits:RollingTransferLimitPerDay
/// already reads directly off IConfiguration (TransferLimitsReader) - two different
/// readers of the same section, nothing unusual about that.</summary>
public sealed class TransactionLimitsOptions
{
    public const string SectionName = "Limits";

    /// <summary>A hard per-transaction ceiling for retail money movement (transfers,
    /// payouts, card top-ups, card purchases, admin manual transfer) - independent of
    /// Limits:RollingTransferLimitPerDay's rolling daily aggregate, and independent of
    /// StepUpAbove's step-up challenge threshold. Catches the single-transaction case
    /// those two don't: a transfer large enough to be a typo or a drained account in one
    /// shot, even on a customer's very first transaction of the day.</summary>
    public decimal MaxTransactionAmount { get; set; } = 100_000m;

    /// <summary>OTC desk requests already start at CreateOtcRequestCommandValidator.MinimumAmount
    /// (10,000) specifically because they're large, negotiated trades - so they need
    /// their own, higher ceiling rather than sharing MaxTransactionAmount.</summary>
    public decimal MaxOtcTransactionAmount { get; set; } = 5_000_000m;
}
