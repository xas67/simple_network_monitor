using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;
using NetMonitor.Core.Services;

namespace NetMonitor.App.ViewModels;

public sealed record Option<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public sealed partial class BlockRuleRowViewModel : ObservableObject
{
    private readonly BlockListService _service;

    public BlockRuleRowViewModel(BlockRule rule, BlockListService service)
    {
        Rule = rule;
        _service = service;
        _enabled = rule.Enabled;
    }

    public BlockRule Rule { get; }
    public string Range => Rule.Range;
    public string Note => Rule.Note ?? "";
    public string Direction => Rule.Direction switch
    {
        BlockDirection.Inbound => "Gelen",
        BlockDirection.Outbound => "Giden",
        _ => "Gelen + Giden",
    };
    public string Created => Rule.CreatedAt.LocalDateTime.ToString("g");
    public string Expires => Rule.ExpiresAt is { } e
        ? (Rule.IsExpired(DateTimeOffset.Now) ? $"Süresi doldu ({e.LocalDateTime:g})" : e.LocalDateTime.ToString("g"))
        : "Süresiz";

    [ObservableProperty] private bool _enabled;

    partial void OnEnabledChanged(bool value)
    {
        if (Rule.Enabled != value) Task.Run(() => _service.SetEnabled(Rule.Id, value));
    }
}

public sealed partial class BlockRulesViewModel : ObservableObject
{
    private readonly BlockListService _service;
    private readonly IFirewallService _firewall;

    public BlockRulesViewModel(BlockListService service, IFirewallService firewall)
    {
        _service = service;
        _firewall = firewall;
        _newDirection = Directions[0];
        _newDuration = Durations[0];
        _service.RulesChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(Reload);
        Reload();
    }

    public ObservableCollection<BlockRuleRowViewModel> Rules { get; } = new();

    public IReadOnlyList<Option<BlockDirection>> Directions { get; } =
    [
        new("Gelen + Giden", BlockDirection.Both),
        new("Yalnızca giden", BlockDirection.Outbound),
        new("Yalnızca gelen", BlockDirection.Inbound),
    ];

    public IReadOnlyList<Option<TimeSpan?>> Durations { get; } =
    [
        new("Süresiz", null),
        new("15 dakika", TimeSpan.FromMinutes(15)),
        new("1 saat", TimeSpan.FromHours(1)),
        new("1 gün", TimeSpan.FromDays(1)),
        new("1 hafta", TimeSpan.FromDays(7)),
    ];

    [ObservableProperty] private string _newRange = "";
    [ObservableProperty] private string _newNote = "";
    [ObservableProperty] private Option<BlockDirection> _newDirection;
    [ObservableProperty] private Option<TimeSpan?> _newDuration;
    [ObservableProperty] private BlockRuleRowViewModel? _selected;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _hasErrors;

    public string RangeHint => IpRange.TryParse(NewRange, out var r)
        ? $"Engellenecek: {r} ({(r.IsSingleAddress ? "tek adres" : "aralık")})"
        : NewRange.Length == 0 ? "Örnek: 203.0.113.7 · 203.0.113.0/24 · 203.0.113.10-203.0.113.50" : "Geçersiz adres veya aralık";

    partial void OnNewRangeChanged(string value) => OnPropertyChanged(nameof(RangeHint));

    private void Reload()
    {
        Rules.Clear();
        foreach (var r in _service.Rules.OrderByDescending(r => r.CreatedAt))
            Rules.Add(new BlockRuleRowViewModel(r, _service));

        HasErrors = _service.LastErrors.Count > 0;
        StatusText = HasErrors
            ? string.Join(" ", _service.LastErrors)
            : _firewall.IsSupported ? $"{Rules.Count(r => r.Enabled)} etkin kural Windows Güvenlik Duvarı'na uygulandı." : "";
    }

    [RelayCommand]
    private async Task Add()
    {
        if (!IpRange.TryParse(NewRange, out _))
        {
            MessageBox.Show("Geçerli bir IP adresi veya aralığı girin.", "Kural eklenemedi", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            string range = NewRange, note = NewNote;
            var dir = NewDirection.Value;
            var duration = NewDuration.Value;
            NewRange = "";
            NewNote = "";
            await Task.Run(() => _service.Add(range, dir, note, duration));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Kural eklenemedi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    [RelayCommand]
    private void Remove(BlockRuleRowViewModel? row)
    {
        row ??= Selected;
        if (row is null) return;
        if (MessageBox.Show($"{row.Range} için engelleme kaldırılsın mı?", "Kuralı sil",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Task.Run(() => _service.Remove(row.Rule.Id));
    }

    [RelayCommand]
    private void Resync() => Task.Run(_service.Sync);
}
