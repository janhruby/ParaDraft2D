using CommunityToolkit.Mvvm.ComponentModel;

namespace ParaDraft.App.ViewModels;

public sealed record CommandPaletteEntry(string Title, string Category, string Shortcut, Action Execute);

public sealed record HudFieldCommit(int Index, string Text);

public sealed partial class ParameterItemViewModel : ObservableObject
{
    public Guid Id { get; init; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _expression = string.Empty;

    [ObservableProperty]
    private double _evaluatedMm;

    [ObservableProperty]
    private string _evaluatedDisplay = string.Empty;

    [ObservableProperty]
    private string _comment = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
}

public sealed partial class LayerItemViewModel : ObservableObject
{
    internal Action<LayerItemViewModel>? CommitCallback { get; set; }
    internal bool SuppressCallbacks { get; set; }

    public Guid Id { get; init; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private bool _isVisible = true;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _isPrintable = true;

    [ObservableProperty]
    private bool _isCamExportable = true;

    [ObservableProperty]
    private string _colorHex = "#E5E7EB";

    [ObservableProperty]
    private double _lineWidthMm = 0.25;

    [ObservableProperty]
    private bool _isActive;

    partial void OnIsVisibleChanged(bool value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
    partial void OnIsLockedChanged(bool value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
    partial void OnIsPrintableChanged(bool value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
    partial void OnIsCamExportableChanged(bool value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
}

public sealed partial class ConstraintItemViewModel : ObservableObject
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string? Expression { get; init; }
    public string MeasuredDisplay { get; init; } = string.Empty;
    public bool IsDimensional { get; init; }
    public bool IsDriving { get; init; }
    public bool IsConflicting { get; init; }
    public bool IsRedundant { get; init; }
    public string StatusColor => IsConflicting ? "#EF4444" : (IsRedundant ? "#F59E0B" : "#CBD5E1");
}

public sealed partial class AnnotationItemViewModel : ObservableObject
{
    public Guid Id { get; init; }
    public string KindLabel { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
}

public sealed partial class SheetItemViewModel : ObservableObject
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
}

public sealed partial class ReferenceImageItemViewModel : ObservableObject
{
    internal Action<ReferenceImageItemViewModel>? CommitCallback { get; set; }
    internal bool SuppressCallbacks { get; set; }

    public Guid Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public double WidthMm { get; init; }
    public double HeightMm { get; init; }
    public string SizeSummary => $"{WidthMm:F1} x {HeightMm:F1} mm";

    [ObservableProperty]
    private double _opacity = 0.5;

    [ObservableProperty]
    private bool _isLocked;

    partial void OnOpacityChanged(double value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
    partial void OnIsLockedChanged(bool value) { if (!SuppressCallbacks) CommitCallback?.Invoke(this); }
}

public sealed partial class HudFieldItemViewModel : ObservableObject
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;

    [ObservableProperty]
    private string _rawText = string.Empty;

    [ObservableProperty]
    private string _displayText = string.Empty;

    [ObservableProperty]
    private bool _isFocused;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _hasError;
}
