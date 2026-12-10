using System.Net;
using System.Net.Http.Json;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fx;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using CrossLedgerWeb.Shared.Transfers;
using CrossLedgerWeb.Shared.Wallets;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CrossLedgerWeb.Integration.Tests.Security;

/// <summary>End-to-end proof of the send-to-another-customer flow: CreateTransferCommandHandler
/// already leaves the target wallet un-ownership-checked by design (it's "shared like an
/// account number"), so the only new surface this adds is resolve-recipient. This proves
/// the whole loop against the real HTTP pipeline - resolve a real second customer by email,
/// then actually pay their resolved wallet and see their balance move - not just that the
/// pieces compile. Mirrors IdorRegressionTests' seeding helpers. Needs a real SQL Server
/// (LocalDB) - skipped wherever LocalDB isn't reachable, same as that file.</summary>
public sealed class SendToAnotherCustomerTests : IClassFixture<CrossLedgerApiFactory>, IAsyncLifetime
{
    private readonly CrossLedgerApiFactory _factory;
    private HttpClient _client = null!;
    private string _senderToken = null!;
    private Guid _sourceWalletId;

    public SendToAnotherCustomerTests(CrossLedgerApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateApiClient();

        var (_, senderToken) = await _factory.CreateApprovedCustomerAsync($"sender-{Guid.NewGuid():N}@example.com");
        _senderToken = senderToken;

        var walletResponse = await AsSender().PostAsJsonAsync("/api/v1/wallets", new CreateWalletRequest("USD"));
        walletResponse.EnsureSuccessStatusCode();
        var wallet = await walletResponse.Content.ReadFromJsonAsync<CreateWalletResponse>();
        _sourceWalletId = wallet!.WalletId;

        using var scope = _factory.Services.CreateScope();
        var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var sourceWallet = await wallets.GetByIdAsync(new WalletId(_sourceWalletId), CancellationToken.None);
        sourceWallet!.Credit(new Money(100m, Currency.From("USD")), TransferId.New(), DateTimeOffset.UtcNow);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient AsSender()
    {
        _client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _senderToken);
        return _client;
    }

    private async Task<Guid> CreateRecipientWalletAsync(string email, string currencyCode)
    {
        var (recipientId, _) = await _factory.CreateApprovedCustomerAsync(email);

        using var scope = _factory.Services.CreateScope();
        var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var wallet = new Wallet(WalletId.New(), recipientId, Currency.From(currencyCode));
        wallets.Add(wallet);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return wallet.Id.Value;
    }

    private async Task SeedSettlementWalletAsync(string currencyCode)
    {
        using var scope = _factory.Services.CreateScope();
        var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        wallets.Add(new Wallet(WalletId.New(), UserId.New(), Currency.From(currencyCode), WalletKind.SystemClearing));
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<Guid> SeedQuoteAsync(string fromCurrency, string toCurrency, decimal midMarketRate = 1.1m)
    {
        using var scope = _factory.Services.CreateScope();
        var quotes = scope.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var quote = new Quote(
            QuoteId.New(), Currency.From(fromCurrency), Currency.From(toCurrency), midMarketRate, 0.005m,
            DateTimeOffset.UtcNow, TimeSpan.FromMinutes(10));
        quotes.Add(quote);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return quote.Id.Value;
    }

    [CrossLedgerApiFactoryFact]
    public async Task Sender_can_resolve_and_pay_a_real_recipient_by_email()
    {
        var email = $"recipient-{Guid.NewGuid():N}@example.com";
        var recipientWalletId = await CreateRecipientWalletAsync(email, "PKR");
        await SeedSettlementWalletAsync("USD");
        await SeedSettlementWalletAsync("PKR");
        var quoteId = await SeedQuoteAsync("USD", "PKR");

        var resolveResponse = await AsSender().GetAsync($"/api/v1/transfers/resolve-recipient?email={Uri.EscapeDataString(email)}&currency=PKR");
        resolveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var resolved = await resolveResponse.Content.ReadFromJsonAsync<ResolveTransferRecipientResponse>();
        resolved!.WalletId.Should().Be(recipientWalletId);
        resolved.DisplayName.Should().Be("Test C.");

        using var transferRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transfers")
        {
            Content = JsonContent.Create(new CreateTransferRequest(quoteId, _sourceWalletId, resolved.WalletId, 10m)),
        };
        transferRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var transferResponse = await AsSender().SendAsync(transferRequest);
        if (!transferResponse.IsSuccessStatusCode)
            throw new Exception($"Transfer creation failed: {transferResponse.StatusCode} {await transferResponse.Content.ReadAsStringAsync()}");

        using var scope = _factory.Services.CreateScope();
        var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var recipientBalance = await wallets.GetByIdAsync(new WalletId(recipientWalletId), CancellationToken.None);
        recipientBalance!.Balance.Amount.Should().BeGreaterThan(0m);
    }

    [CrossLedgerApiFactoryFact]
    public async Task Resolve_returns_404_for_an_email_that_does_not_exist()
    {
        var response = await AsSender().GetAsync("/api/v1/transfers/resolve-recipient?email=nobody-here@example.com&currency=USD");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [CrossLedgerApiFactoryFact]
    public async Task Resolve_returns_404_for_a_real_customer_with_no_wallet_in_that_currency()
    {
        var email = $"recipient-{Guid.NewGuid():N}@example.com";
        await CreateRecipientWalletAsync(email, "PKR");

        var response = await AsSender().GetAsync($"/api/v1/transfers/resolve-recipient?email={Uri.EscapeDataString(email)}&currency=USD");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
