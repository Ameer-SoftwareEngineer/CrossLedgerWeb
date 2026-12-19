using CrossLedgerWeb.Shared.Auth;

namespace CrossLedgerWeb.Shared.Payments;

/// <summary>Wire contract for POST /api/v1/payouts. The idempotency key travels as the
/// Idempotency-Key header (specification 2.3), not a body field - same convention as
/// CreateTransferRequest. Preference is "Standard" or "Priority" on the wire. A payout
/// sends money off-platform entirely, so it gets the same [RequireStepUp] threshold gate
/// as a high-value transfer or OTC accept.</summary>
public sealed record CreatePayoutRequest(
    Guid SourceWalletId,
    string TargetCurrency,
    string DestinationCountry,
    decimal Amount,
    string Preference)
    : IStepUpAmountSource
{
    decimal IStepUpAmountSource.StepUpAmount => Amount;
}

public sealed record PayoutResponse(
    Guid PayoutId,
    Guid TransferId,
    string State,
    string? ProviderCode,
    string? ProviderReference);
