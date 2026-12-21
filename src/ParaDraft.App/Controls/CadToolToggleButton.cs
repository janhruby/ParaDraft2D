using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace ParaDraft.App.Controls;

/// <summary>
/// Custom CAD toggle button that automatically renders a vector <see cref="CadIcon"/>,
/// label layout, and rich descriptive tooltip for a <see cref="ToolKey"/>.
/// </summary>
public sealed class CadToolToggleButton : ToggleButton
{
    public static readonly StyledProperty<string?> ToolKeyProperty =
        AvaloniaProperty.Register<CadToolToggleButton, string?>(nameof(ToolKey));

    public static readonly StyledProperty<CadToolDisplayMode> DisplayModeProperty =
        AvaloniaProperty.Register<CadToolToggleButton, CadToolDisplayMode>(nameof(DisplayMode), CadToolDisplayMode.Ribbon);

    protected override Type StyleKeyOverride => typeof(ToggleButton);

    public CadToolToggleButton()
    {
        Classes.Add("cad-tool");
    }

    public string? ToolKey { get => GetValue(ToolKeyProperty); set => SetValue(ToolKeyProperty, value); }
    public CadToolDisplayMode DisplayMode { get => GetValue(DisplayModeProperty); set => SetValue(DisplayModeProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ToolKeyProperty || change.Property == DisplayModeProperty)
        {
            Classes.Set("compact", DisplayMode == CadToolDisplayMode.Compact);
            Classes.Set("menu-item", DisplayMode == CadToolDisplayMode.MenuItem);
            Content = CadToolVisualHelper.BuildContent(ToolKey, DisplayMode);
            ToolTip.SetTip(this, CadToolVisualHelper.BuildTooltip(ToolKey));
            ToolTip.SetShowDelay(this, 300);
        }
    }
}
