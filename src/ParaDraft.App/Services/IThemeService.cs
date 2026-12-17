using Avalonia;
using Avalonia.Styling;

namespace ParaDraft.App.Services;

public interface IThemeService
{
    void ApplyTheme(bool isDark);
}

public sealed class AvaloniaThemeService : IThemeService
{
    public static AvaloniaThemeService Instance { get; } = new();

    public void ApplyTheme(bool isDark)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }
}
