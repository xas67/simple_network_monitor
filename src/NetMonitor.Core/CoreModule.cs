using Microsoft.Extensions.DependencyInjection;
using NetMonitor.Core.Abstractions;
using NetMonitor.Core.Modules;
using NetMonitor.Core.Sections;
using NetMonitor.Core.Services;

namespace NetMonitor.Core;

/// <summary>Çekirdek modül: ayarlar, engelleme kuralları, firma renkleri ve bağlantı izleyicisi.</summary>
public sealed class CoreModule : INetMonitorModule
{
    public string Name => "Çekirdek";

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();

        services.AddDataSection<SettingsSection>();
        services.AddDataSection<BlockRulesSection>();
        services.AddDataSection<CompaniesSection>();

        services.AddSingleton<SettingsService>();
        services.AddSingleton<CompanySettingsService>();
        services.AddSingleton<BlockListService>();
        services.AddSingleton<ConnectionMonitor>();
    }
}

public static class DataSectionRegistration
{
    /// <summary>Bir veri bölümünü hem kendi türüyle hem de IDataSection olarak kaydeder.</summary>
    public static IServiceCollection AddDataSection<TSection>(this IServiceCollection services)
        where TSection : class, IDataSection
    {
        services.AddSingleton<TSection>();
        services.AddSingleton<IDataSection>(sp => sp.GetRequiredService<TSection>());
        return services;
    }
}
