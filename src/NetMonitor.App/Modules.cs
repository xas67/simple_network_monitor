using NetMonitor.Core;
using NetMonitor.Core.Modules;
using NetMonitor.IpInfo;
using NetMonitor.Platform.Windows;
using NetMonitor.Storage;

namespace NetMonitor.App;

/// <summary>
/// Uygulamayı oluşturan modüllerin listesi. Yeni bir özellik eklemek veya çıkarmak için
/// buraya modül eklemek/çıkarmak yeterlidir.
/// </summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<INetMonitorModule> Create() =>
    [
        new StorageModule(),
        new CoreModule(),
        new IpInfoModule(),
        new WindowsPlatformModule(),
        new AppModule(),
    ];
}
