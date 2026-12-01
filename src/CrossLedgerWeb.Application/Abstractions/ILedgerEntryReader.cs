using CrossLedgerWeb.Application.Ledger;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>A transfer's four entries span up to four different wallets - crossing the
/// Wallet aggregate's own boundary (CrossLedgerWebDbContext deliberately exposes no
/// DbSet&lt;LedgerEntry&gt; - it's reached only through Wallet.Entries). Reading across
/// that boundary is exactly the set-based case specification 4's decision rule reserves
/// for Dapper rather than EF Core.</summary>
public interface ILedgerEntryReader
{
    Task<IReadOnlyList<LedgerEntryDetail>> GetByTransferIdAsync(TransferId transferId, CancellationToken cancellationToken);

    /// <summary>Every outbound (Debit) entry posted at/after <paramref name="since"/>,
    /// restricted to Customer-kind wallets only - VelocitySpikeDetector's own read.
    /// SystemClearing/PayoutReserve/MerchantSettlement wallets legitimately move money on
    /// every single transfer and would swamp any threshold, and Card-kind wallets are
    /// deliberately excluded too (freezing one could let an uncaught WalletFrozenException
    /// escape the Stripe capture webhook path - see RunFraudDetectionCycleCommandHandler's
    /// own doc comment).</summary>
    Task<IReadOnlyList<OutboundLedgerActivity>> ListOutboundActivitySinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
}

public sealed record OutboundLedgerActivity(WalletId WalletId, UserId OwnerId, decimal Amount, string CurrencyCode, DateTimeOffset PostedAt);
