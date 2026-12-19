using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.Payments;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ListPayoutsPendingManualQueryHandlerTests
{
    private static readonly Currency Usd = Currency.From("USD");
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<IPayoutRepository> _payouts = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IUserAdminService> _userAdmin = new();

    private ListPayoutsPendingManualQueryHandler CreateHandler() => new(_payouts.Object, _wallets.Object, _userAdmin.Object);

    [Fact]
    public async Task Handle_resolves_the_owners_email_from_the_source_wallet()
    {
        var owner = UserId.New();
        var sourceWallet = new Wallet(WalletId.New(), owner, Usd);
        sourceWallet.Credit(new Money(250m, Usd), TransferId.New(), Now.AddHours(-1));
        var reserveWallet = new Wallet(WalletId.New(), UserId.New(), Usd, WalletKind.PayoutReserve);
        var (payout, _) = PayoutReserver.Reserve(
            PayoutId.New(), TransferId.New(), sourceWallet, reserveWallet, new Money(250m, Usd), Now);
        payout.MarkPendingManual();

        _payouts.Setup(x => x.ListPendingManualAsync(It.IsAny<CancellationToken>())).ReturnsAsync([payout]);
        _wallets.Setup(x => x.GetByIdAsync(sourceWallet.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sourceWallet);
        _userAdmin.Setup(x => x.ListUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new UserSummary(owner, "owner@example.com", ["Customer"], false)]);

        var result = await CreateHandler().Handle(new ListPayoutsPendingManualQuery(), CancellationToken.None);

        result.Should().ContainSingle();
        result[0].OwnerEmail.Should().Be("owner@example.com");
        result[0].PayoutId.Should().Be(payout.Id);
        result[0].Amount.Should().Be(250m);
        result[0].CurrencyCode.Should().Be("USD");
    }

    [Fact]
    public async Task Handle_returns_empty_without_calling_user_admin_when_nothing_is_pending()
    {
        _payouts.Setup(x => x.ListPendingManualAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<Payout>());

        var result = await CreateHandler().Handle(new ListPayoutsPendingManualQuery(), CancellationToken.None);

        result.Should().BeEmpty();
        _userAdmin.Verify(x => x.ListUsersAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
