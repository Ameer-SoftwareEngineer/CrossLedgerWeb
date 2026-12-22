using MediatR;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>Empty result means the ledger is healthy - every currency's entries sum to
/// zero (specification 2.1, 4.1's usp_ReconcileLedger).</summary>
public sealed record ReconcileLedgerQuery : IRequest<IReadOnlyList<LedgerImbalance>>;

/// <summary>OffendingTransfers is the actual lead: every legitimate transfer's own
/// entries sum to zero per currency (LedgerInvariants.AssertZeroSumPerCurrency, enforced
/// at posting time), so a currency-wide imbalance is always traceable to one or more
/// specific transfers whose own entries don't net to zero - an admin can go straight to
/// those transfers' ledger entries instead of only knowing a currency, somewhere, is off
/// by some amount.</summary>
public sealed record LedgerImbalance(string CurrencyCode, decimal NetAmount, IReadOnlyList<TransferImbalance> OffendingTransfers);

public sealed record TransferImbalance(Guid TransferId, decimal NetAmount);
