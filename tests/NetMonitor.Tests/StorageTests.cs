using System.Text.Json.Nodes;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Storage;

namespace NetMonitor.Tests;

public class StorageTests
{
    [Fact]
    public void Default_data_folder_is_used_when_nothing_chosen()
    {
        using var env = new TestEnv();
        Assert.Equal(env.Dir.File("data"), env.Store.DataFolder);
        Assert.True(Directory.Exists(env.Store.DataFolder));
    }

    [Fact]
    public void Saves_and_loads_with_envelope()
    {
        using var env = new TestEnv();
        env.Store.Save(env.SettingsSection, new AppSettings { RefreshIntervalSeconds = 5 });

        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(env.Store.DataFolder, "settings.json")))!;
        Assert.Equal("NetMonitor", json["format"]!.GetValue<string>());
        Assert.Equal(1, json["schemaVersion"]!.GetValue<int>());

        Assert.Equal(5, env.Store.Load(env.SettingsSection).RefreshIntervalSeconds);
    }

    [Fact]
    public void Changing_folder_copies_data_and_is_remembered()
    {
        using var env = new TestEnv();
        env.Store.Save(env.SettingsSection, new AppSettings { MaxHistory = 1234 });
        var newFolder = env.Dir.File("elsewhere");

        env.Store.ChangeDataFolder(newFolder, moveExisting: true);

        Assert.Equal(newFolder, env.Store.DataFolder);
        Assert.Equal(1234, env.Store.Load(env.SettingsSection).MaxHistory);
        Assert.Equal(newFolder, env.Location.GetDataFolder());
        // Eski klasördeki dosya silinmez.
        Assert.True(File.Exists(Path.Combine(env.Dir.File("data"), "settings.json")));
    }

    [Fact]
    public void Corrupt_file_is_moved_aside_not_deleted()
    {
        using var env = new TestEnv();
        File.WriteAllText(Path.Combine(env.Store.DataFolder, "block-rules.json"), "{ bozuk");

        var rules = env.Store.Load(env.RulesSection);

        Assert.Empty(rules.Rules);
        Assert.Single(env.Store.Warnings);
        Assert.Single(Directory.GetFiles(Path.Combine(env.Store.DataFolder, "Backups", "corrupt")));
    }

    // --- Şema göçü: sürüm 1'de "note" alanı vardı, sürüm 2'de "notes" listesine dönüştü. ---
    public sealed class NotesV2 { public List<string> Notes { get; set; } = new(); }

    public sealed class NotesSection(int version) : DataSection<NotesV2>
    {
        public override string Key => "notes";
        public override string DisplayName => "Notlar";
        public override int CurrentVersion => version;
        public override IReadOnlyList<IDataMigration> Migrations =>
        [
            new DataMigration(1, data =>
            {
                var note = data["note"]?.GetValue<string>();
                return new JsonObject { ["notes"] = new JsonArray(note is null ? [] : [JsonValue.Create(note)]) };
            }),
        ];
    }

    public sealed class NotesV1 { public string? Note { get; set; } }
    public sealed class NotesV1Section : DataSection<NotesV1>
    {
        public override string Key => "notes";
        public override string DisplayName => "Notlar";
    }

    [Fact]
    public void Old_files_are_migrated_and_original_is_backed_up()
    {
        using var env = new TestEnv();
        var v1 = new NotesV1Section();
        var oldStore = new JsonDataStore(env.Location, [v1]);
        oldStore.Save(v1, new NotesV1 { Note = "merhaba" });

        var newStore = new JsonDataStore(env.Location, [new NotesSection(2)]);
        var loaded = newStore.Load(new NotesSection(2));

        Assert.Equal(["merhaba"], loaded.Notes);
        Assert.Single(Directory.GetFiles(Path.Combine(env.Store.DataFolder, "Backups", "migrations")));
    }

    [Fact]
    public void Export_then_import_replace_round_trips_everything()
    {
        using var env = new TestEnv();
        var backup = new BackupService(env.Store);
        env.Store.Save(env.RulesSection, new BlockRuleSet { Rules = [new BlockRule { Range = "1.2.3.0/24", Note = "deneme" }] });
        env.Store.Save(env.SettingsSection, new AppSettings { RefreshIntervalSeconds = 7 });
        var file = env.Dir.File("yedek.nmbackup");
        backup.Export(file);

        // Verileri boz
        env.Store.Save(env.RulesSection, new BlockRuleSet());
        env.Store.Save(env.SettingsSection, new AppSettings());

        var result = backup.Import(file, ImportMode.Replace);

        Assert.Equal(3, result.ImportedSections.Count);
        Assert.NotNull(result.AutoBackupPath);
        Assert.True(File.Exists(result.AutoBackupPath));
        Assert.Equal("1.2.3.0/24", Assert.Single(env.Store.Load(env.RulesSection).Rules).Range);
        Assert.Equal(7, env.Store.Load(env.SettingsSection).RefreshIntervalSeconds);
    }

    [Fact]
    public void Import_merge_keeps_existing_rules()
    {
        using var env = new TestEnv();
        var backup = new BackupService(env.Store);
        env.Store.Save(env.RulesSection, new BlockRuleSet { Rules = [new BlockRule { Range = "1.1.1.1" }] });
        var file = env.Dir.File("yedek.nmbackup");
        backup.Export(file);

        env.Store.Save(env.RulesSection, new BlockRuleSet { Rules = [new BlockRule { Range = "2.2.2.2" }] });
        backup.Import(file, ImportMode.Merge);

        var ranges = env.Store.Load(env.RulesSection).Rules.Select(r => r.Range).OrderBy(r => r).ToList();
        Assert.Equal(["1.1.1.1", "2.2.2.2"], ranges);
    }

    [Fact]
    public void Backup_from_older_version_is_upgraded_on_import()
    {
        using var env = new TestEnv();
        var v1 = new NotesV1Section();
        using var oldEnv = new TestEnv(v1);
        oldEnv.Store.Save(v1, new NotesV1 { Note = "eski" });
        var file = oldEnv.Dir.File("eski.nmbackup");
        new BackupService(oldEnv.Store).Export(file);

        var v2 = new NotesSection(2);
        using var newEnv = new TestEnv(v2);
        var result = new BackupService(newEnv.Store).Import(file, ImportMode.Replace);

        Assert.Contains("notes", result.ImportedSections);
        Assert.Equal(["eski"], newEnv.Store.Load(v2).Notes);
    }

    [Fact]
    public void Unknown_sections_are_skipped_with_warning()
    {
        var v1 = new NotesV1Section();
        using var oldEnv = new TestEnv(v1);
        oldEnv.Store.Save(v1, new NotesV1 { Note = "x" });
        var file = oldEnv.Dir.File("b.nmbackup");
        new BackupService(oldEnv.Store).Export(file);

        using var env = new TestEnv();
        var result = new BackupService(env.Store).Import(file, ImportMode.Merge);

        Assert.Contains("notes", result.SkippedSections);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Single_section_json_can_be_imported()
    {
        using var env = new TestEnv();
        env.Store.Save(env.RulesSection, new BlockRuleSet { Rules = [new BlockRule { Range = "9.9.9.9" }] });
        var copy = env.Dir.File("kurallar.json");
        File.Copy(Path.Combine(env.Store.DataFolder, "block-rules.json"), copy);
        env.Store.Save(env.RulesSection, new BlockRuleSet());

        new BackupService(env.Store).Import(copy, ImportMode.Replace);

        Assert.Equal("9.9.9.9", Assert.Single(env.Store.Load(env.RulesSection).Rules).Range);
    }
}
