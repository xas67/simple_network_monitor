using NetMonitor.Core.Abstractions;

namespace NetMonitor.Core.Services;

/// <summary>
/// Bir veri bölümünün güncel halini bellekte tutan genel servis.
/// Dosya dışarıdan değişirse (içe aktarma, klasör değişimi) otomatik yeniden yükler.
/// </summary>
public class SectionService<T> where T : class, new()
{
    private readonly IDataStore _store;
    private readonly DataSection<T> _section;
    private bool _saving;

    public SectionService(IDataStore store, DataSection<T> section)
    {
        _store = store;
        _section = section;
        Current = store.Load(section);
        store.Changed += (_, key) =>
        {
            if (_saving || (key is not null && key != section.Key)) return;
            Current = store.Load(section);
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public T Current { get; private set; }

    public event EventHandler? Changed;

    public void Save(T data)
    {
        _saving = true;
        try { _store.Save(_section, data); }
        finally { _saving = false; }
        Current = data;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Mevcut veriyi değiştirip kaydeder.</summary>
    public void Update(Action<T> change)
    {
        change(Current);
        Save(Current);
    }
}

public sealed class SettingsService(IDataStore store, Sections.SettingsSection section)
    : SectionService<Models.AppSettings>(store, section);

public sealed class CompanySettingsService(IDataStore store, Sections.CompaniesSection section)
    : SectionService<Models.CompanySettings>(store, section);
