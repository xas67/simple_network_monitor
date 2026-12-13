using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;
using NetMonitor.Core.Services;
using NetMonitor.IpInfo;

namespace NetMonitor.App.ViewModels;

public sealed partial class ConnectionsViewModel : ObservableObject
{
    private readonly ConnectionMonitor _monitor;
    private readonly BlockListService _blocks;
    private readonly IpOwnerLookup _owners;
    private readonly SettingsService _settings;
    private readonly Dictionary<string, ConnectionRowViewModel> _byKey = new();

    public ConnectionsViewModel(ConnectionMonitor monitor, BlockListService blocks, IpOwnerLookup owners,
        SettingsService settings, CompanySettingsService companies)
    {
        _monitor = monitor;
        _blocks = blocks;
        _owners = owners;
        _settings = settings;
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => o is ConnectionRowViewModel r && (string.IsNullOrWhiteSpace(FilterText) || r.Matches(FilterText.Trim()));
        View.SortDescriptions.Add(new SortDescription(nameof(ConnectionRowViewModel.FirstSeen), ListSortDirection.Descending));

        _monitor.Updated += (_, e) => Application.Current?.Dispatcher.BeginInvoke(() => Apply(e));
        _monitor.Error += (_, ex) => Application.Current?.Dispatcher.BeginInvoke(() => StatusText = "Hata: " + ex.Message);
        companies.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() => { _monitor.RefreshOwners(); RefreshAll(); });
        _settings.Changed += (_, _) => Application.Current?.Dispatcher.BeginInvoke(SyncToggles);
        SyncToggles();
    }

    public ObservableCollection<ConnectionRowViewModel> Rows { get; } = new();
    public ICollectionView View { get; }

    [ObservableProperty] private string _filterText = "";
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _statusText = "Başlatılıyor...";
    [ObservableProperty] private ConnectionRowViewModel? _selected;
    [ObservableProperty] private bool _showListening;
    [ObservableProperty] private bool _showLoopback;

    partial void OnFilterTextChanged(string value) => View.Refresh();

    partial void OnIsPausedChanged(bool value)
    {
        if (value) _monitor.Stop(); else _monitor.Start();
        StatusText = value ? "Duraklatıldı" : "İzleniyor";
    }

    partial void OnShowListeningChanged(bool value)
    {
        if (_settings.Current.ShowListening != value) _settings.Update(s => s.ShowListening = value);
    }

    partial void OnShowLoopbackChanged(bool value)
    {
        if (_settings.Current.ShowLoopback != value) _settings.Update(s => s.ShowLoopback = value);
    }

    private void SyncToggles()
    {
        ShowListening = _settings.Current.ShowListening;
        ShowLoopback = _settings.Current.ShowLoopback;
    }

    private void Apply(ConnectionsUpdatedEventArgs e)
    {
        var alive = new HashSet<string>();
        foreach (var rec in e.All)
        {
            alive.Add(rec.Key);
            if (!_byKey.TryGetValue(rec.Key, out var row))
            {
                row = new ConnectionRowViewModel(rec);
                _byKey[rec.Key] = row;
                Rows.Add(row);
            }
            row.Record = rec;
            row.Refresh(_owners.ColorFor);
        }
        foreach (var key in _byKey.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            Rows.Remove(_byKey[key]);
            _byKey.Remove(key);
        }

        int active = e.All.Count(r => r.IsActive);
        int outgoing = e.All.Count(r => r.IsActive && r.Snapshot.Direction == ConnectionDirection.Outgoing);
        int incoming = e.All.Count(r => r.IsActive && r.Snapshot.Direction == ConnectionDirection.Incoming);
        int blocked = e.All.Count(r => r.MatchedRule is not null);
        StatusText = $"{active} etkin bağlantı · {outgoing} giden · {incoming} gelen · {blocked} engelli adrese ait · son güncelleme {DateTime.Now:HH:mm:ss}";
    }

    private void RefreshAll()
    {
        foreach (var row in Rows) row.Refresh(_owners.ColorFor);
    }

    [RelayCommand]
    private void BlockAddress(ConnectionRowViewModel? row) => Block(row, r => IpRange.FromAddress(r).ToString(), "adres");

    [RelayCommand]
    private void BlockSubnet(ConnectionRowViewModel? row) => Block(row, ip =>
        IpRange.Parse(ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? $"{ip}/24" : $"{ip}/64").ToString(), "alt ağ");

    [RelayCommand]
    private void BlockOwnerRange(ConnectionRowViewModel? row)
    {
        if (row?.Record.Owner?.Range is not { } range)
        {
            MessageBox.Show("Bu adres için bilinen bir firma aralığı yok.", "Engelle", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Block(row, _ => range.ToString(), $"{row.Company} aralığı");
    }

    private async void Block(ConnectionRowViewModel? row, Func<System.Net.IPAddress, string> toRange, string what)
    {
        row ??= Selected;
        if (row?.Record.Snapshot.RemoteAddress is not { } ip) return;
        var range = toRange(ip);
        var answer = MessageBox.Show($"{range} ({what}) gelen ve giden yönde engellensin mi?\n\nProgram: {row.ProcessName}\nFirma: {row.Company}",
            "Engelle", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            var note = $"{row.ProcessName} · {row.Company}".Trim(' ', '·');
            await Task.Run(() => _blocks.Add(range, BlockDirection.Both, note));
            if (_blocks.LastErrors.Count > 0)
                MessageBox.Show(string.Join("\n", _blocks.LastErrors), "Güvenlik duvarı", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Engellenemedi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void CopyAddress(ConnectionRowViewModel? row)
    {
        row ??= Selected;
        if (row is not null && row.RemoteAddress.Length > 0) Clipboard.SetText(row.RemoteAddress.Trim('[', ']'));
    }

    [RelayCommand]
    private void ExportCsv()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Bağlantı geçmişini CSV olarak kaydet",
            Filter = "CSV dosyası (*.csv)|*.csv",
            FileName = $"baglantilar-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new StringBuilder();
        // Türkçe Excel ';' ayıracını kullanır.
        sb.AppendLine("İlk görülme;Son görülme;Program;PID;Yol;Protokol;Yön;Yerel adres;Yerel port;Uzak adres;Uzak port;Durum;Firma;ASN;AS adı;Ülke;Engelli");
        foreach (var r in _monitor.History)
        {
            var s = r.Snapshot;
            sb.AppendJoin(';', new[]
            {
                r.FirstSeen.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                r.LastSeen.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                r.ProcessName, s.ProcessId.ToString(CultureInfo.InvariantCulture), r.ProcessPath ?? "",
                s.Protocol.ToString(), s.Direction.ToString(),
                s.LocalAddress.ToString(), s.LocalPort.ToString(CultureInfo.InvariantCulture),
                s.RemoteAddress?.ToString() ?? "", s.RemoteAddress is null ? "" : s.RemotePort.ToString(CultureInfo.InvariantCulture),
                s.State, r.Owner?.Company ?? "", r.Owner?.Asn?.ToString(CultureInfo.InvariantCulture) ?? "",
                r.Owner?.AsName ?? "", r.Owner?.Country ?? "", r.MatchedRule?.Range ?? "",
            }.Select(Csv));
            sb.AppendLine();
        }
        File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        StatusText = $"{_monitor.History.Count} kayıt dışa aktarıldı: {dlg.FileName}";
    }

    private static string Csv(string v) =>
        v.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
