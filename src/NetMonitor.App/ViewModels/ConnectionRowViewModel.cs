using CommunityToolkit.Mvvm.ComponentModel;
using NetMonitor.Core.Models;

namespace NetMonitor.App.ViewModels;

/// <summary>Bağlantılar tablosundaki tek satır.</summary>
public sealed partial class ConnectionRowViewModel : ObservableObject
{
    public ConnectionRowViewModel(ConnectionRecord record) => Record = record;

    public string Key => Record.Key;

    [ObservableProperty] private ConnectionRecord _record;
    [ObservableProperty] private string _companyColor = "#808080";
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _state = "";
    [ObservableProperty] private string _blockedBy = "";
    [ObservableProperty] private string _company = "";

    public string ProcessName => Record.ProcessName;
    public string? ProcessPath => Record.ProcessPath;
    public int ProcessId => Record.Snapshot.ProcessId;
    public string Protocol => Record.Snapshot.Protocol.ToString().ToUpperInvariant();

    public string Direction => Record.Snapshot.Direction switch
    {
        ConnectionDirection.Outgoing => "↑ Giden",
        ConnectionDirection.Incoming => "↓ Gelen",
        ConnectionDirection.Listening => "◎ Dinliyor",
        _ => "?",
    };

    public string LocalEndpoint => $"{Format(Record.Snapshot.LocalAddress)}:{Record.Snapshot.LocalPort}";
    public string RemoteAddress => Record.Snapshot.RemoteAddress is { } ip ? Format(ip) : "";
    public string RemotePort => Record.Snapshot.RemoteAddress is null ? "" : Record.Snapshot.RemotePort.ToString();
    public string Asn => Record.Owner?.Asn is { } a ? $"AS{a}" : "";
    public string AsName => Record.Owner?.AsName ?? "";
    public string Country => Record.Owner?.Country ?? "";
    public string OwnerRange => Record.Owner?.Range?.ToString() ?? "";
    public DateTimeOffset FirstSeen => Record.FirstSeen;
    public DateTimeOffset LastSeen => Record.LastSeen;

    public void Refresh(Func<string, string> colorFor)
    {
        IsActive = Record.IsActive;
        State = Record.IsActive ? Record.Snapshot.State : "KAPANDI";
        Company = Record.Owner?.Company ?? "";
        CompanyColor = Company.Length > 0 ? colorFor(Company) : "#FFFFFF";
        BlockedBy = Record.MatchedRule is { } r ? $"Engelli ({r.Range})" : "";
        OnPropertyChanged(nameof(Asn));
        OnPropertyChanged(nameof(AsName));
        OnPropertyChanged(nameof(Country));
        OnPropertyChanged(nameof(OwnerRange));
        OnPropertyChanged(nameof(LastSeen));
    }

    private static string Format(System.Net.IPAddress ip) =>
        ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{ip}]" : ip.ToString();

    /// <summary>Filtre kutusunda aranan metinle eşleşiyor mu?</summary>
    public bool Matches(string filter) =>
        ProcessName.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || RemoteAddress.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || LocalEndpoint.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Company.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || AsName.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Asn.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || RemotePort == filter
        || ProcessId.ToString() == filter;
}
