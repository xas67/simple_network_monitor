using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using NetMonitor.Core.Net;

namespace NetMonitor.IpInfo;

public sealed record AsnEntry(int Asn, string Country, string Description);

/// <summary>
/// iptoasn.com biçimindeki (ip2asn-v4.tsv / ip2asn-v6.tsv, isteğe bağlı .gz) çevrimdışı ASN veritabanı.
/// Satır biçimi: başlangıç_ip [TAB] bitiş_ip [TAB] AS_numarası [TAB] ülke [TAB] AS_açıklaması
/// </summary>
public static class AsnDatabase
{
    public static IEnumerable<(IpRange Range, AsnEntry Entry)> ReadTsv(string path)
    {
        using var stream = OpenMaybeGzip(path);
        using var reader = new StreamReader(stream);
        // Aynı açıklama metnini tekrar tekrar bellekte tutmamak için.
        var interned = new Dictionary<string, AsnEntry>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 5) continue;
            if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int asn) || asn == 0) continue; // 0 = yönlendirilmiyor
            if (!IpRange.TryParse($"{parts[0]}-{parts[1]}", out var range)) continue;
            var key = $"{asn}|{parts[3]}|{parts[4]}";
            if (!interned.TryGetValue(key, out var entry))
                interned[key] = entry = new AsnEntry(asn, parts[3], parts[4]);
            yield return (range, entry);
        }
    }

    private static Stream OpenMaybeGzip(string path)
    {
        var fs = File.OpenRead(path);
        if (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            return new GZipStream(fs, CompressionMode.Decompress);
        return fs;
    }

    public sealed record KnownRange(string Range, string Company, int? Asn);

    private sealed class KnownRangesFile
    {
        public List<KnownRange> Ranges { get; set; } = new();
    }

    /// <summary>Program içine gömülü, iyi bilinen firma aralıkları.</summary>
    public static IReadOnlyList<KnownRange> ReadEmbeddedKnownRanges()
    {
        var asm = typeof(AsnDatabase).Assembly;
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("known-ranges.json", StringComparison.Ordinal));
        using var s = asm.GetManifestResourceStream(name)!;
        var file = JsonSerializer.Deserialize<KnownRangesFile>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return file?.Ranges ?? new List<KnownRange>();
    }
}
