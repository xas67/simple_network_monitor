using System.Text.Json;
using System.Text.Json.Nodes;
using NetMonitor.Core.Abstractions;

namespace NetMonitor.Storage;

/// <summary>
/// Her veri dosyası bu zarfın içinde saklanır:
/// { "format": "NetMonitor", "section": "...", "schemaVersion": 1, "appVersion": "...", "savedAt": "...", "data": { ... } }
/// Şema sürümü sayesinde ileride veri yapısı değişse de eski dosyalar yükseltilerek okunur.
/// </summary>
public static class Envelope
{
    public const string FormatName = "NetMonitor";

    public static string AppVersion =>
        typeof(Envelope).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public static JsonObject Wrap(IDataSection section, object data) => new()
    {
        ["format"] = FormatName,
        ["section"] = section.Key,
        ["schemaVersion"] = section.CurrentVersion,
        ["appVersion"] = AppVersion,
        ["savedAt"] = DateTimeOffset.Now.ToString("O"),
        ["data"] = JsonSerializer.SerializeToNode(data, section.DataType, Json.Options),
    };

    public sealed record Unwrapped(string Section, int SchemaVersion, JsonNode Data);

    public static Unwrapped Read(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        }) as JsonObject ?? throw new InvalidDataException("Dosya bir JSON nesnesi değil.");

        if (root["format"]?.GetValue<string>() != FormatName)
            throw new InvalidDataException("Bu dosya bir Ağ İzleyicisi veri dosyası değil.");

        string section = root["section"]?.GetValue<string>() ?? throw new InvalidDataException("Bölüm adı eksik.");
        int version = root["schemaVersion"]?.GetValue<int>() ?? 1;
        var data = root["data"]?.DeepClone() ?? new JsonObject();
        return new Unwrapped(section, version, data);
    }

    /// <summary>Göçleri sırayla uygular ve bölümün güncel türüne çevirir.</summary>
    public static object Upgrade(IDataSection section, Unwrapped file, List<string>? warnings = null)
    {
        var data = file.Data;
        int version = file.SchemaVersion;

        if (version > section.CurrentVersion)
        {
            warnings?.Add($"'{section.DisplayName}' daha yeni bir sürümle kaydedilmiş (şema {version} > {section.CurrentVersion}). Tanınan alanlar okundu.");
        }

        while (version < section.CurrentVersion)
        {
            var migration = section.Migrations.FirstOrDefault(m => m.FromVersion == version)
                ?? throw new InvalidDataException($"'{section.Key}' için sürüm {version} → {version + 1} göçü tanımlı değil.");
            data = migration.Migrate(data);
            version++;
        }

        return data.Deserialize(section.DataType, Json.Options) ?? section.CreateDefault();
    }
}
