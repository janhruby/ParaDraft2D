using Avalonia;
using Avalonia.Controls;

namespace ParaDraft.App.Controls;

/// <summary>
/// Custom CAD toolbar button that automatically renders the vector <see cref="CadIcon"/>,
/// label layout, rich tooltip, and active-tool highlight state for a <see cref="ToolKey"/>.
/// </summary>
public sealed class CadToolButton : Button
{
    public static readonly StyledProperty<string?> ToolKeyProperty =
        AvaloniaProperty.Register<CadToolButton, string?>(nameof(ToolKey));

    public static readonly StyledProperty<string?> ActiveToolIdProperty =
        AvaloniaProperty.Register<CadToolButton, string?>(nameof(ActiveToolId));

    public static readonly StyledProperty<bool> IsHighlightedProperty =
        AvaloniaProperty.Register<CadToolButton, bool>(nameof(IsHighlighted));

    public static readonly StyledProperty<CadToolDisplayMode> DisplayModeProperty =
        AvaloniaProperty.Register<CadToolButton, CadToolDisplayMode>(nameof(DisplayMode), CadToolDisplayMode.Ribbon);

    protected override Type StyleKeyOverride => typeof(Button);

    public CadToolButton()
    {
        Classes.Add("cad-tool");
    }

    public string? ToolKey { get => GetValue(ToolKeyProperty); set => SetValue(ToolKeyProperty, value); }
    public string? ActiveToolId { get => GetValue(ActiveToolIdProperty); set => SetValue(ActiveToolIdProperty, value); }
    public bool IsHighlighted { get => GetValue(IsHighlightedProperty); set => SetValue(IsHighlightedProperty, value); }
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

        if (change.Property == ToolKeyProperty ||
            change.Property == ActiveToolIdProperty ||
            change.Property == IsHighlightedProperty)
        {
            bool isActive = IsHighlighted ||
                            (!string.IsNullOrWhiteSpace(ToolKey) &&
                             string.Equals(ActiveToolId, ToolKey, StringComparison.OrdinalIgnoreCase));
            Classes.Set("active-tool", isActive);
        }
    }
}
