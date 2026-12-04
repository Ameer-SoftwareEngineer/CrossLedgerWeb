using System.Net;
using CrossLedgerWeb.Infrastructure.Security;

namespace CrossLedgerWeb.Infrastructure.Webhooks;

/// <summary>Closes the SSRF path an admin/operator-misconfigured (or, if this project
/// ever grows a per-merchant subscriber registry, attacker-supplied) Webhooks:SubscriberUrl
/// would otherwise open: without this, WebhookNotifier would happily POST the signed
/// payload - complete with a request the caller can shape the timing/content of - to
/// http://169.254.169.254/... and the response (a cloud Managed Identity token) would land
/// in the WebhookDeliveries log for whoever configured the URL to read back. Resolves the
/// hostname itself rather than trusting the caller's own DNS cache, since that is exactly
/// what a DNS-rebinding attack targets.</summary>
public static class WebhookDestinationValidator
{
    public static async Task<bool> IsAllowedAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme != Uri.UriSchemeHttps)
            return false;

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.Host, cancellationToken);
            return addresses.Length > 0 && addresses.All(a => !PrivateNetworkGuard.IsPrivateOrLoopback(a));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A destination that cannot be resolved is not a deliverable one - treated
            // as "not allowed", the same as any other validation failure, rather than
            // letting a DNS error escape what is meant to be a hard gate.
            return false;
        }
    }
}
