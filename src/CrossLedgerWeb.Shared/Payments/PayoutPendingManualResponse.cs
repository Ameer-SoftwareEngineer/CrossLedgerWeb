namespace CrossLedgerWeb.Shared.Payments;

public sealed record PayoutPendingManualResponse(
    Guid PayoutId,
    Guid TransferId,
    Guid SourceWalletId,
    string OwnerEmail,
    decimal Amount,
    string CurrencyCode,
    string? LastProviderTried,
    DateTimeOffset UpdatedAt);
