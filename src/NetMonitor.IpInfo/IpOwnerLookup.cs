using System.Collections.Concurrent;
using System.Net;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;
using NetMonitor.Core.Services;

namespace NetMonitor.IpInfo;

/// <summary>
/// IP adresinin sahibini bulur. Öncelik sırası:
/// 1) Yerel/özel adresler, 2) kullanıcının tanımladığı aralıklar, 3) indirilen ASN veritabanı,
/// 4) program içindeki bilinen aralıklar.
/// AS adı, firma kalıplarıyla (Ayarlar > Firmalar) eşleştirilerek firma adına çevrilir.
/// </summary>
public sealed class IpOwnerLookup : IIpOwnerLookup
{
    private readonly CompanySettingsService _companies;
    private readonly AsnDatabaseManager _asn;
    private readonly RangeTable<AsnDatabase.KnownRange> _known;
    private readonly ConcurrentDictionary<IPAddress, IpOwner> _cache = new();
    private volatile RangeTable<CustomRange> _custom;

    public IpOwnerLookup(CompanySettingsService companies, AsnDatabaseManager asn)
    {
        _companies = companies;
        _asn = asn;
        _known = new RangeTable<AsnDatabase.KnownRange>(AsnDatabase.ReadEmbeddedKnownRanges()
            .Where(k => IpRange.TryParse(k.Range, out _))
            .Select(k => (IpRange.Parse(k.Range), k)));
        _custom = BuildCustom();
        _companies.Changed += (_, _) => { _custom = BuildCustom(); _cache.Clear(); };
        _asn.Reloaded += (_, _) => _cache.Clear();
    }

    public IpOwner Lookup(IPAddress address)
    {
        address = IpRange.Normalize(address);
        return _cache.GetOrAdd(address, Resolve);
    }

    private IpOwner Resolve(IPAddress address)
    {
        if (IpClassifier.IsLocal(address)) return IpOwner.Local;

        if (_custom.TryFind(address, out var custom, out var cr))
            return new IpOwner(custom.Company, Range: cr, Source: "custom");

        if (_asn.Table is { } table && table.TryFind(address, out var entry, out var ar))
            return new IpOwner(CompanyFor(entry.Description), entry.Description, entry.Asn, entry.Country, ar, "asn-db");

        if (_known.TryFind(address, out var known, out var kr))
            return new IpOwner(known.Company, Asn: known.Asn, Range: kr, Source: "builtin");

        return IpOwner.Unknown;
    }

    /// <summary>AS açıklamasını firma adına çevirir: önce kalıplar, yoksa açıklamanın okunur kısmı.</summary>
    public string CompanyFor(string asDescription) => ResolveCompanyName(asDescription, _companies.Current.Companies);

    public static string ResolveCompanyName(string asDescription, IEnumerable<CompanyStyle> styles)
    {
        var upper = asDescription.ToUpperInvariant();
        foreach (var style in styles)
            foreach (var p in style.Patterns)
                if (!string.IsNullOrWhiteSpace(p) && upper.Contains(p.ToUpperInvariant(), StringComparison.Ordinal))
                    return style.Name;

        // "AMAZON-02 - Amazon.com, Inc." → "Amazon.com, Inc."
        int sep = asDescription.IndexOf(" - ", StringComparison.Ordinal);
        var name = sep > 0 ? asDescription[(sep + 3)..] : asDescription;
        name = name.Trim();
        return name.Length == 0 ? "Bilinmiyor" : name;
    }

    /// <summary>Firma rengi (#RRGGBB).</summary>
    public string ColorFor(string company) => CompanyColors.For(company, _companies.Current.Companies);

    private RangeTable<CustomRange> BuildCustom() =>
        new(_companies.Current.CustomRanges
            .Where(c => IpRange.TryParse(c.Range, out _) && !string.IsNullOrWhiteSpace(c.Company))
            .Select(c => (IpRange.Parse(c.Range), c)));
}
