using Microsoft.Extensions.DependencyInjection;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Modules;

namespace NetMonitor.IpInfo;

/// <summary>IP → firma/ASN çözümleme ve renklendirme modülü.</summary>
public sealed class IpInfoModule : INetMonitorModule
{
    public string Name => "IP Sahipliği";

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<AsnDatabaseManager>();
        services.AddSingleton<IpOwnerLookup>();
        services.AddSingleton<IIpOwnerLookup>(sp => sp.GetRequiredService<IpOwnerLookup>());
    }
}
