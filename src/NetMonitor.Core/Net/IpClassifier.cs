using System.Net;
using System.Net.Sockets;

namespace NetMonitor.Core.Net;

/// <summary>Özel/yerel adres tespiti.</summary>
public static class IpClassifier
{
    private static readonly IpRange[] LocalRanges =
    [
        IpRange.Parse("10.0.0.0/8"),
        IpRange.Parse("172.16.0.0/12"),
        IpRange.Parse("192.168.0.0/16"),
        IpRange.Parse("127.0.0.0/8"),
        IpRange.Parse("169.254.0.0/16"),
        IpRange.Parse("100.64.0.0/10"),
        IpRange.Parse("0.0.0.0/32"),
        IpRange.Parse("224.0.0.0/4"),
        IpRange.Parse("255.255.255.255/32"),
        IpRange.Parse("::/128"),
        IpRange.Parse("::1/128"),
        IpRange.Parse("fc00::/7"),
        IpRange.Parse("fe80::/10"),
        IpRange.Parse("ff00::/8"),
    ];

    public static bool IsLocal(IPAddress address)
    {
        address = IpRange.Normalize(address);
        foreach (var r in LocalRanges)
            if (r.Contains(address)) return true;
        return false;
    }

    public static bool IsLoopback(IPAddress address) => IPAddress.IsLoopback(IpRange.Normalize(address));

    public static bool IsUnspecified(IPAddress address)
    {
        address = IpRange.Normalize(address);
        return address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any);
    }

    public static string FamilyName(AddressFamily family) => family == AddressFamily.InterNetwork ? "IPv4" : "IPv6";
}
