using CommunityToolkit.Mvvm.ComponentModel;
using NetMonitor.Core.Abstractions;

namespace NetMonitor.App.ViewModels;

public sealed partial class MainViewModel(
    ConnectionsViewModel connections,
    BlockRulesViewModel blockRules,
    CompaniesViewModel companies,
    SettingsViewModel settings,
    IFirewallService firewall) : ObservableObject
{
    public ConnectionsViewModel Connections { get; } = connections;
    public BlockRulesViewModel BlockRules { get; } = blockRules;
    public CompaniesViewModel Companies { get; } = companies;
    public SettingsViewModel Settings { get; } = settings;

    public string Title => firewall.HasRequiredPrivileges
        ? "Ağ İzleyicisi (Yönetici)"
        : "Ağ İzleyicisi (engelleme için yönetici olarak çalıştırın)";
}
