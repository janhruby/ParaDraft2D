using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ParaDraft.App.Controls;

/// <summary>
/// Attached behavior that flushes a <see cref="TextBox"/> binding and executes a command when Enter/Return is pressed.
/// </summary>
public sealed class TextBoxCommitBehavior : AvaloniaObject
{
    private TextBoxCommitBehavior()
    {
    }

    public static readonly AttachedProperty<ICommand?> EnterCommandProperty =
        AvaloniaProperty.RegisterAttached<TextBoxCommitBehavior, TextBox, ICommand?>("EnterCommand");

    public static readonly AttachedProperty<object?> EnterCommandParameterProperty =
        AvaloniaProperty.RegisterAttached<TextBoxCommitBehavior, TextBox, object?>("EnterCommandParameter");

    static TextBoxCommitBehavior()
    {
        EnterCommandProperty.Changed.AddClassHandler<TextBox>(OnEnterCommandChanged);
    }

    public static ICommand? GetEnterCommand(TextBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(EnterCommandProperty);
    }

    public static void SetEnterCommand(TextBox element, ICommand? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(EnterCommandProperty, value);
    }

    public static object? GetEnterCommandParameter(TextBox element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(EnterCommandParameterProperty);
    }

    public static void SetEnterCommandParameter(TextBox element, object? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(EnterCommandParameterProperty, value);
    }

    private static void OnEnterCommandChanged(TextBox textBox, AvaloniaPropertyChangedEventArgs e)
    {
        textBox.RemoveHandler(InputElement.KeyDownEvent, OnTextBoxKeyDown);
        if (e.NewValue is ICommand)
        {
            textBox.AddHandler(InputElement.KeyDownEvent, OnTextBoxKeyDown, RoutingStrategies.Tunnel);
        }
    }

    private static void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox textBox) return;
        if (e.Key is not (Key.Enter or Key.Return)) return;
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (textBox.AcceptsReturn || textBox.IsReadOnly) return;

        BindingOperations.GetBindingExpressionBase(textBox, TextBox.TextProperty)?.UpdateSource();
        if (DataValidationErrors.GetHasErrors(textBox))
        {
            e.Handled = true;
            return;
        }

        ICommand? command = GetEnterCommand(textBox);
        object? parameter = GetEnterCommandParameter(textBox);
        if (command is not null && command.CanExecute(parameter))
        {
            command.Execute(parameter);
            e.Handled = true;
        }
    }
}
