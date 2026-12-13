using System.Windows;
using NetMonitor.App.ViewModels;

namespace NetMonitor.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
