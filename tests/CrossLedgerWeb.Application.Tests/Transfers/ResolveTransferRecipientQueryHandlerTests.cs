using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Application.Transfers;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Transfers;

public class ResolveTransferRecipientQueryHandlerTests
{
    private static readonly Currency Usd = Currency.From("USD");
    private static readonly Currency Pkr = Currency.From("PKR");

    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<IWalletRepository> _wallets = new();

    private readonly UserId _recipientId = UserId.New();
    private readonly UserId _callerId = UserId.New();

    private ResolveTransferRecipientQueryHandler CreateHandler() => new(_identity.Object, _wallets.Object);

    private ResolveTransferRecipientQuery Query(string currency = "USD") =>
        new("recipient@example.com", currency, _callerId);

    [Fact]
    public async Task Handle_returns_the_matching_wallet_and_a_truncated_display_name()
    {
        _identity.Setup(x => x.FindTransferRecipientAsync("recipient@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecipientProfile(_recipientId, "Jane", "Doe"));
        var wallet = new Wallet(WalletId.New(), _recipientId, Usd);
        _wallets.Setup(x => x.ListByOwnerAsync(_recipientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { wallet });

        var result = await CreateHandler().Handle(Query(), CancellationToken.None);

        result.WalletId.Should().Be(wallet.Id);
        result.DisplayName.Should().Be("Jane D.");
    }

    [Fact]
    public async Task Handle_throws_RecipientNotFound_when_no_account_matches_the_email()
    {
        _identity.Setup(x => x.FindTransferRecipientAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RecipientProfile?)null);

        var act = () => CreateHandler().Handle(Query(), CancellationToken.None);

        await act.Should().ThrowAsync<RecipientNotFoundException>();
    }

    [Fact]
    public async Task Handle_throws_RecipientNotFound_when_the_account_has_no_wallet_in_that_currency()
    {
        _identity.Setup(x => x.FindTransferRecipientAsync("recipient@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecipientProfile(_recipientId, "Jane", "Doe"));
        var wallet = new Wallet(WalletId.New(), _recipientId, Usd);
        _wallets.Setup(x => x.ListByOwnerAsync(_recipientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { wallet });

        var act = () => CreateHandler().Handle(Query("PKR"), CancellationToken.None);

        await act.Should().ThrowAsync<RecipientNotFoundException>();
    }

    [Fact]
    public async Task Handle_ignores_a_non_customer_wallet_of_the_right_currency()
    {
        _identity.Setup(x => x.FindTransferRecipientAsync("recipient@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecipientProfile(_recipientId, "Jane", "Doe"));
        var cardWallet = new Wallet(WalletId.New(), _recipientId, Usd, WalletKind.Card);
        _wallets.Setup(x => x.ListByOwnerAsync(_recipientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { cardWallet });

        var act = () => CreateHandler().Handle(Query(), CancellationToken.None);

        await act.Should().ThrowAsync<RecipientNotFoundException>();
    }
}
