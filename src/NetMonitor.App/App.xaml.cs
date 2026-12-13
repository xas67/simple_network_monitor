using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using NetMonitor.Core.Services;
using NetMonitor.IpInfo;
using NetMonitor.Storage;

namespace NetMonitor.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    public static IServiceProvider Services => ((App)Current)._services!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        var services = new ServiceCollection();
        foreach (var module in ModuleCatalog.Create())
            module.ConfigureServices(services);
        _services = services.BuildServiceProvider();

        var store = _services.GetRequiredService<JsonDataStore>();
        var blocks = _services.GetRequiredService<BlockListService>();
        var asn = _services.GetRequiredService<AsnDatabaseManager>();
        var monitor = _services.GetRequiredService<ConnectionMonitor>();

        _ = asn.LoadAsync().ContinueWith(_ => monitor.RefreshOwners(), TaskScheduler.Default);
        Task.Run(blocks.Sync); // güvenlik duvarını kayıtlı kurallarla eşitle

        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();

        if (store.Warnings.Count > 0)
            MessageBox.Show(window, string.Join(Environment.NewLine + Environment.NewLine, store.Warnings),
                "Veri yükleme uyarısı", MessageBoxButton.OK, MessageBoxImage.Warning);

        monitor.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Beklenmeyen hata", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
