using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Infrastructure.Persistence;
using CrossLedgerWeb.Infrastructure.Repositories;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CrossLedgerWeb.Integration.Tests.Persistence;

// Same SQLite in-memory rationale as WalletPersistenceTests - exercises FraudFlag's
// single-constructor materialization (no complex Money property, so EF binds every
// field through it or via private setters afterward) and the two new
// ISecurityAuditLogRepository reads the fraud-monitoring agent depends on.
public sealed class FraudMonitoringPersistenceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<CrossLedgerWebDbContext> _options;

    public FraudMonitoringPersistenceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<CrossLedgerWebDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task A_fraud_flag_round_trips_every_field_including_nullable_identifiers()
    {
        var flagId = FraudFlagId.New();
        var userId = UserId.New();
        var walletId = WalletId.New();
        var raisedAt = DateTimeOffset.UtcNow;

        await using (var writeContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider))
        {
            var flag = new FraudFlag(
                flagId, FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "6 outbound transfers in 10 minutes",
                raisedAt, userId, walletId, sourceIpAddress: null);
            flag.RecordAutoAction("WalletFrozen");

            new FraudFlagRepository(writeContext).Add(flag);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider);
        var reloaded = await new FraudFlagRepository(readContext).GetByIdAsync(flagId, CancellationToken.None);

        reloaded.Should().NotBeNull();
        reloaded!.UserId.Should().Be(userId);
        reloaded.WalletId.Should().Be(walletId);
        reloaded.SourceIpAddress.Should().BeNull();
        reloaded.Status.Should().Be(FraudFlagStatus.Open);
        reloaded.AutoActionTaken.Should().Be("WalletFrozen");
    }

    [Fact]
    public async Task A_resolved_fraud_flag_round_trips_its_resolution_fields()
    {
        var flagId = FraudFlagId.New();
        var adminId = UserId.New();
        var resolvedAt = DateTimeOffset.UtcNow;

        await using (var writeContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider))
        {
            var flag = new FraudFlag(
                flagId, FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "5 distinct accounts from one IP",
                resolvedAt.AddMinutes(-10), userId: null, walletId: null, sourceIpAddress: "203.0.113.5");
            flag.Resolve(adminId, "confirmed false positive", resolvedAt);

            new FraudFlagRepository(writeContext).Add(flag);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider);
        var reloaded = await new FraudFlagRepository(readContext).GetByIdAsync(flagId, CancellationToken.None);

        reloaded!.Status.Should().Be(FraudFlagStatus.Resolved);
        reloaded.ResolvedByAdminId.Should().Be(adminId);
        reloaded.ResolutionNotes.Should().Be("confirmed false positive");
        reloaded.SourceIpAddress.Should().Be("203.0.113.5");
    }

    [Fact]
    public async Task HasOpenFlagAsync_matches_only_an_open_flag_with_the_exact_same_identity()
    {
        var userId = UserId.New();

        await using (var writeContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider))
        {
            var flag = new FraudFlag(
                FraudFlagId.New(), FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason",
                DateTimeOffset.UtcNow, userId, walletId: null, sourceIpAddress: null);
            new FraudFlagRepository(writeContext).Add(flag);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = new CrossLedgerWebDbContext(_options, TestDataProtection.Provider);
        var repository = new FraudFlagRepository(readContext);

        (await repository.HasOpenFlagAsync(FraudFlagType.ImpossibleTravel, userId, null, null, CancellationToken.None)).Should().BeTrue();
        (await repository.HasOpenFlagAsync(FraudFlagType.VelocitySpike, userId, null, null, CancellationToken.None)).Should().BeFalse();
        (await repository.HasOpenFlagAsync(FraudFlagType.ImpossibleTravel, UserId.New(), null, null, CancellationToken.None)).Should().BeFalse();
    }

    // FraudFlagRepository.ListAsync and both new ISecurityAuditLogRepository reads all
    // order by (or, for ListInWindowAsync, filter alongside) a DateTimeOffset column -
    // EF Core's SQLite provider cannot translate ORDER BY over DateTimeOffset at all
    // (a long-standing, provider-specific gap, not a SQL Server limitation - the real
    // database this runs against in every other environment), and in this EF Core
    // version the same provider also can't translate a captured IReadOnlyCollection<T>
    // .Contains() against a value-converted enum column. Covered instead by the
    // Application-layer handler tests (RunFraudDetectionCycleCommandHandlerTests,
    // the four detector test classes, VerifyTwoFactorLoginCommandHandlerTests), which
    // exercise the exact same filtering/ordering contract against a mocked repository -
    // consistent with this codebase's existing choice to leave the Dapper-based raw-SQL
    // readers (ILedgerEntryReader et al.) with no SQLite integration coverage either.
}
