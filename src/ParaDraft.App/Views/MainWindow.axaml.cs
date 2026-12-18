using Avalonia.Controls;
using ParaDraft.App.Services;
using ParaDraft.App.ViewModels;

namespace ParaDraft.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.AttachServices(
                    new AvaloniaFileDialogService(this),
                    Viewport,
                    new VelopackUpdateService());
            }
        };

        Opened += (_, _) =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                _ = vm.Updates.CheckForUpdatesInBackgroundAsync();
            }
        };
    }
}
