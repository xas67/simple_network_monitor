using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;

namespace NetMonitor.Core.Services;

public sealed class ConnectionsUpdatedEventArgs(
    IReadOnlyList<ConnectionRecord> all,
    IReadOnlyList<ConnectionRecord> added,
    IReadOnlyList<ConnectionRecord> closed) : EventArgs
{
    public IReadOnlyList<ConnectionRecord> All { get; } = all;
    public IReadOnlyList<ConnectionRecord> Added { get; } = added;
    public IReadOnlyList<ConnectionRecord> Closed { get; } = closed;
}

/// <summary>
/// Bağlantıları belirli aralıklarla okur, önceki anlık görüntüyle karşılaştırır,
/// yeni/kapanan bağlantıları bulur ve her kaydı firma ve engelleme bilgisiyle zenginleştirir.
/// </summary>
public sealed class ConnectionMonitor : IDisposable
{
    private readonly IConnectionProvider _provider;
    private readonly IProcessInfoProvider _processes;
    private readonly IIpOwnerLookup _owners;
    private readonly BlockListService _blocks;
    private readonly SettingsService _settings;
    private readonly IClock _clock;
    private readonly Dictionary<string, ConnectionRecord> _records = new();
    private readonly List<ConnectionRecord> _history = new();
    private readonly object _gate = new();
    private Timer? _timer;
    private int _polling;

    public ConnectionMonitor(IConnectionProvider provider, IProcessInfoProvider processes, IIpOwnerLookup owners,
        BlockListService blocks, SettingsService settings, IClock clock)
    {
        _provider = provider;
        _processes = processes;
        _owners = owners;
        _blocks = blocks;
        _settings = settings;
        _clock = clock;
        _settings.Changed += (_, _) => { if (IsRunning) Start(); };
        _blocks.RulesChanged += (_, _) => RefreshRuleMatches();
    }

    public event EventHandler<ConnectionsUpdatedEventArgs>? Updated;
    public event EventHandler<Exception>? Error;

    public bool IsRunning => _timer is not null;

    /// <summary>Program açıkken görülen tüm bağlantılar (CSV dışa aktarma için).</summary>
    public IReadOnlyList<ConnectionRecord> History
    {
        get { lock (_gate) return _history.ToList(); }
    }

    public void Start()
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(_settings.Current.RefreshIntervalSeconds, 0.5, 60));
        _timer?.Dispose();
        _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return; // önceki tur bitmeden yenisini başlatma
        try
        {
            var snapshot = _provider.GetConnections();
            Process(snapshot);
            _blocks.CheckExpirations();
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    /// <summary>Bir anlık görüntüyü işler. Testlerden doğrudan çağrılabilir.</summary>
    public void Process(IReadOnlyList<ConnectionSnapshot> snapshot)
    {
        var settings = _settings.Current;
        var now = _clock.Now;
        var added = new List<ConnectionRecord>();
        var closed = new List<ConnectionRecord>();
        List<ConnectionRecord> all;

        lock (_gate)
        {
            var seen = new HashSet<string>();
            foreach (var s in snapshot)
            {
                if (!ShouldInclude(s, settings)) continue;
                var key = s.Key;
                seen.Add(key);
                if (_records.TryGetValue(key, out var existing))
                {
                    existing.Snapshot = s;
                    existing.LastSeen = now;
                    if (!existing.IsActive) { existing.IsActive = true; added.Add(existing); }
                    continue;
                }

                var (name, path) = _processes.GetProcessInfo(s.ProcessId);
                var record = new ConnectionRecord
                {
                    Key = key,
                    Snapshot = s,
                    ProcessName = name,
                    ProcessPath = path,
                    FirstSeen = now,
                    LastSeen = now,
                    Owner = s.RemoteAddress is { } ra && !IpClassifier.IsUnspecified(ra) ? _owners.Lookup(ra) : null,
                    MatchedRule = s.RemoteAddress is { } rb ? _blocks.FindMatch(rb) : null,
                };
                _records[key] = record;
                _history.Add(record);
                added.Add(record);
            }

            foreach (var rec in _records.Values.ToList())
            {
                if (seen.Contains(rec.Key)) continue;
                if (rec.IsActive) { rec.IsActive = false; closed.Add(rec); }
                if ((now - rec.LastSeen).TotalSeconds > settings.KeepClosedSeconds)
                    _records.Remove(rec.Key);
            }

            int overflow = _history.Count - Math.Max(100, settings.MaxHistory);
            if (overflow > 0) _history.RemoveRange(0, overflow);

            all = _records.Values.ToList();
        }

        Updated?.Invoke(this, new ConnectionsUpdatedEventArgs(all, added, closed));
    }

    /// <summary>Firma bilgisini yeniden hesaplar (örn. ASN veritabanı güncellendiğinde).</summary>
    public void RefreshOwners()
    {
        lock (_gate)
        {
            foreach (var rec in _records.Values)
                if (rec.Snapshot.RemoteAddress is { } ra && !IpClassifier.IsUnspecified(ra))
                    rec.Owner = _owners.Lookup(ra);
        }
    }

    private void RefreshRuleMatches()
    {
        lock (_gate)
        {
            foreach (var rec in _records.Values)
                rec.MatchedRule = rec.Snapshot.RemoteAddress is { } ra ? _blocks.FindMatch(ra) : null;
        }
    }

    private static bool ShouldInclude(ConnectionSnapshot s, AppSettings settings)
    {
        if (s.Direction == ConnectionDirection.Listening && !settings.ShowListening) return false;
        if (!settings.ShowLoopback && s.RemoteAddress is { } ra && IpClassifier.IsLoopback(ra)) return false;
        return true;
    }

    public void Dispose() => Stop();
}
