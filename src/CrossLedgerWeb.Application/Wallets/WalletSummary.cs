using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;

namespace CrossLedgerWeb.Application.Wallets;

public sealed record WalletSummary(
    WalletId WalletId, Currency Currency, Money Balance, WalletStatus Status, DateTimeOffset? FrozenAt, string? FrozenReason);
