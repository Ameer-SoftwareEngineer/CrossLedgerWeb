namespace CrossLedgerWeb.Shared.Admin;

public sealed record LedgerImbalanceResponse(string CurrencyCode, decimal NetAmount, IReadOnlyList<TransferImbalanceResponse> OffendingTransfers);

public sealed record TransferImbalanceResponse(Guid TransferId, decimal NetAmount);
