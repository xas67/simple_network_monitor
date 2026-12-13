namespace NetMonitor.Core.Models;

/// <summary>Bir firmanın arayüzdeki rengi ve AS adına göre eşleşme kalıpları.</summary>
public sealed class CompanyStyle
{
    public string Name { get; set; } = "";

    /// <summary>#RRGGBB biçiminde renk.</summary>
    public string Color { get; set; } = "#808080";

    /// <summary>AS adında geçerse bu firmaya bağlanacak anahtar kelimeler (büyük/küçük harf duyarsız).</summary>
    public List<string> Patterns { get; set; } = new();
}

/// <summary>Kullanıcının elle tanımladığı "bu aralık şu firmaya ait" kaydı.</summary>
public sealed class CustomRange
{
    public string Range { get; set; } = "";
    public string Company { get; set; } = "";
    public string? Note { get; set; }
}

public sealed class CompanySettings
{
    public List<CompanyStyle> Companies { get; set; } = new();
    public List<CustomRange> CustomRanges { get; set; } = new();
}
