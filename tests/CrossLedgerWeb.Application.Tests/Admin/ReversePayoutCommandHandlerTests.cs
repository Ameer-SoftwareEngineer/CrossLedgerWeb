using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Payments;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ReversePayoutCommandHandlerTests
{
    private static readonly Currency Usd = Currency.From("USD");
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId AdminUserId = UserId.New();

    private readonly Mock<IPayoutRepository> _payouts = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IPayoutReserveWalletResolver> _reserveWallets = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    private readonly Wallet _sourceWallet;
    private readonly Wallet _reserveWallet;
    private readonly Payout _payout;

    public ReversePayoutCommandHandlerTests()
    {
        _sourceWallet = new Wallet(WalletId.New(), UserId.New(), Usd);
        _sourceWallet.Credit(new Money(100m, Usd), TransferId.New(), Now.AddHours(-2));
        _reserveWallet = new Wallet(WalletId.New(), UserId.New(), Usd, WalletKind.PayoutReserve);

        var (payout, _) = PayoutReserver.Reserve(
            PayoutId.New(), TransferId.New(), _sourceWallet, _reserveWallet, new Money(100m, Usd), Now.AddHours(-1));
        payout.MarkPendingManual();
        _payout = payout;

        _payouts.Setup(x => x.GetByIdAsync(_payout.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_payout);
        _wallets.Setup(x => x.GetByIdAsync(_sourceWallet.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_sourceWallet);
        _reserveWallets.Setup(x => x.GetPayoutReserveWalletAsync(Usd, It.IsAny<CancellationToken>())).ReturnsAsync(_reserveWallet);
        _clock.Setup(x => x.UtcNow).Returns(Now);
    }

    private ReversePayoutCommandHandler CreateHandler() =>
        new(_payouts.Object, _wallets.Object, _reserveWallets.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task Handle_reverses_the_reservation_and_credits_the_customers_wallet_back()
    {
        await CreateHandler().Handle(new ReversePayoutCommand(_payout.Id, AdminUserId), CancellationToken.None);

        _payout.State.Should().Be(PayoutState.Reversed);
        _sourceWallet.Balance.Should().Be(new Money(100m, Usd));
        _reserveWallet.Balance.Should().Be(new Money(0m, Usd));
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == AdminUserId && e.EventType == SecurityEventType.PayoutManuallyReversed && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_the_payout_does_not_exist()
    {
        _payouts.Setup(x => x.GetByIdAsync(It.IsAny<PayoutId>(), It.IsAny<CancellationToken>())).ReturnsAsync((Payout?)null);

        var act = () => CreateHandler().Handle(new ReversePayoutCommand(PayoutId.New(), AdminUserId), CancellationToken.None);

        await act.Should().ThrowAsync<PayoutNotFoundException>();
    }
}
