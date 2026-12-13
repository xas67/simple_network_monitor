using System.Text.Json;
using NetMonitor.Core.Abstractions;

namespace NetMonitor.Storage;

/// <summary>
/// Her bölümü veri klasöründe ayrı bir JSON dosyası olarak saklar ({key}.json).
/// Eski sürümle yazılmış dosyalar yüklenirken yükseltilir; yükseltmeden önce eski dosya
/// Backups\migrations altına kopyalanır, böylece hiçbir veri kaybolmaz.
/// </summary>
public sealed class JsonDataStore : IDataStore
{
    private readonly IDataLocation _location;
    private readonly object _gate = new();
    private readonly List<IDataSection> _sections;
    private readonly HashSet<string> _newerFilesPreserved = new();

    public JsonDataStore(IDataLocation location, IEnumerable<IDataSection> sections)
    {
        _location = location;
        _sections = sections.ToList();
        var dupes = _sections.GroupBy(s => s.Key).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (dupes.Count > 0) throw new InvalidOperationException($"Aynı anahtarla birden fazla veri bölümü: {string.Join(", ", dupes)}");
        DataFolder = location.GetDataFolder();
        Directory.CreateDirectory(DataFolder);
    }

    public string DataFolder { get; private set; }
    public IReadOnlyList<IDataSection> Sections => _sections;
    public event EventHandler<string?>? Changed;

    /// <summary>Yükleme sırasında oluşan uyarılar (bozuk dosya, yeni sürüm vb.).</summary>
    public List<string> Warnings { get; } = new();

    public string PathFor(IDataSection section) => Path.Combine(DataFolder, section.Key + ".json");

    public T Load<T>(DataSection<T> section) where T : class, new() => (T)Load((IDataSection)section);

    public void Save<T>(DataSection<T> section, T data) where T : class, new() => Save((IDataSection)section, data);

    public object Load(IDataSection section)
    {
        lock (_gate)
        {
            var path = PathFor(section);
            if (!File.Exists(path)) return section.CreateDefault();
            try
            {
                var file = Envelope.Read(File.ReadAllText(path));
                if (file.SchemaVersion < section.CurrentVersion)
                    BackupFile(path, Path.Combine("migrations", $"{section.Key}.v{file.SchemaVersion}.{Stamp()}.json"));
                if (file.SchemaVersion > section.CurrentVersion && _newerFilesPreserved.Add(section.Key))
                    BackupFile(path, Path.Combine("newer-version", $"{section.Key}.v{file.SchemaVersion}.{Stamp()}.json"));
                return Envelope.Upgrade(section, file, Warnings);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or FormatException)
            {
                // Bozuk dosyayı silme: kenara al, varsayılanla devam et.
                var moved = BackupFile(path, Path.Combine("corrupt", $"{section.Key}.{Stamp()}.json"));
                Warnings.Add($"'{section.DisplayName}' okunamadı ({ex.Message}). Dosya şuraya taşındı: {moved}");
                return section.CreateDefault();
            }
        }
    }

    public void Save(IDataSection section, object data)
    {
        lock (_gate)
        {
            var json = Envelope.Wrap(section, data).ToJsonString(Json.Options);
            AtomicFile.WriteAllText(PathFor(section), json);
        }
        Changed?.Invoke(this, section.Key);
    }

    public void ChangeDataFolder(string newFolder, bool moveExisting)
    {
        newFolder = Path.GetFullPath(newFolder);
        lock (_gate)
        {
            if (string.Equals(Path.GetFullPath(DataFolder).TrimEnd(Path.DirectorySeparatorChar),
                    newFolder.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(newFolder);
            if (moveExisting) CopyDirectory(DataFolder, newFolder);
            _location.SetDataFolder(newFolder);
            DataFolder = newFolder;
        }
        Changed?.Invoke(this, null);
    }

    private static void CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            var dest = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            // Hedefte aynı dosya varsa üzerine yazmadan önce yedeğini al.
            if (File.Exists(dest))
                File.Copy(dest, dest + $".{Stamp()}.bak", overwrite: false);
            File.Copy(file, dest, overwrite: true);
        }
    }

    private string BackupFile(string path, string relativeTarget)
    {
        var target = Path.Combine(DataFolder, "Backups", relativeTarget);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(path, target, overwrite: true);
        return target;
    }

    internal static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
}
