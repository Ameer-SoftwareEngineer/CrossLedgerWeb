using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ResolveFraudFlagCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId AdminUserId = UserId.New();
    private static readonly UserId Owner = UserId.New();

    private readonly Mock<IFraudFlagRepository> _fraudFlags = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    public ResolveFraudFlagCommandHandlerTests() => _clock.Setup(x => x.UtcNow).Returns(Now);

    private ResolveFraudFlagCommandHandler CreateHandler() =>
        new(_fraudFlags.Object, _wallets.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    private static FraudFlag NewOpenFlag(WalletId? walletId = null) =>
        new(FraudFlagId.New(), FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "reason", Now.AddMinutes(-5), Owner, walletId, null);

    [Fact]
    public async Task Handle_resolves_an_open_flag_and_logs_who_resolved_it()
    {
        var flag = NewOpenFlag();
        _fraudFlags.Setup(x => x.GetByIdAsync(flag.Id, It.IsAny<CancellationToken>())).ReturnsAsync(flag);

        await CreateHandler().Handle(new ResolveFraudFlagCommand(flag.Id, AdminUserId, "false positive", UnfreezeWallet: false), CancellationToken.None);

        flag.Status.Should().Be(FraudFlagStatus.Resolved);
        flag.ResolvedByAdminId.Should().Be(AdminUserId);
        flag.ResolutionNotes.Should().Be("false positive");
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == AdminUserId && e.EventType == SecurityEventType.FraudFlagResolved && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_the_flag_does_not_exist()
    {
        _fraudFlags.Setup(x => x.GetByIdAsync(It.IsAny<FraudFlagId>(), It.IsAny<CancellationToken>())).ReturnsAsync((FraudFlag?)null);

        var act = () => CreateHandler().Handle(new ResolveFraudFlagCommand(FraudFlagId.New(), AdminUserId, null, false), CancellationToken.None);

        await act.Should().ThrowAsync<FraudFlagNotFoundException>();
    }

    [Fact]
    public async Task Handle_unfreezes_the_wallet_when_requested_and_the_flag_identifies_one()
    {
        var walletId = WalletId.New();
        var wallet = new Wallet(walletId, Owner, Currency.From("USD"), WalletKind.Customer);
        wallet.Freeze("fraud review", Now.AddMinutes(-5));
        var flag = NewOpenFlag(walletId);
        _fraudFlags.Setup(x => x.GetByIdAsync(flag.Id, It.IsAny<CancellationToken>())).ReturnsAsync(flag);
        _wallets.Setup(x => x.GetByIdAsync(walletId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        await CreateHandler().Handle(new ResolveFraudFlagCommand(flag.Id, AdminUserId, null, UnfreezeWallet: true), CancellationToken.None);

        wallet.Status.Should().Be(WalletStatus.Active);
    }

    [Fact]
    public async Task Handle_does_not_unfreeze_the_wallet_unless_explicitly_requested()
    {
        var walletId = WalletId.New();
        var wallet = new Wallet(walletId, Owner, Currency.From("USD"), WalletKind.Customer);
        wallet.Freeze("fraud review", Now.AddMinutes(-5));
        var flag = NewOpenFlag(walletId);
        _fraudFlags.Setup(x => x.GetByIdAsync(flag.Id, It.IsAny<CancellationToken>())).ReturnsAsync(flag);
        _wallets.Setup(x => x.GetByIdAsync(walletId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        await CreateHandler().Handle(new ResolveFraudFlagCommand(flag.Id, AdminUserId, null, UnfreezeWallet: false), CancellationToken.None);

        wallet.Status.Should().Be(WalletStatus.Frozen);
    }
}
