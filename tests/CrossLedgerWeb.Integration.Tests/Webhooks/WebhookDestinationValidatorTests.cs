using CrossLedgerWeb.Infrastructure.Webhooks;
using FluentAssertions;

namespace CrossLedgerWeb.Integration.Tests.Webhooks;

// Every host below is an IP literal, so Dns.GetHostAddressesAsync resolves it locally
// (no real network call) - this proves the guard's own logic, not ip-api.com-style
// external dependability.
public class WebhookDestinationValidatorTests
{
    [Fact]
    public async Task A_public_https_destination_is_allowed()
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync("https://8.8.8.8/webhook", CancellationToken.None);

        allowed.Should().BeTrue();
    }

    [Fact]
    public async Task A_cloud_metadata_style_link_local_address_is_rejected()
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync("https://169.254.169.254/metadata/instance", CancellationToken.None);

        allowed.Should().BeFalse();
    }

    [Fact]
    public async Task A_loopback_destination_is_rejected()
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync("https://127.0.0.1/webhook", CancellationToken.None);

        allowed.Should().BeFalse();
    }

    [Theory]
    [InlineData("https://10.0.0.5/webhook")]
    [InlineData("https://172.16.0.1/webhook")]
    [InlineData("https://192.168.1.1/webhook")]
    public async Task A_private_network_destination_is_rejected(string url)
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync(url, CancellationToken.None);

        allowed.Should().BeFalse();
    }

    [Fact]
    public async Task A_non_https_destination_is_rejected_even_if_the_address_is_public()
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync("http://8.8.8.8/webhook", CancellationToken.None);

        allowed.Should().BeFalse();
    }

    [Fact]
    public async Task A_malformed_url_is_rejected()
    {
        var allowed = await WebhookDestinationValidator.IsAllowedAsync("not a url", CancellationToken.None);

        allowed.Should().BeFalse();
    }
}
