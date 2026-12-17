using Avalonia.Controls;
using ParaDraft.App.ViewModels;

namespace ParaDraft.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Viewport.CursorWorldMoved += world =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.UpdateCursor(world);
            }
        };
    }
}
