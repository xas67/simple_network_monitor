using Microsoft.Extensions.DependencyInjection;

namespace NetMonitor.Core.Modules;

/// <summary>
/// Uygulamanın her parçası bir modüldür. Bir modül kendi servislerini ve veri bölümlerini kaydeder.
/// Özellik eklemek/çıkarmak için ana uygulamadaki modül listesine modül eklemek veya çıkarmak yeterlidir.
/// </summary>
public interface INetMonitorModule
{
    string Name { get; }
    void ConfigureServices(IServiceCollection services);
}

public static class ModuleExtensions
{
    public static IServiceCollection AddModules(this IServiceCollection services, IEnumerable<INetMonitorModule> modules)
    {
        foreach (var m in modules) m.ConfigureServices(services);
        return services;
    }
}
