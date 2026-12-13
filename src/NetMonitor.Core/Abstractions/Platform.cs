using NetMonitor.Core.Models;

namespace NetMonitor.Core.Abstractions;

/// <summary>İşletim sisteminden anlık bağlantı listesini okur.</summary>
public interface IConnectionProvider
{
    bool IsSupported { get; }
    IReadOnlyList<ConnectionSnapshot> GetConnections();
}

/// <summary>PID'den program adı/yolu çözer.</summary>
public interface IProcessInfoProvider
{
    (string Name, string? Path) GetProcessInfo(int processId);
}

/// <summary>Engelleme kurallarını işletim sistemine uygular (Windows'ta Güvenlik Duvarı).</summary>
public interface IFirewallService
{
    bool IsSupported { get; }

    /// <summary>Kural eklemek için yönetici yetkisi var mı?</summary>
    bool HasRequiredPrivileges { get; }

    void Apply(BlockRule rule);
    void Remove(Guid ruleId);

    /// <summary>Bu programın daha önce eklediği kuralların kimlikleri.</summary>
    IReadOnlyCollection<Guid> GetAppliedRuleIds();
}

/// <summary>IP adresinin sahibini bulur.</summary>
public interface IIpOwnerLookup
{
    IpOwner Lookup(System.Net.IPAddress address);
}

public interface IClock
{
    DateTimeOffset Now { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.Now;
}
