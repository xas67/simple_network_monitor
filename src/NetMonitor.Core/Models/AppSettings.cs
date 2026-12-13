namespace NetMonitor.Core.Models;

/// <summary>Genel uygulama ayarları. Veri klasörünün yeri burada değil, ayrı bir önyükleme dosyasında tutulur.</summary>
public sealed class AppSettings
{
    /// <summary>Bağlantı listesinin yenilenme aralığı (saniye).</summary>
    public double RefreshIntervalSeconds { get; set; } = 2;

    /// <summary>Dinleyen portları da göster.</summary>
    public bool ShowListening { get; set; } = false;

    /// <summary>127.0.0.1 gibi yerel döngü bağlantılarını göster.</summary>
    public bool ShowLoopback { get; set; } = false;

    /// <summary>Kapanan bağlantıların listede kaç saniye daha görüneceği.</summary>
    public int KeepClosedSeconds { get; set; } = 30;

    /// <summary>Bellekte tutulacak en fazla geçmiş kaydı.</summary>
    public int MaxHistory { get; set; } = 5000;

    /// <summary>IP → ASN veritabanının indirileceği adres (iptoasn.com, kamu malı lisans).</summary>
    public string AsnDatabaseUrlV4 { get; set; } = "https://iptoasn.com/data/ip2asn-v4.tsv.gz";
    public string AsnDatabaseUrlV6 { get; set; } = "https://iptoasn.com/data/ip2asn-v6.tsv.gz";

    /// <summary>İçe aktarmadan önce mevcut verinin otomatik yedeğini al.</summary>
    public bool AutoBackupBeforeImport { get; set; } = true;
}
