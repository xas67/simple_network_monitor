using Microsoft.Extensions.DependencyInjection;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Modules;

namespace NetMonitor.Platform.Windows;

/// <summary>
/// Windows'a özgü parçalar: bağlantı listesi (IP Helper), işlem bilgisi ve güvenlik duvarı.
/// İleride ETW/Npcap tabanlı bir sağlayıcı eklemek için bu modüldeki kaydı değiştirmek yeterlidir.
/// </summary>
public sealed class WindowsPlatformModule : INetMonitorModule
{
    public string Name => "Windows Platformu";

    public void ConfigureServices(IServiceCollection services)
    {
        if (!OperatingSystem.IsWindows()) return;
        services.AddSingleton<IConnectionProvider, IpHelperConnectionProvider>();
        services.AddSingleton<IProcessInfoProvider, WindowsProcessInfoProvider>();
        services.AddSingleton<IFirewallService, NetshFirewallService>();
    }
}
