using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ParaDraft.App.Controls;

/// <summary>
/// Custom MenuItem control that dynamically renders a bindable RecentFiles list on submenu open.
/// </summary>
public sealed class RecentFilesMenuItem : MenuItem
{
    public static readonly StyledProperty<IEnumerable<string>?> RecentFilesProperty =
        AvaloniaProperty.Register<RecentFilesMenuItem, IEnumerable<string>?>(nameof(RecentFiles));

    public static readonly StyledProperty<ICommand?> OpenFileCommandProperty =
        AvaloniaProperty.Register<RecentFilesMenuItem, ICommand?>(nameof(OpenFileCommand));

    protected override Type StyleKeyOverride => typeof(MenuItem);

    public IEnumerable<string>? RecentFiles { get => GetValue(RecentFilesProperty); set => SetValue(RecentFilesProperty, value); }
    public ICommand? OpenFileCommand { get => GetValue(OpenFileCommandProperty); set => SetValue(OpenFileCommandProperty, value); }

    protected override void OnSubmenuOpened(RoutedEventArgs e)
    {
        base.OnSubmenuOpened(e);
        var items = new List<MenuItem>();
        if (RecentFiles is not null)
        {
            foreach (string path in RecentFiles)
            {
                items.Add(new MenuItem
                {
                    Header = path,
                    Command = OpenFileCommand,
                    CommandParameter = path
                });
            }
        }

        if (items.Count == 0)
        {
            items.Add(new MenuItem { Header = "(No recent files)", IsEnabled = false });
        }

        ItemsSource = items;
    }
}
