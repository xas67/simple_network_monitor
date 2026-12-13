using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Services;

namespace NetMonitor.IpInfo;

/// <summary>
/// ASN veritabanı dosyalarını veri klasöründeki "ipdb" altında yönetir: indirir, yükler, bilgi verir.
/// </summary>
public sealed class AsnDatabaseManager
{
    public const string FolderName = "ipdb";
    public const string FileV4 = "ip2asn-v4.tsv.gz";
    public const string FileV6 = "ip2asn-v6.tsv.gz";

    private readonly IDataStore _store;
    private readonly SettingsService _settings;

    public AsnDatabaseManager(IDataStore store, SettingsService settings)
    {
        _store = store;
        _settings = settings;
        _store.Changed += (_, key) => { if (key is null) _ = LoadAsync(); };
    }

    public RangeTable<AsnEntry>? Table { get; private set; }
    public DateTime? LoadedFileDate { get; private set; }
    public event EventHandler? Reloaded;

    public string Folder => Path.Combine(_store.DataFolder, FolderName);

    public bool HasDatabase => File.Exists(Path.Combine(Folder, FileV4)) || File.Exists(Path.Combine(Folder, FileV6));

    public Task LoadAsync() => Task.Run(Load);

    public void Load()
    {
        var items = new List<(Core.Net.IpRange, AsnEntry)>();
        DateTime? date = null;
        foreach (var name in new[] { FileV4, FileV6 })
        {
            var path = Path.Combine(Folder, name);
            if (!File.Exists(path)) continue;
            items.AddRange(AsnDatabase.ReadTsv(path));
            var d = File.GetLastWriteTime(path);
            if (date is null || d > date) date = d;
        }
        Table = items.Count > 0 ? new RangeTable<AsnEntry>(items) : null;
        LoadedFileDate = date;
        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Veritabanını Ayarlar'daki adreslerden indirir ve yükler.</summary>
    public async Task DownloadAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Folder);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NetMonitor/1.0");
        var s = _settings.Current;
        foreach (var (url, file) in new[] { (s.AsnDatabaseUrlV4, FileV4), (s.AsnDatabaseUrlV6, FileV6) })
        {
            if (string.IsNullOrWhiteSpace(url)) continue;
            progress?.Report($"İndiriliyor: {url}");
            var target = Path.Combine(Folder, file);
            var temp = target + ".download";
            using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(temp);
                await src.CopyToAsync(dst, ct);
            }
            // Bozuk indirme mevcut veritabanının yerine geçmesin: önce test et.
            if (!AsnDatabase.ReadTsv(temp).Any())
            {
                File.Delete(temp);
                throw new InvalidDataException($"İndirilen dosya geçerli bir ASN veritabanı değil: {url}");
            }
            File.Move(temp, target, overwrite: true);
        }
        progress?.Report("Yükleniyor...");
        await LoadAsync();
        progress?.Report($"Hazır: {Table?.Count ?? 0:N0} aralık");
    }

    /// <summary>Kullanıcının elle indirdiği bir .tsv/.tsv.gz dosyasını veritabanı olarak ekler.</summary>
    public async Task ImportFileAsync(string path)
    {
        if (!AsnDatabase.ReadTsv(path).Any())
            throw new InvalidDataException("Dosya geçerli bir ip2asn veritabanı değil.");
        Directory.CreateDirectory(Folder);
        bool v6 = Path.GetFileName(path).Contains("v6", StringComparison.OrdinalIgnoreCase);
        var gz = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);
        var target = Path.Combine(Folder, v6 ? FileV6 : FileV4);
        if (gz)
        {
            File.Copy(path, target, overwrite: true);
        }
        else
        {
            await using var src = File.OpenRead(path);
            await using var dst = File.Create(target);
            await using var zip = new System.IO.Compression.GZipStream(dst, System.IO.Compression.CompressionLevel.Optimal);
            await src.CopyToAsync(zip);
        }
        await LoadAsync();
    }
}
