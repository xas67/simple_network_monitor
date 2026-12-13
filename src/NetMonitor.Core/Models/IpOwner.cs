using NetMonitor.Core.Net;

namespace NetMonitor.Core.Models;

/// <summary>Bir IP adresinin kime ait olduğuna dair bilgi.</summary>
public sealed record IpOwner(
    string Company,
    string? AsName = null,
    int? Asn = null,
    string? Country = null,
    IpRange? Range = null,
    string Source = "")
{
    public static IpOwner Local { get; } = new("Yerel Ağ", Source: "builtin");
    public static IpOwner Unknown { get; } = new("Bilinmiyor", Source: "none");
}
