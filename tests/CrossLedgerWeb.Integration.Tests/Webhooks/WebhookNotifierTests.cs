using System.Net;
using CrossLedgerWeb.Infrastructure.Persistence;
using CrossLedgerWeb.Infrastructure.Webhooks;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Integration.Tests.Webhooks;

public sealed class WebhookNotifierTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<CrossLedgerWebDbContext> _dbOptions;

    public WebhookNotifierTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _dbOptions = new DbContextOptionsBuilder<CrossLedgerWebDbContext>().UseSqlite(_connection).Options;

        using var context = new CrossLedgerWebDbContext(_dbOptions, TestDataProtection.Provider);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private WebhookNotifier CreateNotifier(FakeHttpMessageHandler handler, CrossLedgerWebDbContext db, string subscriberUrl)
    {
        var httpClient = FakeHttpMessageHandler.CreateClient(handler, new Uri("https://unused.example.com/"));
        var options = Options.Create(new WebhookOptions { SubscriberUrl = subscriberUrl, SubscriberSecret = "secret" });
        return new WebhookNotifier(httpClient, db, options, NullLogger<WebhookNotifier>.Instance);
    }

    [Fact]
    public async Task NotifyAsync_never_calls_out_and_records_a_failed_delivery_when_the_destination_is_not_allowed()
    {
        await using var db = new CrossLedgerWebDbContext(_dbOptions, TestDataProtection.Provider);
        // A link-local/metadata-style address - if the SSRF guard didn't reject this
        // before sending, FakeHttpMessageHandler.Throwing would make this test fail.
        var notifier = CreateNotifier(FakeHttpMessageHandler.Throwing(new InvalidOperationException("should never be called")), db, "https://169.254.169.254/metadata");

        // NotifyAsync only stages the WebhookDelivery row (same as its own doc comment
        // says: "committed by UnitOfWorkBehavior") - standing in for that pipeline
        // behavior here, same as production does once the whole request succeeds.
        await notifier.NotifyAsync("payout.completed", new { amount = 100 }, CancellationToken.None);
        await db.SaveChangesAsync();

        var deliveries = await db.WebhookDeliveries.ToListAsync();
        deliveries.Should().ContainSingle();
        deliveries[0].Succeeded.Should().BeFalse();
        deliveries[0].AttemptCount.Should().Be(0);
        deliveries[0].ResponseStatusCode.Should().BeNull();
    }

    [Fact]
    public async Task NotifyAsync_never_calls_out_when_the_destination_is_not_https()
    {
        await using var db = new CrossLedgerWebDbContext(_dbOptions, TestDataProtection.Provider);
        var notifier = CreateNotifier(FakeHttpMessageHandler.Throwing(new InvalidOperationException("should never be called")), db, "http://8.8.8.8/webhook");

        await notifier.NotifyAsync("payout.completed", new { amount = 100 }, CancellationToken.None);
        await db.SaveChangesAsync();

        var delivery = await db.WebhookDeliveries.SingleAsync();
        delivery.Succeeded.Should().BeFalse();
        delivery.AttemptCount.Should().Be(0);
    }

    [Fact]
    public async Task NotifyAsync_delivers_normally_to_an_allowed_destination()
    {
        await using var db = new CrossLedgerWebDbContext(_dbOptions, TestDataProtection.Provider);
        var notifier = CreateNotifier(FakeHttpMessageHandler.ReturningJson(HttpStatusCode.OK, "{}"), db, "https://8.8.8.8/webhook");

        await notifier.NotifyAsync("payout.completed", new { amount = 100 }, CancellationToken.None);
        await db.SaveChangesAsync();

        var delivery = await db.WebhookDeliveries.SingleAsync();
        delivery.Succeeded.Should().BeTrue();
        delivery.AttemptCount.Should().Be(1);
    }

    [Fact]
    public async Task NotifyAsync_is_a_no_op_when_no_subscriber_is_configured()
    {
        await using var db = new CrossLedgerWebDbContext(_dbOptions, TestDataProtection.Provider);
        var notifier = CreateNotifier(FakeHttpMessageHandler.Throwing(new InvalidOperationException("should never be called")), db, subscriberUrl: "");

        await notifier.NotifyAsync("payout.completed", new { amount = 100 }, CancellationToken.None);

        (await db.WebhookDeliveries.ToListAsync()).Should().BeEmpty();
    }
}
