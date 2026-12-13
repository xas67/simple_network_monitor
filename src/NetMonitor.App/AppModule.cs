using Microsoft.Extensions.DependencyInjection;
using NetMonitor.App.ViewModels;
using NetMonitor.Core.Modules;

namespace NetMonitor.App;

/// <summary>Arayüz modülü: pencere ve sekmelerin görünüm modelleri.</summary>
public sealed class AppModule : INetMonitorModule
{
    public string Name => "Arayüz";

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<ConnectionsViewModel>();
        services.AddSingleton<BlockRulesViewModel>();
        services.AddSingleton<CompaniesViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
    }
}
