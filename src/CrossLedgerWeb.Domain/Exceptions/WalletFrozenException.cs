using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class WalletFrozenException : DomainException
{
    public WalletId WalletId { get; }
    public string? Reason { get; }

    public WalletFrozenException(WalletId walletId, string? reason)
        : base($"Wallet {walletId} is frozen and cannot be debited.")
    {
        WalletId = walletId;
        Reason = reason;
    }
}
