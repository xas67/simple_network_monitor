using System.Text.Json.Nodes;

namespace NetMonitor.Core.Abstractions;

/// <summary>
/// Bir veri bölümünü bir şema sürümünden bir sonrakine yükseltir.
/// Örn. FromVersion = 1 olan göç, sürüm 1 verisini sürüm 2'ye çevirir.
/// </summary>
public interface IDataMigration
{
    int FromVersion { get; }
    JsonNode Migrate(JsonNode data);
}

/// <summary>Basit, lambda ile tanımlanan göç.</summary>
public sealed class DataMigration(int fromVersion, Func<JsonNode, JsonNode> migrate) : IDataMigration
{
    public int FromVersion { get; } = fromVersion;
    public JsonNode Migrate(JsonNode data) => migrate(data);
}

/// <summary>
/// Kalıcı olarak saklanan, sürümlenen ve içe/dışa aktarılabilen bir veri bölümü.
/// Her modül kendi bölümlerini tanımlar ve DI'a kaydeder; depolama ve yedekleme katmanı
/// kayıtlı tüm bölümleri otomatik olarak tanır. Yeni bir özellik eklemek = yeni bir bölüm kaydetmek.
/// </summary>
public interface IDataSection
{
    /// <summary>Dosya adı olarak da kullanılır: {Key}.json</summary>
    string Key { get; }
    string DisplayName { get; }
    int CurrentVersion { get; }
    Type DataType { get; }
    IReadOnlyList<IDataMigration> Migrations { get; }
    object CreateDefault();

    /// <summary>İçe aktarmada "birleştir" seçildiğinde mevcut veri ile gelen veriyi birleştirir.</summary>
    object Merge(object existing, object incoming);
}

public abstract class DataSection<T> : IDataSection where T : class, new()
{
    public abstract string Key { get; }
    public abstract string DisplayName { get; }
    public virtual int CurrentVersion => 1;
    public Type DataType => typeof(T);
    public virtual IReadOnlyList<IDataMigration> Migrations => Array.Empty<IDataMigration>();

    public virtual T CreateDefaultData() => new();
    protected virtual T MergeData(T existing, T incoming) => incoming;

    object IDataSection.CreateDefault() => CreateDefaultData();
    object IDataSection.Merge(object existing, object incoming) => MergeData((T)existing, (T)incoming);
}

/// <summary>Bölümlerin okunup yazıldığı depo.</summary>
public interface IDataStore
{
    /// <summary>Verilerin tutulduğu klasör.</summary>
    string DataFolder { get; }

    IReadOnlyList<IDataSection> Sections { get; }

    T Load<T>(DataSection<T> section) where T : class, new();
    void Save<T>(DataSection<T> section, T data) where T : class, new();

    object Load(IDataSection section);
    void Save(IDataSection section, object data);

    /// <summary>Veri klasörünü değiştirir. moveExisting true ise mevcut dosyalar yeni klasöre kopyalanır.</summary>
    void ChangeDataFolder(string newFolder, bool moveExisting);

    /// <summary>Bir bölüm kaydedildiğinde veya klasör değiştiğinde (bölüm anahtarı; klasör değişiminde null).</summary>
    event EventHandler<string?>? Changed;
}

public enum ImportMode
{
    /// <summary>Gelen veri mevcut verinin yerine geçer.</summary>
    Replace,
    /// <summary>Gelen veri mevcut veriyle birleştirilir.</summary>
    Merge,
}

public sealed record ImportResult(
    IReadOnlyList<string> ImportedSections,
    IReadOnlyList<string> SkippedSections,
    IReadOnlyList<string> Warnings,
    string? AutoBackupPath);

/// <summary>Tüm verinin tek dosya olarak dışa ve içe aktarılması.</summary>
public interface IBackupService
{
    /// <summary>Seçilen (null ise tümü) bölümleri tek bir .nmbackup (zip) dosyasına yazar.</summary>
    void Export(string filePath, IEnumerable<string>? sectionKeys = null);

    ImportResult Import(string filePath, ImportMode mode, IEnumerable<string>? sectionKeys = null);

    /// <summary>Dosyadaki bölümleri ve sürümlerini listeler (içe aktarmadan önce önizleme).</summary>
    IReadOnlyList<(string Key, int SchemaVersion)> Inspect(string filePath);

    /// <summary>Veri klasöründeki Backups altına zaman damgalı yedek alır.</summary>
    string CreateAutoBackup(string reason);
}
