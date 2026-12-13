using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace NetMonitor.Core.Net;

/// <summary>
/// Tek bir IP adresi, CIDR bloğu (1.2.3.0/24) veya başlangıç-bitiş aralığı (1.2.3.4-1.2.3.50).
/// IPv4 ve IPv6 desteklenir. Değerler 128 bitlik tamsayı olarak tutulur.
/// </summary>
public readonly record struct IpRange(AddressFamily Family, UInt128 Start, UInt128 End)
{
    public bool IsIPv4 => Family == AddressFamily.InterNetwork;

    public IPAddress StartAddress => ToAddress(Family, Start);
    public IPAddress EndAddress => ToAddress(Family, End);
    public bool IsSingleAddress => Start == End;

    public bool Contains(IPAddress address)
    {
        address = Normalize(address);
        if (address.AddressFamily != Family) return false;
        var value = ToNumber(address);
        return value >= Start && value <= End;
    }

    public bool Overlaps(IpRange other) =>
        Family == other.Family && Start <= other.End && other.Start <= End;

    /// <summary>Aralık tam olarak bir CIDR bloğuna denk geliyorsa önek uzunluğu, aksi halde null.</summary>
    public int? PrefixLength
    {
        get
        {
            int bits = IsIPv4 ? 32 : 128;
            UInt128 size = End - Start; // blok boyutu - 1
            if (size == UInt128.MaxValue) return Start == UInt128.Zero ? 0 : null;
            UInt128 count = size + 1;
            if ((count & (count - 1)) != 0) return null; // 2'nin kuvveti değil
            if ((Start & size) != 0) return null;         // hizalı değil
            int hostBits = 0;
            while (count > 1) { count >>= 1; hostBits++; }
            return bits - hostBits;
        }
    }

    /// <summary>Kullanıcıya ve Windows Güvenlik Duvarı'na verilecek standart gösterim.</summary>
    public override string ToString()
    {
        if (IsSingleAddress) return StartAddress.ToString();
        var prefix = PrefixLength;
        return prefix is not null
            ? $"{StartAddress}/{prefix.Value.ToString(CultureInfo.InvariantCulture)}"
            : $"{StartAddress}-{EndAddress}";
    }

    public static IpRange Parse(string text) =>
        TryParse(text, out var range) ? range : throw new FormatException($"Geçersiz IP adresi veya aralığı: '{text}'");

    public static bool TryParse(string? text, out IpRange range)
    {
        range = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();

        int slash = text.IndexOf('/');
        if (slash > 0)
        {
            if (!TryParseAddress(text[..slash], out var baseAddr)) return false;
            if (!int.TryParse(text[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int prefix)) return false;
            int bits = baseAddr.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
            if (prefix < 0 || prefix > bits) return false;
            UInt128 value = ToNumber(baseAddr);
            int hostBits = bits - prefix;
            UInt128 hostMask = hostBits == 128 ? UInt128.MaxValue : (UInt128.One << hostBits) - 1;
            UInt128 start = value & ~hostMask;
            UInt128 end = start | hostMask;
            range = new IpRange(baseAddr.AddressFamily, start, end);
            return true;
        }

        // IPv6 adreslerinde '-' bulunmaz, bu yüzden güvenle bölünebilir.
        int dash = text.IndexOf('-');
        if (dash > 0)
        {
            if (!TryParseAddress(text[..dash], out var a) || !TryParseAddress(text[(dash + 1)..], out var b)) return false;
            if (a.AddressFamily != b.AddressFamily) return false;
            UInt128 s = ToNumber(a), e = ToNumber(b);
            if (s > e) (s, e) = (e, s);
            range = new IpRange(a.AddressFamily, s, e);
            return true;
        }

        if (!TryParseAddress(text, out var single)) return false;
        UInt128 v = ToNumber(single);
        range = new IpRange(single.AddressFamily, v, v);
        return true;
    }

    public static IpRange FromAddress(IPAddress address)
    {
        address = Normalize(address);
        var v = ToNumber(address);
        return new IpRange(address.AddressFamily, v, v);
    }

    private static bool TryParseAddress(string text, out IPAddress address)
    {
        address = IPAddress.None;
        text = text.Trim();
        // "1.2" gibi eksik IPv4 yazımlarını kabul etmeyelim.
        if (text.Contains('.') && !text.Contains(':') && text.Count(c => c == '.') != 3) return false;
        if (!IPAddress.TryParse(text, out var parsed)) return false;
        if (parsed.AddressFamily != AddressFamily.InterNetwork && parsed.AddressFamily != AddressFamily.InterNetworkV6) return false;
        address = Normalize(parsed);
        return true;
    }

    /// <summary>IPv4-eşlemeli IPv6 adreslerini (::ffff:1.2.3.4) IPv4'e çevirir, kapsam kimliğini atar.</summary>
    public static IPAddress Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) return address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            return new IPAddress(address.GetAddressBytes());
        return address;
    }

    public static UInt128 ToNumber(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!address.TryWriteBytes(bytes, out int written)) throw new ArgumentException("Adres okunamadı", nameof(address));
        UInt128 value = 0;
        for (int i = 0; i < written; i++) value = (value << 8) | bytes[i];
        return value;
    }

    public static IPAddress ToAddress(AddressFamily family, UInt128 value)
    {
        int len = family == AddressFamily.InterNetwork ? 4 : 16;
        var bytes = new byte[len];
        for (int i = len - 1; i >= 0; i--) { bytes[i] = (byte)(value & 0xFF); value >>= 8; }
        return new IPAddress(bytes);
    }
}
