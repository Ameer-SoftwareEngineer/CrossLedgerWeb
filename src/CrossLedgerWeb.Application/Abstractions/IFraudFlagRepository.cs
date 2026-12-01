using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

public interface IFraudFlagRepository
{
    Task<FraudFlag?> GetByIdAsync(FraudFlagId id, CancellationToken cancellationToken);

    /// <summary>The dedup/checkpoint substitute for RunFraudDetectionCycleCommandHandler:
    /// true if an Open flag of this exact type+identity already exists, so a detection
    /// cycle whose lookback window overlaps the previous one's never re-raises the same
    /// signal. At least one of userId/walletId/sourceIpAddress must be non-null - whichever
    /// one the calling detector actually identified.</summary>
    Task<bool> HasOpenFlagAsync(
        FraudFlagType flagType, UserId? userId, WalletId? walletId, string? sourceIpAddress, CancellationToken cancellationToken);

    Task<FraudFlagPage> ListAsync(int pageNumber, int pageSize, FraudFlagStatus? status, CancellationToken cancellationToken);

    /// <summary>Stages a new flag for insertion - committed by UnitOfWorkBehavior's
    /// SaveChanges, or (inside RunFraudDetectionCycleCommandHandler) by an explicit
    /// per-signal SaveChangesAsync call.</summary>
    void Add(FraudFlag flag);
}

public sealed record FraudFlagPage(IReadOnlyList<FraudFlag> Items, int TotalCount, int PageNumber, int PageSize);
