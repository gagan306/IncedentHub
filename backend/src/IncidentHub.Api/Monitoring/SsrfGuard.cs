using System.Net;
using System.Net.Sockets;

namespace IncidentHub.Api.Monitoring;

/// <summary>
/// Blocks server-side request forgery (SSRF): only public internet addresses
/// may be contacted by the monitoring worker.
/// </summary>
public static class SsrfGuard
{
    public static bool IsPublicAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv4MappedToIPv6)
            {
                return IsPublicAddress(address.MapToIPv4());
            }

            if (address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.IPv6None)
                || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
            {
                return false;
            }

            // fc00::/7 is the IPv6 unique local (private) range.
            var v6 = address.GetAddressBytes();
            if ((v6[0] & 0xFE) == 0xFC)
            {
                return false;
            }

            return true;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] switch
        {
            0 => false, // "this" network
            10 => false, // private
            100 when bytes[1] is >= 64 and <= 127 => false, // carrier-grade NAT
            127 => false, // loopback
            169 when bytes[1] == 254 => false, // link-local and cloud metadata (169.254.169.254)
            172 when bytes[1] is >= 16 and <= 31 => false, // private
            192 when bytes[1] == 168 => false, // private
            192 when bytes[1] == 0 && bytes[2] == 0 => false, // IETF protocol assignments
            198 when bytes[1] is 18 or 19 => false, // benchmarking
            >= 224 => false, // multicast, reserved and broadcast
            _ => true,
        };
    }

    public static bool TryValidateUrl(
        string? url,
        IReadOnlyCollection<int> allowedPorts,
        out Uri parsed,
        out string error)
    {
        parsed = null!;
        error = "";

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            error = "Enter a full URL such as https://example.com/health.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            error = "Only http and https URLs are supported.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Do not put credentials in the URL.";
            return false;
        }

        var host = uri.Host.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            error = "Local addresses are not allowed.";
            return false;
        }

        if (IPAddress.TryParse(host, out var literal) && !IsPublicAddress(literal))
        {
            error = "Private, local or reserved addresses are not allowed.";
            return false;
        }

        var port = uri.IsDefaultPort ? (uri.Scheme == Uri.UriSchemeHttps ? 443 : 80) : uri.Port;
        if (!allowedPorts.Contains(port))
        {
            error = $"Port {port} is not allowed. Allowed ports: {string.Join(", ", allowedPorts)}.";
            return false;
        }

        parsed = uri;
        return true;
    }
}
