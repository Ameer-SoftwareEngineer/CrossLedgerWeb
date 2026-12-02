using System.Net;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Infrastructure.Identity;
using CrossLedgerWeb.Integration.Tests.TestSupport;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Integration.Tests.Auth;

public class HttpBotVerificationServiceTests
{
    private static readonly Uri BaseAddress = new("https://verify.example.com/");

    private static HttpBotVerificationService CreateService(FakeHttpMessageHandler handler)
    {
        var httpClient = FakeHttpMessageHandler.CreateClient(handler, BaseAddress);
        var options = Options.Create(new BotVerificationOptions { Enabled = true, VerifyUrl = "siteverify", SecretKey = "secret" });
        return new HttpBotVerificationService(httpClient, options, NullLogger<HttpBotVerificationService>.Instance);
    }

    [Fact]
    public async Task VerifyAsync_returns_true_when_the_provider_reports_success()
    {
        var service = CreateService(FakeHttpMessageHandler.ReturningJson(HttpStatusCode.OK, """{ "success": true }"""));

        var result = await service.VerifyAsync("a-real-token", CancellationToken.None);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task VerifyAsync_returns_false_when_the_provider_reports_failure()
    {
        var service = CreateService(FakeHttpMessageHandler.ReturningJson(HttpStatusCode.OK, """{ "success": false }"""));

        var result = await service.VerifyAsync("a-bad-token", CancellationToken.None);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task VerifyAsync_fails_closed_when_the_provider_is_unreachable()
    {
        var service = CreateService(FakeHttpMessageHandler.Throwing(new HttpRequestException("connection refused")));

        var result = await service.VerifyAsync("any-token", CancellationToken.None);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task VerifyAsync_fails_closed_on_a_non_success_status_code()
    {
        var service = CreateService(FakeHttpMessageHandler.ReturningJson(HttpStatusCode.InternalServerError, """{ "success": true }"""));

        var result = await service.VerifyAsync("any-token", CancellationToken.None);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task VerifyAsync_returns_false_without_calling_the_provider_when_the_token_is_missing()
    {
        var service = CreateService(FakeHttpMessageHandler.Throwing(new InvalidOperationException("should never be called")));

        var result = await service.VerifyAsync(null, CancellationToken.None);

        result.Should().BeFalse();
    }
}
