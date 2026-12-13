using System.Text.Json;

namespace NetMonitor.Storage;

/// <summary>
/// Veri klasörünün nerede olduğunu saklar. Bu bilgi veri klasörünün içinde tutulamayacağı için
/// %APPDATA%\NetMonitor\location.json dosyasında durur.
/// </summary>
public interface IDataLocation
{
    string GetDataFolder();
    void SetDataFolder(string folder);
    string DefaultDataFolder { get; }
}

public sealed class FileDataLocation : IDataLocation
{
    private readonly string _bootstrapFile;

    public FileDataLocation(string? bootstrapFile = null, string? defaultDataFolder = null)
    {
        _bootstrapFile = bootstrapFile ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetMonitor", "location.json");
        DefaultDataFolder = defaultDataFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NetMonitor");
    }

    /// <summary>Kullanıcı bir şey seçmediyse Belgeler\NetMonitor.</summary>
    public string DefaultDataFolder { get; }

    private sealed class LocationFile
    {
        public string? DataFolder { get; set; }
    }

    public string GetDataFolder()
    {
        try
        {
            if (File.Exists(_bootstrapFile))
            {
                var loc = JsonSerializer.Deserialize<LocationFile>(File.ReadAllText(_bootstrapFile), Json.Options);
                if (!string.IsNullOrWhiteSpace(loc?.DataFolder)) return loc.DataFolder;
            }
        }
        catch (Exception) { /* bozuk dosya: varsayılana dön */ }
        return DefaultDataFolder;
    }

    public void SetDataFolder(string folder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_bootstrapFile)!);
        AtomicFile.WriteAllText(_bootstrapFile,
            JsonSerializer.Serialize(new LocationFile { DataFolder = Path.GetFullPath(folder) }, Json.Options));
    }
}
