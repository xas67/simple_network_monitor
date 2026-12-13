using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;
using NetMonitor.Core.Sections;
using NetMonitor.Core.Services;
using NetMonitor.IpInfo;

namespace NetMonitor.App.ViewModels;

public sealed partial class CompanyRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _color = "#808080";
    [ObservableProperty] private string _patterns = "";

    public static CompanyRowViewModel From(CompanyStyle s) => new()
    {
        Name = s.Name,
        Color = s.Color,
        Patterns = string.Join(", ", s.Patterns),
    };

    public CompanyStyle ToModel() => new()
    {
        Name = Name.Trim(),
        Color = Color.Trim().ToUpperInvariant(),
        Patterns = Patterns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
    };
}

public sealed partial class CustomRangeRowViewModel : ObservableObject
{
    [ObservableProperty] private string _range = "";
    [ObservableProperty] private string _company = "";
    [ObservableProperty] private string _note = "";
}

public sealed partial class CompaniesViewModel : ObservableObject
{
    private readonly CompanySettingsService _service;
    private readonly AsnDatabaseManager _asn;
    private readonly ConnectionMonitor _monitor;

    public CompaniesViewModel(CompanySettingsService service, AsnDatabaseManager asn, ConnectionMonitor monitor)
    {
        _service = service;
        _asn = asn;
        _monitor = monitor;
        _service.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(Load);
        _asn.Reloaded += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            UpdateAsnStatus();
            _monitor.RefreshOwners();
        });
        Load();
        UpdateAsnStatus();
    }

    public ObservableCollection<CompanyRowViewModel> Companies { get; } = new();
    public ObservableCollection<CustomRangeRowViewModel> CustomRanges { get; } = new();

    [ObservableProperty] private CompanyRowViewModel? _selectedCompany;
    [ObservableProperty] private CustomRangeRowViewModel? _selectedRange;
    [ObservableProperty] private string _asnStatus = "";
    [ObservableProperty] private bool _isBusy;

    private void Load()
    {
        Companies.Clear();
        foreach (var c in _service.Current.Companies) Companies.Add(CompanyRowViewModel.From(c));
        CustomRanges.Clear();
        foreach (var r in _service.Current.CustomRanges)
            CustomRanges.Add(new CustomRangeRowViewModel { Range = r.Range, Company = r.Company, Note = r.Note ?? "" });
    }

    private void UpdateAsnStatus()
    {
        AsnStatus = _asn.Table is { } t
            ? $"ASN veritabanı yüklü: {t.Count:N0} aralık (dosya tarihi {_asn.LoadedFileDate:d})."
            : "ASN veritabanı yok. Şu an yalnızca program içindeki yaklaşık {0} firma aralığı kullanılıyor. Tam sonuç için indirin."
                .Replace("{0}", "40");
    }

    [RelayCommand]
    private void Save()
    {
        var errors = new List<string>();
        foreach (var c in Companies)
        {
            if (string.IsNullOrWhiteSpace(c.Name)) errors.Add("Firma adı boş olamaz.");
            if (!CompanyColors.IsValidHex(c.Color.Trim())) errors.Add($"'{c.Name}' için renk #RRGGBB biçiminde olmalı.");
        }
        foreach (var r in CustomRanges)
        {
            if (!IpRange.TryParse(r.Range, out _)) errors.Add($"Geçersiz aralık: '{r.Range}'");
            if (string.IsNullOrWhiteSpace(r.Company)) errors.Add($"'{r.Range}' için firma adı boş.");
        }
        if (errors.Count > 0)
        {
            MessageBox.Show(string.Join("\n", errors.Distinct()), "Kaydedilemedi", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _service.Save(new CompanySettings
        {
            Companies = Companies.Select(c => c.ToModel()).ToList(),
            CustomRanges = CustomRanges.Select(r => new CustomRange
            {
                Range = IpRange.Parse(r.Range).ToString(),
                Company = r.Company.Trim(),
                Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            }).ToList(),
        });
    }

    [RelayCommand] private void Revert() => Load();

    [RelayCommand]
    private void AddCompany()
    {
        var row = new CompanyRowViewModel { Name = "Yeni firma", Color = CompanyColors.Generate(Guid.NewGuid().ToString()) };
        Companies.Add(row);
        SelectedCompany = row;
    }

    [RelayCommand]
    private void RemoveCompany()
    {
        if (SelectedCompany is not null) Companies.Remove(SelectedCompany);
    }

    [RelayCommand]
    private void AddRange()
    {
        var row = new CustomRangeRowViewModel { Range = "192.0.2.0/24", Company = "Şirketim" };
        CustomRanges.Add(row);
        SelectedRange = row;
    }

    [RelayCommand]
    private void RemoveRange()
    {
        if (SelectedRange is not null) CustomRanges.Remove(SelectedRange);
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        if (MessageBox.Show("Firma listesi varsayılan renklere döndürülsün mü? Kendi aralıklarınız korunur.",
                "Varsayılanlar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Companies.Clear();
        foreach (var c in DefaultCompanies.Create()) Companies.Add(CompanyRowViewModel.From(c));
    }

    [RelayCommand]
    private async Task DownloadAsn()
    {
        IsBusy = true;
        try
        {
            await _asn.DownloadAsync(new Progress<string>(s => AsnStatus = s));
        }
        catch (Exception ex)
        {
            AsnStatus = "İndirme başarısız: " + ex.Message;
            MessageBox.Show(
                ex.Message + "\n\nDosyayı tarayıcıdan indirip 'Dosyadan yükle' ile de ekleyebilirsiniz (iptoasn.com → ip2asn-v4.tsv.gz).",
                "ASN veritabanı", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ImportAsnFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "ip2asn veritabanı seç",
            Filter = "ip2asn (*.tsv;*.tsv.gz;*.gz)|*.tsv;*.tsv.gz;*.gz|Tüm dosyalar|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        IsBusy = true;
        try
        {
            AsnStatus = "Yükleniyor...";
            await _asn.ImportFileAsync(dlg.FileName);
        }
        catch (Exception ex)
        {
            AsnStatus = "Yüklenemedi: " + ex.Message;
        }
        finally { IsBusy = false; }
    }
}
