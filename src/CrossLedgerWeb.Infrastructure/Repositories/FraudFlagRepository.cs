using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrossLedgerWeb.Infrastructure.Repositories;

public sealed class FraudFlagRepository : IFraudFlagRepository
{
    private readonly CrossLedgerWebDbContext _db;

    public FraudFlagRepository(CrossLedgerWebDbContext db)
    {
        _db = db;
    }

    public Task<FraudFlag?> GetByIdAsync(FraudFlagId id, CancellationToken cancellationToken) =>
        _db.FraudFlags.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<bool> HasOpenFlagAsync(
        FraudFlagType flagType, UserId? userId, WalletId? walletId, string? sourceIpAddress, CancellationToken cancellationToken) =>
        _db.FraudFlags.AnyAsync(f =>
            f.Status == FraudFlagStatus.Open &&
            f.FlagType == flagType &&
            f.UserId == userId &&
            f.WalletId == walletId &&
            f.SourceIpAddress == sourceIpAddress,
            cancellationToken);

    public async Task<FraudFlagPage> ListAsync(int pageNumber, int pageSize, FraudFlagStatus? status, CancellationToken cancellationToken)
    {
        var query = _db.FraudFlags.AsNoTracking().AsQueryable();
        if (status is { } s)
            query = query.Where(f => f.Status == s);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(f => f.RaisedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new FraudFlagPage(items, totalCount, pageNumber, pageSize);
    }

    public void Add(FraudFlag flag) => _db.FraudFlags.Add(flag);
}
