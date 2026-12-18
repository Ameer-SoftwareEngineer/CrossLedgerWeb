using CrossLedgerWeb.Domain.Cards;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Cards;

public sealed record CardSummary(
    CardId CardId,
    WalletId CardWalletId,
    Currency Currency,
    CardType CardType,
    string CardholderName,
    string Last4,
    int ExpiryMonth,
    int ExpiryYear,
    CardStatus Status,
    decimal? SpendingLimit,
    decimal Balance,
    DateTimeOffset IssuedAt,
    IReadOnlySet<string> BlockedMerchantCategoryCodes,
    IReadOnlySet<string> AllowedCountries,
    decimal? DailySpendingLimit,
    decimal? MonthlySpendingLimit,
    bool HasPin,
    CardFulfillmentStatus FulfillmentStatus,
    string? ShippingCarrier,
    string? TrackingNumber,
    bool IsActivated,
    CardId? ReplacesCardId,
    SourceOfFunds SourceOfFunds,
    decimal EstimatedGrossAnnualIncome,
    decimal EstimatedNetWorth,
    bool IsActivelyEmployed,
    string? EmployerCompanyName,
    string? JobTitle,
    CardAddress RegisteredAddress,
    CardAddress ShippingAddress);
