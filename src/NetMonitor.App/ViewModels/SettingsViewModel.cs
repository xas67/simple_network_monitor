using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Services;
using NetMonitor.Storage;

namespace NetMonitor.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IDataStore _store;
    private readonly IDataLocation _location;
    private readonly IBackupService _backup;
    private readonly SettingsService _settings;

    public SettingsViewModel(IDataStore store, IDataLocation location, IBackupService backup, SettingsService settings)
    {
        _store = store;
        _location = location;
        _backup = backup;
        _settings = settings;
        _settings.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(Load);
        _store.Changed += (_, key) => { if (key is null) Application.Current?.Dispatcher.BeginInvoke(() => CurrentDataFolder = _store.DataFolder); };
        Sections = store.Sections.Select(s => s.DisplayName).ToList();
        Modules = ModuleCatalog.Create().Select(m => m.Name).ToList();
        Load();
    }

    public IReadOnlyList<string> Sections { get; }
    public IReadOnlyList<string> Modules { get; }
    public string Version => $"Sürüm {Envelope.AppVersion}";
    public string DefaultDataFolder => _location.DefaultDataFolder;

    [ObservableProperty] private string _currentDataFolder = "";
    [ObservableProperty] private string _newDataFolder = "";
    [ObservableProperty] private bool _copyExisting = true;
    [ObservableProperty] private double _refreshIntervalSeconds;
    [ObservableProperty] private int _keepClosedSeconds;
    [ObservableProperty] private int _maxHistory;
    [ObservableProperty] private bool _autoBackupBeforeImport;
    [ObservableProperty] private string _asnUrlV4 = "";
    [ObservableProperty] private string _asnUrlV6 = "";
    [ObservableProperty] private bool _importMerge = true;
    [ObservableProperty] private string _statusText = "";

    private void Load()
    {
        var s = _settings.Current;
        CurrentDataFolder = _store.DataFolder;
        NewDataFolder = _store.DataFolder;
        RefreshIntervalSeconds = s.RefreshIntervalSeconds;
        KeepClosedSeconds = s.KeepClosedSeconds;
        MaxHistory = s.MaxHistory;
        AutoBackupBeforeImport = s.AutoBackupBeforeImport;
        AsnUrlV4 = s.AsnDatabaseUrlV4;
        AsnUrlV6 = s.AsnDatabaseUrlV6;
    }

    [RelayCommand]
    private void SaveSettings()
    {
        _settings.Update(s =>
        {
            s.RefreshIntervalSeconds = Math.Clamp(RefreshIntervalSeconds, 0.5, 60);
            s.KeepClosedSeconds = Math.Clamp(KeepClosedSeconds, 0, 3600);
            s.MaxHistory = Math.Clamp(MaxHistory, 100, 1_000_000);
            s.AutoBackupBeforeImport = AutoBackupBeforeImport;
            s.AsnDatabaseUrlV4 = AsnUrlV4.Trim();
            s.AsnDatabaseUrlV6 = AsnUrlV6.Trim();
        });
        StatusText = "Ayarlar kaydedildi.";
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Verilerin tutulacağı klasörü seçin", InitialDirectory = CurrentDataFolder };
        if (dlg.ShowDialog() == true) NewDataFolder = dlg.FolderName;
    }

    [RelayCommand]
    private void UseDefaultFolder() => NewDataFolder = _location.DefaultDataFolder;

    [RelayCommand]
    private void ApplyFolder()
    {
        if (string.IsNullOrWhiteSpace(NewDataFolder)) return;
        try
        {
            var target = Path.GetFullPath(NewDataFolder.Trim());
            _store.ChangeDataFolder(target, CopyExisting);
            StatusText = CopyExisting
                ? $"Veri klasörü değişti ve mevcut veriler kopyalandı: {target}. Eski klasördeki dosyalar silinmedi."
                : $"Veri klasörü değişti: {target}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Klasör değiştirilemedi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        Directory.CreateDirectory(_store.DataFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.DataFolder}\"") { UseShellExecute = true });
    }

    [RelayCommand]
    private void Export()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Verileri dışa aktar",
            Filter = $"Ağ İzleyicisi yedeği (*{BackupService.FileExtension})|*{BackupService.FileExtension}",
            FileName = $"NetMonitor-{DateTime.Now:yyyyMMdd-HHmm}{BackupService.FileExtension}",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            _backup.Export(dlg.FileName);
            StatusText = $"Dışa aktarıldı: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Dışa aktarılamadı", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void Import()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Verileri içe aktar",
            Filter = $"Ağ İzleyicisi yedeği (*{BackupService.FileExtension};*.json)|*{BackupService.FileExtension};*.json|Tüm dosyalar|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var contents = _backup.Inspect(dlg.FileName);
            var names = contents.Select(c => _store.Sections.FirstOrDefault(s => s.Key == c.Key)?.DisplayName ?? c.Key);
            var mode = ImportMerge ? ImportMode.Merge : ImportMode.Replace;
            var question = $"Dosyadaki bölümler: {string.Join(", ", names)}\n\n" +
                           (mode == ImportMode.Merge
                               ? "Mevcut verilerle BİRLEŞTİRİLECEK."
                               : "Mevcut verilerin YERİNE GEÇECEK.") +
                           (AutoBackupBeforeImport ? "\nÖnce mevcut verilerin otomatik yedeği alınacak." : "") +
                           "\n\nDevam edilsin mi?";
            if (MessageBox.Show(question, "İçe aktar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            var result = _backup.Import(dlg.FileName, mode);
            var msg = $"{result.ImportedSections.Count} bölüm içe aktarıldı.";
            if (result.AutoBackupPath is not null) msg += $"\nÖnceki verilerin yedeği: {result.AutoBackupPath}";
            if (result.Warnings.Count > 0) msg += "\n\nUyarılar:\n" + string.Join("\n", result.Warnings);
            StatusText = $"{result.ImportedSections.Count} bölüm içe aktarıldı.";
            MessageBox.Show(msg, "İçe aktarma tamamlandı", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "İçe aktarılamadı", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
