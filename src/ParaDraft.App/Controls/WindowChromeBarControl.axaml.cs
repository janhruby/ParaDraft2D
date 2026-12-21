using Avalonia;
using Avalonia.Controls;

namespace ParaDraft.App.Controls;

public partial class WindowChromeBarControl : UserControl
{
    public WindowChromeBarControl()
    {
        InitializeComponent();
        ChromeBorder.Padding = OperatingSystem.IsMacOS()
            ? new Thickness(76, 0, 8, 0)
            : new Thickness(8, 0, 144, 0);
    }
}
