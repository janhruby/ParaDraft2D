using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ParaDraft.App.ViewModels;

namespace ParaDraft.App.Controls;

/// <summary>
/// Custom TextBox control for Fusion-style inline numeric HUD pills, handling Enter/Tab/LostFocus
/// via MVVM commands without requiring code-behind in views.
/// </summary>
public sealed class HudFieldControl : TextBox
{
    public static readonly StyledProperty<int> FieldIndexProperty =
        AvaloniaProperty.Register<HudFieldControl, int>(nameof(FieldIndex));

    public static readonly StyledProperty<ICommand?> CommitFieldCommandProperty =
        AvaloniaProperty.Register<HudFieldControl, ICommand?>(nameof(CommitFieldCommand));

    public static readonly StyledProperty<ICommand?> CommitEnterCommandProperty =
        AvaloniaProperty.Register<HudFieldControl, ICommand?>(nameof(CommitEnterCommand));

    public static readonly StyledProperty<ICommand?> CycleFieldCommandProperty =
        AvaloniaProperty.Register<HudFieldControl, ICommand?>(nameof(CycleFieldCommand));

    protected override Type StyleKeyOverride => typeof(TextBox);

    public int FieldIndex { get => GetValue(FieldIndexProperty); set => SetValue(FieldIndexProperty, value); }
    public ICommand? CommitFieldCommand { get => GetValue(CommitFieldCommandProperty); set => SetValue(CommitFieldCommandProperty, value); }
    public ICommand? CommitEnterCommand { get => GetValue(CommitEnterCommandProperty); set => SetValue(CommitEnterCommandProperty, value); }
    public ICommand? CycleFieldCommand { get => GetValue(CycleFieldCommandProperty); set => SetValue(CycleFieldCommandProperty, value); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            CommitFieldCommand?.Execute(new HudFieldCommit(FieldIndex, Text ?? string.Empty));
            CommitEnterCommand?.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab)
        {
            CommitFieldCommand?.Execute(new HudFieldCommit(FieldIndex, Text ?? string.Empty));
            CycleFieldCommand?.Execute(FieldIndex);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        CommitFieldCommand?.Execute(new HudFieldCommit(FieldIndex, Text ?? string.Empty));
    }
}
