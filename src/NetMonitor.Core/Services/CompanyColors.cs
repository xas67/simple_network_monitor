using NetMonitor.Core.Models;

namespace NetMonitor.Core.Services;

/// <summary>Firma adı için renk üretir. Tanımlı değilse addan türetilen sabit bir renk verir.</summary>
public static class CompanyColors
{
    public static string For(string company, IEnumerable<CompanyStyle> styles)
    {
        foreach (var s in styles)
            if (string.Equals(s.Name, company, StringComparison.OrdinalIgnoreCase) && IsValidHex(s.Color))
                return s.Color.ToUpperInvariant();
        return Generate(company);
    }

    /// <summary>Aynı isim her zaman aynı rengi verir (FNV-1a + HSL).</summary>
    public static string Generate(string name)
    {
        uint hash = 2166136261;
        foreach (char c in name.ToUpperInvariant()) { hash ^= c; hash *= 16777619; }
        double hue = hash % 360;
        double sat = 0.55 + (hash >> 9) % 20 / 100.0;
        double light = 0.45 + (hash >> 17) % 15 / 100.0;
        var (r, g, b) = HslToRgb(hue, sat, light);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static bool IsValidHex(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    private static (byte, byte, byte) HslToRgb(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = l - c / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
