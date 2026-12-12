using System.Net;
using System.Net.Sockets;
using IncidentIQ.Options;
using Microsoft.Extensions.Options;

namespace IncidentIQ.Monitoring;

/// <summary>SSRF protection for user-supplied monitoring URLs.</summary>
public class TargetGuard(IOptions<MonitoringOptions> options)
{
    private readonly MonitoringOptions _o = options.Value;

    public async Task<(bool Ok, string? Reason)> ValidateAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return (false, "URL is not valid.");
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return (false, "Only http and https URLs are allowed.");
        if (!string.IsNullOrEmpty(uri.UserInfo)) return (false, "URLs must not contain credentials.");
        if (string.IsNullOrWhiteSpace(uri.Host)) return (false, "URL has no host.");

        if (_o.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)) return (true, null);
        if (_o.AllowPrivateNetworkTargets) return (true, null);

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.Host, out var literal)) addresses = [literal];
        else
        {
            try { addresses = await Dns.GetHostAddressesAsync(uri.Host, ct); }
            catch (SocketException) { return (false, "Host name could not be resolved."); }
        }
        if (addresses.Length == 0) return (false, "Host name could not be resolved.");
        return addresses.All(IsPublicAddress)
            ? (true, null)
            : (false, "Target resolves to a private, loopback or link-local address, which is blocked.");
    }

    public static bool IsPublicAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None)) return false;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                     || (b[0] == 192 && b[1] == 168)
                     || (b[0] == 169 && b[1] == 254)
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                     || b[0] >= 224);
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal);
        return false;
    }
}
