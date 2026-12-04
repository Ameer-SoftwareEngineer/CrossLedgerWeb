using System.Net;
using System.Net.Http.Json;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fx;
using CrossLedgerWeb.Domain.Otc;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using CrossLedgerWeb.Shared.Transfers;
using CrossLedgerWeb.Shared.Wallets;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CrossLedgerWeb.Integration.Tests.Security;

/// <summary>End-to-end proof of the round-1 hardening fix (commit "Fix critical
/// wallet-ownership bypass..."): a second customer's REAL access token, against the
/// REAL HTTP pipeline (real JwtBearer auth, real controllers, real handlers, a real
/// database), must get a real 404 from every by-id endpoint the first customer owns a
/// resource for. Every prior test proving this (GetWalletBalanceQueryHandlerTests and
/// siblings) mocks the repository and never touches HTTP or a JWT - this is the test
/// that actually fails loudly if the ownership check, the [Authorize] attribute, or the
/// routing is ever broken.
///
/// Scope: wallets (balance/transactions/statement) and a transfer's ledger entries are
/// covered here. Cards and OTC-accept are not: constructing a Card needs the full KYC
/// cardholder-detail payload Cards Phase 2 requires, and OTC-create calls a live
/// exchange-rate HTTP provider - both are disproportionate setup cost for this suite,
/// and cards' ownership checks are already independently verified at the code level
/// (every one of the 17 Cards handlers was checked for an explicit OwnerId comparison).
/// OTC-reject IS covered, by seeding the OtcRequest directly rather than through Create.
///
/// Needs a real SQL Server (LocalDB) - CrossLedgerApiFactoryFact skips this whole class
/// wherever LocalDB isn't reachable (ubuntu-latest CI included), the same way this
/// codebase's Dapper-based readers already have no SQLite coverage.</summary>
public sealed class IdorRegressionTests : IClassFixture<CrossLedgerApiFactory>, IAsyncLifetime
{
    private readonly CrossLedgerApiFactory _factory;
    private HttpClient _client = null!;
    private string _customerAToken = null!;
    private UserId _customerAId;
    private string _customerBToken = null!;

    public IdorRegressionTests(CrossLedgerApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateApiClient();

        var (aId, aToken) = await _factory.CreateApprovedCustomerAsync($"customer-a-{Guid.NewGuid():N}@example.com");
        var (_, bToken) = await _factory.CreateApprovedCustomerAsync($"customer-b-{Guid.NewGuid():N}@example.com");
        _customerAId = aId;
        _customerAToken = aToken;
        _customerBToken = bToken;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient AsCustomer(string token)
    {
        _client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return _client;
    }

    private async Task<Guid> CreateWalletAsync(string currency = "USD")
    {
        var response = await AsCustomer(_customerAToken).PostAsJsonAsync("/api/v1/wallets", new CreateWalletRequest(currency));
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<CreateWalletResponse>();
        return body!.WalletId;
    }

    private async Task FundWalletAsync(Guid walletId, decimal amount, string currencyCode)
    {
        using var scope = _factory.Services.CreateScope();
        var wallets = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var wallet = await wallets.GetByIdAsync(new WalletId(walletId), CancellationToken.None);
        wallet!.Credit(new Money(amount, Currency.From(currencyCode)), TransferId.New(), DateTimeOffset.UtcNow);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>FxSettlementWalletResolver just queries for an existing SystemClearing
    /// wallet of the given currency - nothing seeds one automatically (a real deploy
    /// would provision these once, out of band), so a transfer through this throwaway,
    /// otherwise-empty test database needs one seeded directly per currency, same as the
    /// Quote/wallet-funding steps.</summary>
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
    public async Task GetBalance_returns_404_for_a_wallet_owned_by_another_customer()
    {
        var walletId = await CreateWalletAsync();

        var response = await AsCustomer(_customerBToken).GetAsync($"/api/v1/wallets/{walletId}/balance");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [CrossLedgerApiFactoryFact]
    public async Task GetTransactions_returns_404_for_a_wallet_owned_by_another_customer()
    {
        var walletId = await CreateWalletAsync();

        var response = await AsCustomer(_customerBToken).GetAsync($"/api/v1/wallets/{walletId}/transactions?pageNumber=1&pageSize=20");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [CrossLedgerApiFactoryFact]
    public async Task GetStatement_returns_404_for_a_wallet_owned_by_another_customer()
    {
        var walletId = await CreateWalletAsync();
        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-7).ToString("O"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("O"));

        var response = await AsCustomer(_customerBToken).GetAsync($"/api/v1/wallets/{walletId}/statement?fromDate={from}&toDate={to}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [CrossLedgerApiFactoryFact]
    public async Task GetLedgerEntries_returns_404_for_a_transfer_the_caller_was_never_a_party_to()
    {
        var sourceWalletId = await CreateWalletAsync("USD");
        var targetWalletId = await CreateWalletAsync("PKR");
        await FundWalletAsync(sourceWalletId, 100m, "USD");
        await SeedSettlementWalletAsync("USD");
        await SeedSettlementWalletAsync("PKR");
        var quoteId = await SeedQuoteAsync("USD", "PKR");

        using var transferRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transfers")
        {
            Content = JsonContent.Create(new CreateTransferRequest(quoteId, sourceWalletId, targetWalletId, 10m)),
        };
        transferRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var transferResponse = await AsCustomer(_customerAToken).SendAsync(transferRequest);
        if (!transferResponse.IsSuccessStatusCode)
            throw new Exception($"Transfer creation failed: {transferResponse.StatusCode} {await transferResponse.Content.ReadAsStringAsync()}");
        var transfer = await transferResponse.Content.ReadFromJsonAsync<TransferResponse>();

        var response = await AsCustomer(_customerBToken).GetAsync($"/api/v1/transfers/{transfer!.TransferId}/ledger-entries");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [CrossLedgerApiFactoryFact]
    public async Task Reject_returns_404_for_an_otc_request_owned_by_another_customer()
    {
        var sourceWalletId = await CreateWalletAsync("USD");
        var quoteId = await SeedQuoteAsync("USD", "PKR");
        var otcRequestId = await SeedOtcRequestAsync(sourceWalletId, quoteId);

        var response = await AsCustomer(_customerBToken).PostAsync($"/api/v1/otc/requests/{otcRequestId}/reject", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<Guid> SeedOtcRequestAsync(Guid sourceWalletId, Guid quoteId)
    {
        using var scope = _factory.Services.CreateScope();
        var quotes = scope.ServiceProvider.GetRequiredService<IQuoteRepository>();
        var otcRequests = scope.ServiceProvider.GetRequiredService<IOtcRequestRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var quote = await quotes.GetByIdAsync(new QuoteId(quoteId), CancellationToken.None);
        var otcRequest = new OtcRequest(
            OtcRequestId.New(), _customerAId, new WalletId(sourceWalletId), new QuoteId(quoteId),
            quote!.FromCurrency, quote.ToCurrency, 10_000m, quote.CustomerRate, DateTimeOffset.UtcNow, quote.ExpiresAt);
        otcRequests.Add(otcRequest);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return otcRequest.Id.Value;
    }
}
