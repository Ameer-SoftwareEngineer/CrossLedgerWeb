using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Admin;

public class ListFraudFlagsQueryHandlerTests
{
    private readonly Mock<IFraudFlagRepository> _fraudFlags = new();
    private readonly Mock<IUserAdminService> _userAdmin = new();
    private readonly Mock<IWalletRepository> _wallets = new();

    private ListFraudFlagsQueryHandler CreateHandler() => new(_fraudFlags.Object, _userAdmin.Object, _wallets.Object);

    [Fact]
    public async Task Handle_defaults_an_invalid_page_number_and_size()
    {
        var expected = new FraudFlagPage(Array.Empty<FraudFlag>(), 0, 1, 20);
        _fraudFlags.Setup(x => x.ListAsync(1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(PageNumber: 0, PageSize: -5, Status: null), CancellationToken.None);

        result.TotalCount.Should().Be(0);
        result.PageNumber.Should().Be(1);
        result.PageSize.Should().Be(20);
        result.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_returns_empty_without_resolving_emails_or_wallets_when_nothing_is_flagged()
    {
        var expected = new FraudFlagPage(Array.Empty<FraudFlag>(), 0, 2, 10);
        _fraudFlags.Setup(x => x.ListAsync(2, 10, FraudFlagStatus.Open, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(2, 10, FraudFlagStatus.Open), CancellationToken.None);

        result.Items.Should().BeEmpty();
        _userAdmin.Verify(x => x.ListUsersAsync(It.IsAny<CancellationToken>()), Times.Never);
        _wallets.Verify(x => x.GetOwnershipAsync(It.IsAny<WalletId>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_resolves_the_flagged_users_email_and_the_resolving_admins_email_and_the_wallets_currency()
    {
        var userId = UserId.New();
        var adminId = UserId.New();
        var walletId = WalletId.New();

        var flag = new FraudFlag(
            FraudFlagId.New(), FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "5 outbound transfers in 10 minutes.",
            DateTimeOffset.UtcNow, userId, walletId, sourceIpAddress: null);
        flag.Resolve(adminId, "Confirmed with customer.", DateTimeOffset.UtcNow);

        var page = new FraudFlagPage(new[] { flag }, 1, 1, 20);
        _fraudFlags.Setup(x => x.ListAsync(1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(page);
        _userAdmin.Setup(x => x.ListUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[]
        {
            new UserSummary(userId, "flagged-customer@example.com", Array.Empty<string>(), IsLockedOut: false),
            new UserSummary(adminId, "admin@example.com", new[] { "Admin" }, IsLockedOut: false),
        });
        _wallets.Setup(x => x.GetOwnershipAsync(walletId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WalletOwnership(userId, Currency.From("USD")));

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(1, 20, null), CancellationToken.None);

        var enriched = result.Items.Should().ContainSingle().Subject;
        enriched.UserEmail.Should().Be("flagged-customer@example.com");
        enriched.ResolvedByAdminEmail.Should().Be("admin@example.com");
        enriched.WalletCurrencyCode.Should().Be("USD");
    }

    [Fact]
    public async Task Handle_leaves_wallet_currency_null_when_the_flag_carries_no_wallet_id()
    {
        var userId = UserId.New();
        var flag = new FraudFlag(
            FraudFlagId.New(), FraudFlagType.ImpossibleTravel, FraudFlagSeverity.Medium, "Logins 2 minutes apart from different countries.",
            DateTimeOffset.UtcNow, userId, walletId: null, sourceIpAddress: null);

        var page = new FraudFlagPage(new[] { flag }, 1, 1, 20);
        _fraudFlags.Setup(x => x.ListAsync(1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(page);
        _userAdmin.Setup(x => x.ListUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[]
        {
            new UserSummary(userId, "flagged-customer@example.com", Array.Empty<string>(), IsLockedOut: false),
        });

        var result = await CreateHandler().Handle(new ListFraudFlagsQuery(1, 20, null), CancellationToken.None);

        var enriched = result.Items.Should().ContainSingle().Subject;
        enriched.WalletCurrencyCode.Should().BeNull();
        _wallets.Verify(x => x.GetOwnershipAsync(It.IsAny<WalletId>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
