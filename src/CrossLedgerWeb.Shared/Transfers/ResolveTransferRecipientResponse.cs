namespace CrossLedgerWeb.Shared.Transfers;

public sealed record ResolveTransferRecipientResponse(Guid WalletId, string DisplayName);
