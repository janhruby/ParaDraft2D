using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Document;
using ParaDraft.Expressions;
using ParaDraft.Tools;
using ParaDraft.Tools.Modify;
using ParaDraft.Tools.SketchTools;

namespace ParaDraft.App.ViewModels;

public sealed partial class ToolHudViewModel : ObservableObject
{
    private readonly IWorkspaceHost _host;

    internal ToolHudViewModel(IWorkspaceHost host)
    {
        _host = host;
    }

    public ObservableCollection<HudFieldItemViewModel> HudFields { get; } = [];
    public IReadOnlyList<ChamferMode> AllChamferModes { get; } = Enum.GetValues<ChamferMode>();
    public IReadOnlyList<string> DimensionModeChoices { get; } =
        ["Auto", "Distance", "HorizontalDistance", "VerticalDistance", "Angle", "Radius", "Diameter"];

    [ObservableProperty] private bool _isHudVisible;
    [ObservableProperty] private bool _hasToolOptionsBar;
    [ObservableProperty] private string _activeToolHint = string.Empty;
    [ObservableProperty] private string _filletRadiusExpr = "5 mm";
    [ObservableProperty] private ChamferMode _chamferMode = ChamferMode.Equal;
    [ObservableProperty] private string _chamferDistance1Expr = "5 mm";
    [ObservableProperty] private string _chamferDistance2OrAngleExpr = "5 mm";
    [ObservableProperty] private string _offsetDistanceExpr = "5 mm";
    [ObservableProperty] private string _dimensionModeText = "Auto";
    [ObservableProperty] private bool _dimensionIsDriving = true;
    [ObservableProperty] private string _dimensionExpression = string.Empty;
    [ObservableProperty] private string _annotationText = "Note";
    [ObservableProperty] private double _annotationFontSizeMm = 3.5;
    [ObservableProperty] private bool _annotationHasBorder;
    [ObservableProperty] private bool _annotationUseDot;
    [ObservableProperty] private int _polygonSides = 6;
    [ObservableProperty] private string _calibrateDistanceExpr = "50 mm";

    [ObservableProperty] private bool _isLinearPatternOpen;
    [ObservableProperty] private double _patternDirX = 1.0;
    [ObservableProperty] private double _patternDirY;
    [ObservableProperty] private int _patternCount = 3;
    [ObservableProperty] private string _patternSpacingExpr = "20 mm";

    [ObservableProperty] private bool _isCircularPatternOpen;
    [ObservableProperty] private int _circularPatternCount = 6;
    [ObservableProperty] private string _circularPatternAngleExpr = "360 deg";
    [ObservableProperty] private bool _circularPatternEqualSpacing = true;

    public bool IsFilletToolActive => string.Equals(_host.ActiveToolId, "fillet", StringComparison.OrdinalIgnoreCase);
    public bool IsChamferToolActive => string.Equals(_host.ActiveToolId, "chamfer", StringComparison.OrdinalIgnoreCase);
    public bool IsOffsetToolActive => string.Equals(_host.ActiveToolId, "offset", StringComparison.OrdinalIgnoreCase);
    public bool IsDimensionToolActive => string.Equals(_host.ActiveToolId, "dimension", StringComparison.OrdinalIgnoreCase);
    public bool IsAnnotationToolActive => string.Equals(_host.ActiveToolId, "textnote", StringComparison.OrdinalIgnoreCase)
        || string.Equals(_host.ActiveToolId, "leader", StringComparison.OrdinalIgnoreCase);
    public bool IsPolygonToolActive => string.Equals(_host.ActiveToolId, "polygon", StringComparison.OrdinalIgnoreCase);
    public bool IsCalibrateToolActive => string.Equals(_host.ActiveToolId, "calibrate_image", StringComparison.OrdinalIgnoreCase);

