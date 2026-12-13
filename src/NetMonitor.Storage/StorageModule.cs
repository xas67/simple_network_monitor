using Microsoft.Extensions.DependencyInjection;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Modules;

namespace NetMonitor.Storage;

/// <summary>JSON dosya deposu ve yedekleme (içe/dışa aktarma) modülü.</summary>
public sealed class StorageModule(IDataLocation? location = null) : INetMonitorModule
{
    public string Name => "Depolama";

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(location ?? new FileDataLocation());
        services.AddSingleton<JsonDataStore>();
        services.AddSingleton<IDataStore>(sp => sp.GetRequiredService<JsonDataStore>());
        services.AddSingleton<IBackupService, BackupService>();
    }
}
