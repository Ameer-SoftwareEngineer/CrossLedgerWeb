using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class InvalidWalletStateException : DomainException
{
    public WalletId WalletId { get; }
    public WalletStatus ActualStatus { get; }
    public string AttemptedAction { get; }

    public InvalidWalletStateException(WalletId walletId, WalletStatus actualStatus, string attemptedAction)
        : base($"Cannot {attemptedAction} wallet {walletId} - it is {actualStatus}.")
    {
        WalletId = walletId;
        ActualStatus = actualStatus;
        AttemptedAction = attemptedAction;
    }
}
