namespace CrossLedgerWeb.Shared.Wallets;

public sealed record WalletSummaryResponse(
    Guid WalletId, string Currency, decimal Balance, string Status, DateTimeOffset? FrozenAt, string? FrozenReason);
