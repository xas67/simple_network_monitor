using System.Net;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Models;
using NetMonitor.Core.Net;
using NetMonitor.Core.Sections;

namespace NetMonitor.Core.Services;

/// <summary>
/// Engelleme kurallarını yönetir: kalıcı olarak saklar ve güvenlik duvarıyla eşitler.
/// Saklanan kurallar "doğru kaynaktır"; güvenlik duvarı her zaman bunlara göre düzeltilir.
/// </summary>
public sealed class BlockListService
{
    private readonly IDataStore _store;
    private readonly BlockRulesSection _section;
    private readonly IFirewallService _firewall;
    private readonly IClock _clock;
    private readonly object _gate = new();
    private BlockRuleSet _data;
    private bool _saving;

    public BlockListService(IDataStore store, BlockRulesSection section, IFirewallService firewall, IClock clock)
    {
        _store = store;
        _section = section;
        _firewall = firewall;
        _clock = clock;
        _data = store.Load(section);
        _store.Changed += (_, key) =>
        {
            if (_saving) return;
            if (key is null || key == _section.Key) Reload();
        };
    }

    public event EventHandler? RulesChanged;

    /// <summary>Son eşitlemede oluşan hatalar (örn. yönetici yetkisi yok).</summary>
    public IReadOnlyList<string> LastErrors { get; private set; } = Array.Empty<string>();

    public IReadOnlyList<BlockRule> Rules
    {
        get { lock (_gate) return _data.Rules.Select(r => r.Clone()).ToList(); }
    }

    public BlockRule Add(string range, BlockDirection direction = BlockDirection.Both, string? note = null, TimeSpan? duration = null)
    {
        if (!IpRange.TryParse(range, out var parsed))
            throw new FormatException($"Geçersiz IP adresi veya aralığı: '{range}'");

        var rule = new BlockRule
        {
            Range = parsed.ToString(),
            Direction = direction,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = _clock.Now,
            ExpiresAt = duration is { } d ? _clock.Now + d : null,
        };
        lock (_gate) _data.Rules.Add(rule);
        Persist();
        Sync();
        return rule.Clone();
    }

    public void Update(BlockRule rule)
    {
        if (!IpRange.TryParse(rule.Range, out var parsed))
            throw new FormatException($"Geçersiz IP adresi veya aralığı: '{rule.Range}'");
        lock (_gate)
        {
            int idx = _data.Rules.FindIndex(r => r.Id == rule.Id);
            if (idx < 0) return;
            var copy = rule.Clone();
            copy.Range = parsed.ToString();
            _data.Rules[idx] = copy;
        }
        Persist();
        // Aralık/yön değişmiş olabilir: güvenlik duvarındaki kuralı yeniden oluştur.
        TryFirewall(() => _firewall.Remove(rule.Id));
        Sync();
    }

    public void SetEnabled(Guid id, bool enabled)
    {
        lock (_gate)
        {
            var r = _data.Rules.FirstOrDefault(x => x.Id == id);
            if (r is null) return;
            r.Enabled = enabled;
        }
        Persist();
        Sync();
    }

    public void Remove(Guid id)
    {
        lock (_gate) _data.Rules.RemoveAll(r => r.Id == id);
        Persist();
        Sync();
    }

    /// <summary>Adres etkin bir kurala takılıyorsa o kuralı döndürür.</summary>
    public BlockRule? FindMatch(IPAddress address)
    {
        var now = _clock.Now;
        lock (_gate)
            return _data.Rules.FirstOrDefault(r => r.IsEffective(now) && r.Matches(address));
    }

    /// <summary>
    /// Güvenlik duvarını kayıtlı kurallarla eşitler: etkin kurallar eklenir,
    /// devre dışı/süresi dolmuş/silinmiş kurallar kaldırılır.
    /// </summary>
    public void Sync()
    {
        var errors = new List<string>();
        if (!_firewall.IsSupported)
        {
            LastErrors = ["Güvenlik duvarı bu sistemde desteklenmiyor."];
            RulesChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (!_firewall.HasRequiredPrivileges)
        {
            LastErrors = ["Engelleme için programı yönetici olarak çalıştırın."];
            RulesChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        var now = _clock.Now;
        List<BlockRule> rules;
        lock (_gate) rules = _data.Rules.Select(r => r.Clone()).ToList();

        var wanted = rules.Where(r => r.IsEffective(now)).ToDictionary(r => r.Id);
        IReadOnlyCollection<Guid> applied;
        try { applied = _firewall.GetAppliedRuleIds(); }
        catch (Exception ex) { applied = Array.Empty<Guid>(); errors.Add(ex.Message); }

        foreach (var id in applied.Where(id => !wanted.ContainsKey(id)))
            TryFirewall(() => _firewall.Remove(id), errors);
        foreach (var rule in wanted.Values.Where(r => !applied.Contains(r.Id)))
            TryFirewall(() => _firewall.Apply(rule), errors);

        LastErrors = errors;
        RulesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Süresi dolmuş kural varsa eşitleme yapar. Zamanlayıcıdan çağrılır.</summary>
    public void CheckExpirations()
    {
        var now = _clock.Now;
        bool any;
        lock (_gate) any = _data.Rules.Any(r => r.Enabled && r.IsExpired(now));
        if (any) Sync();
    }

    private void Reload()
    {
        var fresh = _store.Load(_section);
        lock (_gate) _data = fresh;
        Sync();
    }

    private void Persist()
    {
        BlockRuleSet copy;
        lock (_gate) copy = new BlockRuleSet { Rules = _data.Rules.Select(r => r.Clone()).ToList() };
        _saving = true;
        try { _store.Save(_section, copy); }
        finally { _saving = false; }
    }

    private static void TryFirewall(Action action, List<string>? errors = null)
    {
        try { action(); }
        catch (Exception ex) { errors?.Add(ex.Message); }
    }
}
