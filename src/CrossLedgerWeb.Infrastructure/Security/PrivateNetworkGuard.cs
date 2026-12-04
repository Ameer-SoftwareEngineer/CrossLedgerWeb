using System.Net;
using System.Net.Sockets;

namespace CrossLedgerWeb.Infrastructure.Security;

/// <summary>Shared loopback/private/link-local IP predicate, used both to keep
/// IpApiGeoIpLookupService from wasting a call on an address ip-api.com has no useful
/// answer for, and by WebhookNotifier to stop an outbound webhook from ever reaching an
/// internal address (including a cloud metadata endpoint like 169.254.169.254) - the two
/// Infrastructure folders stay siblings, neither referencing the other, by having both
/// call this instead.</summary>
public static class PrivateNetworkGuard
{
    public static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
            return true;

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Unique local (fc00::/7) and link-local (fe80::/10) IPv6 ranges - ::1
            // loopback is already covered by IPAddress.IsLoopback above.
            var v6Bytes = address.GetAddressBytes();
            return (v6Bytes[0] & 0xfe) == 0xfc || (v6Bytes[0] == 0xfe && (v6Bytes[1] & 0xc0) == 0x80);
        }

        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168)
            // Link-local, including the Azure/AWS/GCP instance metadata address
            // (169.254.169.254) - the exact SSRF-to-credential-theft path this guard
            // exists to close for outbound webhooks.
            || (bytes[0] == 169 && bytes[1] == 254);
    }
}
