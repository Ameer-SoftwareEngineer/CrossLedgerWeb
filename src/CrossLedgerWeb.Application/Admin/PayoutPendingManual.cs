using CrossLedgerWeb.Domain.Payments;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Admin;

public sealed record PayoutPendingManual(
    PayoutId PayoutId,
    TransferId TransferId,
    WalletId SourceWalletId,
    string OwnerEmail,
    decimal Amount,
    string CurrencyCode,
    ProviderCode? LastProviderTried,
    DateTimeOffset UpdatedAt);