    partial void OnFilletRadiusExprChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.FilletRadiusExpr = value; }
    partial void OnChamferModeChanged(ChamferMode value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.ChamferMode = value; }
    partial void OnChamferDistance1ExprChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.ChamferDistance1Expr = value; }
    partial void OnChamferDistance2OrAngleExprChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.ChamferDistance2OrAngleExpr = value; }
    partial void OnOffsetDistanceExprChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.OffsetDistanceExpr = value; }
    partial void OnDimensionModeTextChanged(string value) => SyncDimensionOptionsToContext();
    partial void OnDimensionIsDrivingChanged(bool value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.DimensionIsDriving = value; }
    partial void OnDimensionExpressionChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.DimensionExpression = value; }
    partial void OnAnnotationTextChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.AnnotationText = value; }
    partial void OnAnnotationFontSizeMmChanged(double value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.AnnotationFontSizeMm = value; }
    partial void OnAnnotationHasBorderChanged(bool value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.AnnotationHasBorder = value; }
    partial void OnAnnotationUseDotChanged(bool value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.AnnotationUseDot = value; }
    partial void OnCalibrateDistanceExprChanged(string value) { if (_host.ActiveTab is not null) _host.ActiveTab.ToolContext.Options.CalibrateDistanceExpr = value; }

    partial void OnPolygonSidesChanged(int value)
    {
        if (_host.ActiveTab is null) return;
        int clamped = Math.Clamp(value, 3, 64);
        _host.ActiveTab.ToolContext.Options.PolygonSides = clamped;
        if (_host.ActiveTab.Tools.Tools.TryGetValue("polygon", out ITool? tool) && tool is RegularPolygonTool poly)
        {
            poly.Sides = clamped;
        }
    }

    public void SyncToolOptionsToContext()
    {
        if (_host.ActiveTab is null) return;
        ToolOptions opts = _host.ActiveTab.ToolContext.Options;
        opts.FilletRadiusExpr = FilletRadiusExpr;
        opts.ChamferMode = ChamferMode;
        opts.ChamferDistance1Expr = ChamferDistance1Expr;
        opts.ChamferDistance2OrAngleExpr = ChamferDistance2OrAngleExpr;
        opts.OffsetDistanceExpr = OffsetDistanceExpr;
        SyncDimensionOptionsToContext();
        opts.DimensionIsDriving = DimensionIsDriving;
        opts.DimensionExpression = DimensionExpression;
        opts.AnnotationText = AnnotationText;
        opts.AnnotationFontSizeMm = AnnotationFontSizeMm;
        opts.AnnotationHasBorder = AnnotationHasBorder;
        opts.AnnotationUseDot = AnnotationUseDot;
        int clampedSides = Math.Clamp(PolygonSides, 3, 64);
        opts.PolygonSides = clampedSides;
        if (_host.ActiveTab.Tools.Tools.TryGetValue("polygon", out ITool? tool) && tool is RegularPolygonTool poly)
        {
            poly.Sides = clampedSides;
        }
        opts.CalibrateDistanceExpr = CalibrateDistanceExpr;
    }

    [RelayCommand]
    private void CommitToolOption()
    {
        SyncToolOptionsToContext();
        _host.InvalidateViewport();
        _host.FocusViewport();
    }

    public void UpdateToolFlagsAndHints()
    {
        OnPropertyChanged(nameof(IsFilletToolActive));
        OnPropertyChanged(nameof(IsChamferToolActive));
        OnPropertyChanged(nameof(IsOffsetToolActive));
        OnPropertyChanged(nameof(IsDimensionToolActive));
        OnPropertyChanged(nameof(IsAnnotationToolActive));
        OnPropertyChanged(nameof(IsPolygonToolActive));
        OnPropertyChanged(nameof(IsCalibrateToolActive));

        HasToolOptionsBar = IsFilletToolActive || IsChamferToolActive || IsOffsetToolActive ||
                            IsDimensionToolActive || IsAnnotationToolActive || IsPolygonToolActive ||
                            IsCalibrateToolActive || IsLinearPatternOpen || IsCircularPatternOpen || IsHudVisible;

        string toolId = _host.ActiveToolId;
        ActiveToolHint = toolId.ToLowerInvariant() switch
        {
            "select" => "Click or drag box (L→R Window, R→L Crossing) | Drag points to solve",
            "line" => "Click start, type Length [Tab] Angle, Enter or click end",
            "polyline" => "Click vertices sequentially, right-click/Esc to finish",
            "rect2pt" => "Click corner 1, type Width [Tab] Height, Enter or click corner 2",
            "crect" => "Click center, type Width [Tab] Height, Enter or click corner",
            "circle" => "Click center, type Diameter/Radius, Enter or click circumference",
            "circle3pt" => "Click 3 points on circumference",
            "arc3pt" => "Click start, end, and point on arc",
            "carc" => "Click center, radius/start, and end angle",
            "slot" => "Click center 1, center 2, and slot width",
            "polygon" => "Click center, set Sides, click vertex radius (+/- to adjust sides)",
            "trim" => "Click curve segment to trim between intersections",
            "extend" => "Click near line endpoint to extend to next boundary",
            "fillet" => "Set radius and click two corner lines",
            "chamfer" => "Set chamfer mode/distances and click two corner lines",
            "offset" => "Set distance, click curve then click offset side",
            "mirror" => "Select source entities (or click them), then click mirror line",
            "dimension" => "Click line/circle/arc, 2 points, or 2 lines; place label",
            "textnote" => "Set note text & click canvas to place",
            "leader" => "Click anchor point then click callout label point",
            "calibrate_image" => "Set real distance, then click 2 known points on underlay image",
            _ => _host.ActiveTab?.Tools.ActiveTool?.DisplayName ?? toolId
        };
    }

    public void SyncHudFromActiveTab()
    {
        InlineHudState hud = _host.ActiveTab.ToolContext.Hud;
        HudFields.Clear();
        if (hud.IsActive)
        {
            for (int i = 0; i < hud.Fields.Count; i++)
            {
                HudField f = hud.Fields[i];
                HudFields.Add(new HudFieldItemViewModel
                {
                    Index = i,
                    Name = f.Name,
                    RawText = f.IsLocked ? f.RawText : string.Empty,
                    DisplayText = f.FormatBadge(_host.CurrentDocument.DefaultUnit),
                    IsFocused = i == hud.ActiveIndex,
                    IsLocked = f.IsLocked,
                    HasError = f.HasError
                });
            }
        }
        IsHudVisible = HudFields.Count > 0;
        UpdateToolFlagsAndHints();
    }

    public void CommitHudFieldText(int index, string text)
    {
        InlineHudState hud = _host.ActiveTab.ToolContext.Hud;
        if (!hud.IsActive || index < 0 || index >= hud.Fields.Count) return;

        hud.SetFieldText(index, text, _host.CurrentDocument);
        if (IsFilletToolActive && !hud.Fields[index].HasError)
        {
            FilletRadiusExpr = text;
        }
        else if (IsOffsetToolActive && !hud.Fields[index].HasError)
        {
            OffsetDistanceExpr = text;
        }
        else if (IsCalibrateToolActive && !hud.Fields[index].HasError)
        {
            CalibrateDistanceExpr = text;
        }
        SyncHudFromActiveTab();
        _host.InvalidateViewport();
    }

    [RelayCommand]
    private void CommitHudField(HudFieldCommit? payload)
    {
        if (payload is not null)
        {
            CommitHudFieldText(payload.Index, payload.Text);
        }
    }

    [RelayCommand]
    public void CycleHudField(int currentIndex)
    {
        if (HudFields.Count == 0) return;
        int next = (currentIndex + 1) % HudFields.Count;
        _host.ActiveTab.ToolContext.Hud.SelectField(next);
        SyncHudFromActiveTab();
        _host.FocusViewport();
    }

    [RelayCommand]
    public void CommitHudEnter()
    {
        _host.ActiveTab.Tools.OnKeyDown(new ToolKeyEvent("Enter", "\r"));
        SyncHudFromActiveTab();
        _host.NotifyDocumentChanged(markDirty: false);
        _host.FocusViewport();
    }

    public bool ClosePatternPanels()
    {
        if (!IsLinearPatternOpen && !IsCircularPatternOpen) return false;
        IsLinearPatternOpen = false;
        IsCircularPatternOpen = false;
        UpdateToolFlagsAndHints();
        return true;
    }

    [RelayCommand]
    public void ToggleLinearPattern()
    {
        IsCircularPatternOpen = false;
        IsLinearPatternOpen = !IsLinearPatternOpen;
        UpdateToolFlagsAndHints();
    }

    [RelayCommand]
    public void ToggleCircularPattern()
    {
        IsLinearPatternOpen = false;
        IsCircularPatternOpen = !IsCircularPatternOpen;
        UpdateToolFlagsAndHints();
    }

    [RelayCommand]
    private void ApplyLinearPattern()
    {
        if (_host.ActiveTab.SelectedEntityIds.Count == 0)
        {
            _host.SetStatus("Select source entities for Linear Pattern first.");
            return;
        }

        ModifyResult res;
        try
        {
            res = LinearPatternOperation.Create(
                _host.ActiveTab.Session,
                _host.ActiveTab.SelectedEntityIds.ToList(),
                PatternDirX,
                PatternDirY,
                Math.Max(2, PatternCount),
                PatternSpacingExpr);
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            res = new ModifyResult(false, $"Invalid pattern spacing: {ex.Message}");
        }

        IsLinearPatternOpen = false;
        UpdateToolFlagsAndHints();
        _host.NotifyDocumentChanged(markDirty: res.Succeeded);
        _host.SetStatus(res.Succeeded ? $"Created linear pattern ({PatternCount} instances)." : res.ErrorMessage ?? "Linear pattern failed.");
    }

    [RelayCommand]
    private void ApplyCircularPattern()
    {
        if (_host.ActiveTab.SelectedEntityIds.Count == 0)
        {
            _host.SetStatus("Select source entities for Circular Pattern first.");
            return;
        }

        CadDocument doc = _host.CurrentDocument;
        Guid centerId = _host.ActiveTab.SelectedEntityIds
            .Select(doc.GetEntity)
            .OfType<PointEntity>()
            .FirstOrDefault()?.Id
            ?? doc.Entities.OfType<PointEntity>().FirstOrDefault(p => p.IsOrigin)?.Id
            ?? Guid.Empty;

        if (centerId == Guid.Empty)
        {
            _host.SetStatus("No center point available for circular pattern.");
            return;
        }

        var sources = _host.ActiveTab.SelectedEntityIds.Where(id => id != centerId).ToList();
        if (sources.Count == 0) sources = _host.ActiveTab.SelectedEntityIds.ToList();

        ModifyResult res;
        try
        {
            res = CircularPatternOperation.Create(
                _host.ActiveTab.Session,
                sources,
                centerId,
                Math.Max(2, CircularPatternCount),
                CircularPatternAngleExpr,
                CircularPatternEqualSpacing);
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            res = new ModifyResult(false, $"Invalid circular pattern angle: {ex.Message}");
        }

        IsCircularPatternOpen = false;
        UpdateToolFlagsAndHints();
        _host.NotifyDocumentChanged(markDirty: res.Succeeded);
        _host.SetStatus(res.Succeeded ? $"Created circular pattern ({CircularPatternCount} instances)." : res.ErrorMessage ?? "Circular pattern failed.");
    }

    private void SyncDimensionOptionsToContext()
    {
        if (_host.ActiveTab is null) return;
        ToolOptions opts = _host.ActiveTab.ToolContext.Options;
        if (string.Equals(DimensionModeText, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            opts.AutoDimensionKind = true;
        }
        else if (Enum.TryParse<ConstraintKind>(DimensionModeText, true, out ConstraintKind kind))
        {
            opts.AutoDimensionKind = false;
            opts.DimensionKindOverride = kind;
        }
    }
}
