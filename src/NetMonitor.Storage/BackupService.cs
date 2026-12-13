using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NetMonitor.Core.Abstractions;

namespace NetMonitor.Storage;

/// <summary>
/// Verilerin tamamını tek bir .nmbackup dosyasına (zip) aktarır ve geri yükler.
/// Zip içinde manifest.json ve her bölüm için {key}.json (zarf biçiminde) bulunur.
/// Eski sürümden alınmış yedekler içe aktarılırken otomatik yükseltilir.
/// </summary>
public sealed class BackupService(IDataStore store) : IBackupService
{
    public const string FileExtension = ".nmbackup";
    private const string ManifestName = "manifest.json";

    public void Export(string filePath, IEnumerable<string>? sectionKeys = null)
    {
        var keys = sectionKeys?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sections = store.Sections.Where(s => keys is null || keys.Contains(s.Key)).ToList();

        var manifest = new JsonObject
        {
            ["format"] = Envelope.FormatName + "Backup",
            ["appVersion"] = Envelope.AppVersion,
            ["createdAt"] = DateTimeOffset.Now.ToString("O"),
            ["machine"] = Environment.MachineName,
            ["sections"] = new JsonArray(sections.Select(s => (JsonNode)new JsonObject
            {
                ["key"] = s.Key,
                ["name"] = s.DisplayName,
                ["schemaVersion"] = s.CurrentVersion,
                ["file"] = s.Key + ".json",
            }).ToArray()),
        };

        var dir = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp");
        using (var fs = File.Create(temp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            WriteEntry(zip, ManifestName, manifest.ToJsonString(Json.Options));
            foreach (var s in sections)
                WriteEntry(zip, s.Key + ".json", Envelope.Wrap(s, store.Load(s)).ToJsonString(Json.Options));
        }
        File.Move(temp, filePath, overwrite: true);
    }

    public IReadOnlyList<(string Key, int SchemaVersion)> Inspect(string filePath)
    {
        using var zip = ZipFile.OpenRead(filePath);
        return ReadFiles(zip).Select(f => (f.Section, f.SchemaVersion)).ToList();
    }

    public ImportResult Import(string filePath, ImportMode mode, IEnumerable<string>? sectionKeys = null)
    {
        var keys = sectionKeys?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var imported = new List<string>();
        var skipped = new List<string>();

        // Önce dosyanın tamamını oku ve doğrula; hata varsa hiçbir şeye dokunma.
        List<(IDataSection Section, object Data)> pending = new();
        using (var zip = OpenAny(filePath, out var single))
        {
            var files = single is not null ? [single] : ReadFiles(zip!);
            foreach (var file in files)
            {
                if (keys is not null && !keys.Contains(file.Section)) continue;
                var section = store.Sections.FirstOrDefault(s => s.Key == file.Section);
                if (section is null)
                {
                    skipped.Add(file.Section);
                    warnings.Add($"'{file.Section}' bölümü bu sürümde tanınmıyor, atlandı.");
                    continue;
                }
                pending.Add((section, Envelope.Upgrade(section, file, warnings)));
            }
        }

        string? autoBackup = null;
        if (pending.Count > 0 && store.Sections.Any(s => s.Key == "settings"))
        {
            bool wantBackup = true;
            if (store.Sections.FirstOrDefault(s => s.Key == "settings") is DataSection<Core.Models.AppSettings> ss)
                wantBackup = store.Load(ss).AutoBackupBeforeImport;
            if (wantBackup) autoBackup = CreateAutoBackup("before-import");
        }

        foreach (var (section, data) in pending)
        {
            var final = mode == ImportMode.Merge ? section.Merge(store.Load(section), data) : data;
            store.Save(section, final);
            imported.Add(section.Key);
        }

        return new ImportResult(imported, skipped, warnings, autoBackup);
    }

    public string CreateAutoBackup(string reason)
    {
        var path = Path.Combine(store.DataFolder, "Backups", $"auto-{reason}-{JsonDataStore.Stamp()}{FileExtension}");
        Export(path);
        return path;
    }

    /// <summary>Hem .nmbackup (zip) hem de tek bir bölüm .json dosyası içe aktarılabilir.</summary>
    private static ZipArchive? OpenAny(string filePath, out Envelope.Unwrapped? single)
    {
        single = null;
        using (var probe = File.OpenRead(filePath))
        {
            Span<byte> head = stackalloc byte[2];
            int read = probe.Read(head);
            bool isZip = read == 2 && head[0] == (byte)'P' && head[1] == (byte)'K';
            if (!isZip)
            {
                probe.Close();
                single = Envelope.Read(File.ReadAllText(filePath));
                return null;
            }
        }
        return ZipFile.OpenRead(filePath);
    }

    private static List<Envelope.Unwrapped> ReadFiles(ZipArchive zip)
    {
        var manifestEntry = zip.GetEntry(ManifestName) ?? throw new InvalidDataException("Yedek dosyasında manifest.json yok.");
        var manifest = JsonNode.Parse(ReadEntry(manifestEntry)) as JsonObject
            ?? throw new InvalidDataException("manifest.json okunamadı.");
        if (manifest["format"]?.GetValue<string>() != Envelope.FormatName + "Backup")
            throw new InvalidDataException("Bu dosya bir Ağ İzleyicisi yedeği değil.");

        var result = new List<Envelope.Unwrapped>();
        foreach (var node in manifest["sections"]?.AsArray() ?? new JsonArray())
        {
            var fileName = node?["file"]?.GetValue<string>();
            if (fileName is null) continue;
            // Zip içinden yalnızca düz dosya adlarını kabul et.
            if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains("..")) continue;
            var entry = zip.GetEntry(fileName);
            if (entry is null) continue;
            result.Add(Envelope.Read(ReadEntry(entry)));
        }
        return result;
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        using var r = new StreamReader(entry.Open(), Encoding.UTF8);
        return r.ReadToEnd();
    }
}
