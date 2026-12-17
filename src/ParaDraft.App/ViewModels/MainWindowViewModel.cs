using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Services;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;
using ParaDraft.IO;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using ParaDraft.Tools;
using ParaDraft.Tools.Modify;

namespace ParaDraft.App.ViewModels;

public sealed partial class DocumentTabViewModel : ObservableObject
{
    public DocumentTabViewModel(CadDocument document, string? filePath = null)
    {
        Session = new DocumentSession(document, featureRegenerator: new FeatureGroupRegenerator());
        _title = document.Name;
        _filePath = filePath;
        _activeLayerId = document.Layers.FirstOrDefault()?.Id ?? Guid.Empty;
        ToolContext = new ToolContext(Session)
        {
            ActiveLayerId = _activeLayerId,
            Camera = _camera
        };
        Tools = ToolRegistry.CreateDefaultManager(ToolContext);
    }

    public DocumentSession Session { get; }
    public ToolContext ToolContext { get; }
    public ToolManager Tools { get; }

    [ObservableProperty]
    private string _title = "Untitled";

    [ObservableProperty]
    private string? _filePath;

    [ObservableProperty]
    private bool _isDirty;

    [ObservableProperty]
    private CameraState _camera = new(0.0, 0.0, 4.0);

    [ObservableProperty]
    private Guid _activeLayerId;

    public string DisplayTitle => IsDirty ? $"{Title} *" : Title;

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DisplayTitle));
    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(DisplayTitle));

    partial void OnCameraChanged(CameraState value)
    {
        if (ToolContext is not null)
        {
            ToolContext.Camera = value;
        }
    }

    partial void OnActiveLayerIdChanged(Guid value)
    {
        if (ToolContext is not null)
        {
            ToolContext.ActiveLayerId = value;
        }
    }

    public HashSet<Guid> SelectedEntityIds => ToolContext.SelectedEntityIds;
    public HashSet<Guid> HighlightedEntityIds { get; } = [];
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly List<CommandPaletteEntry> _allPaletteEntries = [];
    private readonly AppSettings _settings;
    private bool _suppressSelectionLoading;

    public MainWindowViewModel()
    {
        _settings = AppSettingsService.Load();
        _isDarkTheme = _settings.IsDarkTheme;
        _snapEnabled = _settings.SnapEnabled;
        _printLineweights = _settings.PrintLineweights;

        foreach (string recent in _settings.RecentFiles)
        {
            RecentFiles.Add(recent);
        }

        CadDocument initialDoc = CreateSampleStarterDocument();
        initialDoc.DefaultUnit = _settings.DefaultUnit;
        initialDoc.Grid.MajorStepMm = _settings.GridMajorStepMm;
        initialDoc.Grid.Subdivisions = _settings.GridSubdivisions;
        initialDoc.Grid.SnapEnabled = _settings.SnapEnabled;

        BuildCommandPalette();

        var tab = new DocumentTabViewModel(initialDoc);
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    // Events consumed by MainWindow code-behind (Avalonia view concerns only)
    public event Action? FocusViewportRequested;
    public event Action? ZoomToFitRequested;
    public event Action<IEnumerable<Guid>>? ZoomToEntitiesRequested;
    public event Action<bool>? ThemeChangedRequested;

    // Collections
    public ObservableCollection<DocumentTabViewModel> Tabs { get; } = [];
    public ObservableCollection<string> RecentFiles { get; } = [];
    public ObservableCollection<ParameterItemViewModel> Parameters { get; } = [];
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];
    public ObservableCollection<ConstraintItemViewModel> ActiveConstraints { get; } = [];
    public ObservableCollection<AnnotationItemViewModel> Annotations { get; } = [];
    public ObservableCollection<SheetItemViewModel> Sheets { get; } = [];
    public ObservableCollection<ReferenceImageItemViewModel> ReferenceImages { get; } = [];
    public ObservableCollection<HudFieldItemViewModel> HudFields { get; } = [];
    public ObservableCollection<CommandPaletteEntry> FilteredPaletteEntries { get; } = [];

    // Enum / Option sources for XAML ComboBoxes
    public IReadOnlyList<DisplayUnit> AllUnits { get; } = Enum.GetValues<DisplayUnit>();
    public IReadOnlyList<PaperStandardSize> AllPaperSizes { get; } = Enum.GetValues<PaperStandardSize>();
    public IReadOnlyList<SheetOrientation> AllOrientations { get; } = Enum.GetValues<SheetOrientation>();
    public IReadOnlyList<ChamferMode> AllChamferModes { get; } = Enum.GetValues<ChamferMode>();
    public IReadOnlyList<HatchPattern> AllHatchPatterns { get; } = Enum.GetValues<HatchPattern>();
    public IReadOnlyList<ToleranceMode> AllToleranceModes { get; } = Enum.GetValues<ToleranceMode>();
    public IReadOnlyList<TextAlignment> AllTextAlignments { get; } = Enum.GetValues<TextAlignment>();
    public IReadOnlyList<string> DimensionUnitOverrideChoices { get; } = ["Inherit", "mm", "cm", "m", "in", "ft"];
    public IReadOnlyList<string> DimensionModeChoices { get; } =
        ["Auto", "Distance", "HorizontalDistance", "VerticalDistance", "Angle", "Radius", "Diameter"];

    // Workspace state
    [ObservableProperty] private DocumentTabViewModel _activeTab = null!;
    [ObservableProperty] private bool _isCamView;
    [ObservableProperty] private bool _isDarkTheme = true;
    [ObservableProperty] private bool _printLineweights;
    [ObservableProperty] private bool _showGrid = true;
    [ObservableProperty] private bool _showConstraintBadges = true;
    [ObservableProperty] private bool _snapEnabled = true;
    [ObservableProperty] private string _activeToolId = "select";
    [ObservableProperty] private bool _isConstructionMode;
    [ObservableProperty] private double _cursorX;
    [ObservableProperty] private double _cursorY;
    [ObservableProperty] private string _cursorXText = "X: 0.00 mm";
    [ObservableProperty] private string _cursorYText = "Y: 0.00 mm";
    [ObservableProperty] private string _dofStatusText = "DOF: Fully Constrained (0) ✓";
    [ObservableProperty] private string _dofStatusColor = "#22C55E";
    [ObservableProperty] private string _selectionSummary = "No selection";
    [ObservableProperty] private bool _isCommandPaletteOpen;
    [ObservableProperty] private bool _isQuickMenuOpen;
    [ObservableProperty] private string _commandPaletteQuery = string.Empty;
    [ObservableProperty] private RenderOptions _currentRenderOptions = new();
    [ObservableProperty] private string _statusMessage = "Ready";

    // Document & Grid Settings
    [ObservableProperty] private DisplayUnit _selectedUnit = DisplayUnit.Millimeters;
    [ObservableProperty] private double _gridMajorStepMm = 10.0;
    [ObservableProperty] private int _gridSubdivisions = 5;

    // Parameter creation inputs
    [ObservableProperty] private string _newParamName = string.Empty;
    [ObservableProperty] private string _newParamExpression = "25 mm";
    [ObservableProperty] private string _newParamComment = string.Empty;

    // Layer selection
    [ObservableProperty] private LayerItemViewModel? _selectedLayer;

    // Interactive Tool Options & HUD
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

    // Pattern Popovers
    [ObservableProperty] private bool _isLinearPatternOpen;
    [ObservableProperty] private double _patternDirX = 1.0;
    [ObservableProperty] private double _patternDirY;
    [ObservableProperty] private int _patternCount = 3;
    [ObservableProperty] private string _patternSpacingExpr = "20 mm";

    [ObservableProperty] private bool _isCircularPatternOpen;
    [ObservableProperty] private int _circularPatternCount = 6;
    [ObservableProperty] private string _circularPatternAngleExpr = "360 deg";
    [ObservableProperty] private bool _circularPatternEqualSpacing = true;

    // Selection Inspector
    [ObservableProperty] private bool _hasAnySelection;
    [ObservableProperty] private bool _hasSinglePointSelection;
    [ObservableProperty] private bool _hasSingleCircleOrArcSelection;
    [ObservableProperty] private bool _hasSingleLineSelection;
    [ObservableProperty] private double _selectedPointX;
    [ObservableProperty] private double _selectedPointY;
    [ObservableProperty] private bool _selectedPointIsOrigin;
    [ObservableProperty] private double _selectedRadius;
    [ObservableProperty] private double _selectedDiameter;
    [ObservableProperty] private string _selectedLineLengthText = string.Empty;
    [ObservableProperty] private string _selectedLineAngleText = string.Empty;
    [ObservableProperty] private LayerItemViewModel? _selectedEntityLayer;
    [ObservableProperty] private bool _selectedEntityIsConstruction;

    // Constraint & Dimension Inspector
    [ObservableProperty] private ConstraintItemViewModel? _selectedConstraint;
    [ObservableProperty] private bool _hasSelectedDimensionalConstraint;
    [ObservableProperty] private string _dimExpression = string.Empty;
    [ObservableProperty] private bool _dimIsDriving = true;
    [ObservableProperty] private string _dimUnitOverride = "Inherit";
    [ObservableProperty] private int _dimDecimalPlaces = 2;
    [ObservableProperty] private bool _dimSuppressTrailingZeros;
    [ObservableProperty] private string _dimPrefix = string.Empty;
    [ObservableProperty] private string _dimSuffix = string.Empty;
    [ObservableProperty] private ToleranceMode _dimToleranceMode = ToleranceMode.None;
    [ObservableProperty] private double _dimUpperTolMm;
    [ObservableProperty] private double _dimLowerTolMm;
    [ObservableProperty] private bool _dimShowExpressionName;

    // Annotation Inspector
    [ObservableProperty] private AnnotationItemViewModel? _selectedAnnotation;
    [ObservableProperty] private bool _hasSelectedTextOrLeader;
    [ObservableProperty] private bool _hasSelectedTextNote;
    [ObservableProperty] private bool _hasSelectedLeader;
    [ObservableProperty] private bool _hasSelectedHatch;
    [ObservableProperty] private string _annText = string.Empty;
    [ObservableProperty] private double _annFontSizeMm = 3.5;
    [ObservableProperty] private double _annRotationDeg;
    [ObservableProperty] private TextAlignment _annTextAlignment = TextAlignment.Left;
    [ObservableProperty] private bool _annHasBorder;
    [ObservableProperty] private bool _annUseDotTerminator;
    [ObservableProperty] private HatchPattern _annHatchPattern = HatchPattern.Ansi31;
    [ObservableProperty] private double _annHatchScale = 1.0;
    [ObservableProperty] private double _annHatchAngleDeg = 45.0;
    [ObservableProperty] private string _annHatchColorHex = "#94A3B8";
    [ObservableProperty] private double _annHatchOpacity = 0.4;

    // Paper Sheets & TitleBlock Inspector
    [ObservableProperty] private PaperStandardSize _newSheetSize = PaperStandardSize.A4;
    [ObservableProperty] private SheetOrientation _newSheetOrientation = SheetOrientation.Landscape;
    [ObservableProperty] private SheetItemViewModel? _selectedSheet;
    [ObservableProperty] private string _sheetName = string.Empty;
    [ObservableProperty] private PaperStandardSize _sheetSize = PaperStandardSize.A4;
    [ObservableProperty] private SheetOrientation _sheetOrientation = SheetOrientation.Landscape;
    [ObservableProperty] private double _sheetWidthMm = 297.0;
    [ObservableProperty] private double _sheetHeightMm = 210.0;
    [ObservableProperty] private double _sheetOriginX;
    [ObservableProperty] private double _sheetOriginY;
    [ObservableProperty] private int _sheetScaleNum = 1;
    [ObservableProperty] private int _sheetScaleDen = 1;
    [ObservableProperty] private double _sheetMarginMm = 10.0;
    [ObservableProperty] private string _tbTitle = string.Empty;
    [ObservableProperty] private string _tbPartNumber = string.Empty;
    [ObservableProperty] private string _tbRevision = "A";
    [ObservableProperty] private string _tbAuthor = string.Empty;
    [ObservableProperty] private string _tbDate = string.Empty;
    [ObservableProperty] private string _tbMaterial = string.Empty;
    [ObservableProperty] private string _tbUnits = "mm";

    public CadDocument CurrentDocument => ActiveTab.Session.Document;
    public SolveResult? CurrentSolveResult => ActiveTab.Session.LastSolveResult;

    public bool IsFilletToolActive => string.Equals(ActiveToolId, "fillet", StringComparison.OrdinalIgnoreCase);
    public bool IsChamferToolActive => string.Equals(ActiveToolId, "chamfer", StringComparison.OrdinalIgnoreCase);
    public bool IsOffsetToolActive => string.Equals(ActiveToolId, "offset", StringComparison.OrdinalIgnoreCase);
    public bool IsDimensionToolActive => string.Equals(ActiveToolId, "dimension", StringComparison.OrdinalIgnoreCase);
    public bool IsAnnotationToolActive => string.Equals(ActiveToolId, "textnote", StringComparison.OrdinalIgnoreCase)
        || string.Equals(ActiveToolId, "leader", StringComparison.OrdinalIgnoreCase);
    public bool IsPolygonToolActive => string.Equals(ActiveToolId, "polygon", StringComparison.OrdinalIgnoreCase);
    public bool IsCalibrateToolActive => string.Equals(ActiveToolId, "calibrate_image", StringComparison.OrdinalIgnoreCase);

    private void AttachTabCallbacks(DocumentTabViewModel tab)
    {
        tab.ToolContext.NotifyStatus ??= msg => StatusMessage = msg;
    }

    partial void OnActiveTabChanged(DocumentTabViewModel value)
    {
        AttachTabCallbacks(value);
        value.Tools.Activate(ActiveToolId);
        value.ToolContext.IsConstructionMode = IsConstructionMode;
        SyncToolOptionsToContext();
        RefreshFromActiveTab();
        SyncHudFromActiveTab();
    }

    partial void OnActiveToolIdChanged(string value)
    {
        if (ActiveTab is null) return;
        SyncToolOptionsToContext();
        ActiveTab.Tools.Activate(value);
        UpdateToolFlagsAndHints();
        SyncHudFromActiveTab();
        if (!string.Equals(value, "select", StringComparison.OrdinalIgnoreCase))
        {
            FocusViewportRequested?.Invoke();
        }
    }

    partial void OnIsConstructionModeChanged(bool value)
    {
        if (ActiveTab is not null)
        {
            ActiveTab.ToolContext.IsConstructionMode = value;
        }
    }

    partial void OnIsCamViewChanged(bool value) => UpdateRenderOptions();
    partial void OnShowGridChanged(bool value) => UpdateRenderOptions();
    partial void OnShowConstraintBadgesChanged(bool value) => UpdateRenderOptions();

    partial void OnIsDarkThemeChanged(bool value)
    {
        _settings.IsDarkTheme = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
        ThemeChangedRequested?.Invoke(value);
    }

    partial void OnPrintLineweightsChanged(bool value)
    {
        _settings.PrintLineweights = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
    }

    partial void OnSnapEnabledChanged(bool value)
    {
        if (_suppressSelectionLoading) return;
        _settings.SnapEnabled = value;
        if (ActiveTab is not null && CurrentDocument.Grid.SnapEnabled != value)
        {
            ActiveTab.Session.History.Execute(new UpdateDocumentSettingsCommand(null, null, null, value, "Toggle Snap"));
            ActiveTab.IsDirty = true;
        }
        AppSettingsService.Save(_settings);
    }

    partial void OnCommandPaletteQueryChanged(string value) => FilterPalette();

    // Sync tool option edits straight into ToolContext.Options
    partial void OnFilletRadiusExprChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.FilletRadiusExpr = value; }
    partial void OnChamferModeChanged(ChamferMode value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.ChamferMode = value; }
    partial void OnChamferDistance1ExprChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.ChamferDistance1Expr = value; }
    partial void OnChamferDistance2OrAngleExprChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.ChamferDistance2OrAngleExpr = value; }
    partial void OnOffsetDistanceExprChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.OffsetDistanceExpr = value; }
    partial void OnDimensionModeTextChanged(string value) => SyncDimensionOptionsToContext();
    partial void OnDimensionIsDrivingChanged(bool value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.DimensionIsDriving = value; }
    partial void OnDimensionExpressionChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.DimensionExpression = value; }
    partial void OnAnnotationTextChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.AnnotationText = value; }
    partial void OnAnnotationFontSizeMmChanged(double value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.AnnotationFontSizeMm = value; }
    partial void OnAnnotationHasBorderChanged(bool value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.AnnotationHasBorder = value; }
    partial void OnAnnotationUseDotChanged(bool value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.AnnotationUseDot = value; }
    partial void OnPolygonSidesChanged(int value)
    {
        if (ActiveTab is not null)
        {
            ActiveTab.ToolContext.Options.PolygonSides = Math.Clamp(value, 3, 64);
            if (ActiveTab.Tools.Tools.TryGetValue("polygon", out ITool? tool) && tool is ParaDraft.Tools.SketchTools.RegularPolygonTool poly)
            {
                poly.Sides = ActiveTab.ToolContext.Options.PolygonSides;
            }
        }
    }
    partial void OnCalibrateDistanceExprChanged(string value) { if (ActiveTab is not null) ActiveTab.ToolContext.Options.CalibrateDistanceExpr = value; }

    partial void OnSelectedConstraintChanged(ConstraintItemViewModel? value) => LoadSelectedConstraint();
    partial void OnSelectedAnnotationChanged(AnnotationItemViewModel? value) => LoadSelectedAnnotation();
    partial void OnSelectedSheetChanged(SheetItemViewModel? value) => LoadSelectedSheet();

    private void SyncDimensionOptionsToContext()
    {
        if (ActiveTab is null) return;
        ToolOptions opts = ActiveTab.ToolContext.Options;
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

    private void SyncToolOptionsToContext()
    {
        if (ActiveTab is null) return;
        ToolOptions opts = ActiveTab.ToolContext.Options;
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
        opts.PolygonSides = Math.Clamp(PolygonSides, 3, 64);
        opts.CalibrateDistanceExpr = CalibrateDistanceExpr;
    }

    private void UpdateToolFlagsAndHints()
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

        ActiveToolHint = ActiveToolId.ToLowerInvariant() switch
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
            _ => ActiveTab?.Tools.ActiveTool?.DisplayName ?? ActiveToolId
        };
    }

    // ==================== FILE / TAB / IMPORT / EXPORT OPERATIONS ====================

    [RelayCommand]
    private void NewTab()
    {
        var doc = CadDocument.CreateDefault($"Drawing {Tabs.Count + 1}");
        doc.DefaultUnit = SelectedUnit;
        doc.Grid.MajorStepMm = GridMajorStepMm;
        doc.Grid.Subdivisions = GridSubdivisions;
        doc.Grid.SnapEnabled = SnapEnabled;

        var tab = new DocumentTabViewModel(doc);
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
        StatusMessage = $"Created {doc.Name}";
    }

    [RelayCommand]
    private void CloseTab(DocumentTabViewModel? tab)
    {
        tab ??= ActiveTab;
        if (tab is null) return;

        int idx = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (Tabs.Count == 0)
        {
            NewTab();
            return;
        }

        if (ReferenceEquals(ActiveTab, tab))
        {
            ActiveTab = Tabs[Math.Clamp(idx - 1, 0, Tabs.Count - 1)];
        }
    }

    [RelayCommand]
    private void SelectTab(DocumentTabViewModel tab) => ActiveTab = tab;

    public void OpenDocumentFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        CadDocument doc = P2dSerializer.LoadFromFile(filePath);
        string title = Path.GetFileName(filePath);
        var tab = new DocumentTabViewModel(doc, filePath) { Title = title };
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
        AddRecentFile(filePath);
        StatusMessage = $"Opened {filePath}";
    }

    public void SaveActiveTabToPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        P2dSerializer.SaveToFile(CurrentDocument, filePath);
        ActiveTab.FilePath = filePath;
        ActiveTab.Title = Path.GetFileName(filePath);
        ActiveTab.IsDirty = false;
        AddRecentFile(filePath);
        StatusMessage = $"Saved {filePath}";
    }

    public void ImportDxfFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        CadDocument doc = DxfImporter.ImportFromFile(filePath);
        var tab = new DocumentTabViewModel(doc) { Title = Path.GetFileName(filePath), IsDirty = true };
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
        ZoomToFitRequested?.Invoke();
        StatusMessage = $"Imported DXF: {filePath}";
    }

    public void ImportSvgFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        CadDocument doc = SvgImporter.ImportFromFile(filePath);
        var tab = new DocumentTabViewModel(doc) { Title = Path.GetFileName(filePath), IsDirty = true };
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
        ZoomToFitRequested?.Invoke();
        StatusMessage = $"Imported SVG: {filePath}";
    }

    public void ImportReferenceImageFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ReferenceImage img = ReferenceImageCalibrator.CreateFromFile(filePath, ActiveTab.ActiveLayerId);
        ActiveTab.Session.History.Execute(new AddReferenceImageCommand(img, "Import Reference Image"));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Imported image: {Path.GetFileName(filePath)}";
    }

    public void ExportToPath(
        string format,
        string filePath,
        ExportPreset preset,
        bool svgHairline = false,
        DxfTargetVersion dxfVersion = DxfTargetVersion.AC1024,
        string? sheetName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var options = new ExportOptions(
            Preset: preset,
            DxfVersion: dxfVersion,
            SvgHairlineMode: svgHairline,
            SheetName: sheetName);

        switch (format.ToLowerInvariant())
        {
            case "dxf":
                DxfExporter.ExportToFile(CurrentDocument, filePath, options);
                break;
            case "svg":
                SvgExporter.ExportToFile(CurrentDocument, filePath, options, CurrentSolveResult);
                break;
            case "pdf":
                PdfExporter.ExportToFile(CurrentDocument, filePath, options, CurrentSolveResult);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), $"Unsupported export format '{format}'.");
        }
        StatusMessage = $"Exported {format.ToUpperInvariant()} ({preset}) to {filePath}";
    }

    private void AddRecentFile(string filePath)
    {
        _settings.RecentFiles.RemoveAll(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, filePath);
        if (_settings.RecentFiles.Count > 10)
        {
            _settings.RecentFiles.RemoveRange(10, _settings.RecentFiles.Count - 10);
        }

        RecentFiles.Clear();
        foreach (string r in _settings.RecentFiles)
        {
            RecentFiles.Add(r);
        }
        AppSettingsService.Save(_settings);
    }

    [RelayCommand]
    private void OpenRecentFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!File.Exists(path))
        {
            StatusMessage = $"File not found: {path}";
            return;
        }
        OpenDocumentFromPath(path);
    }

    [RelayCommand]
    private void ExportToDesktop(string format)
    {
        string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.GetTempPath();
        string baseName = Path.GetFileNameWithoutExtension(CurrentDocument.Name);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "drawing";
        string outPath = Path.Combine(dir, $"{baseName}.{format}");
        ExportToPath(format, outPath, IsCamView ? ExportPreset.CamOnly : ExportPreset.FullDrawing);
    }

    // ==================== VIEW, EDIT & TOOL COMMANDS ====================

    [RelayCommand] private void SetDesignView() => IsCamView = false;
    [RelayCommand] private void SetCamView() => IsCamView = true;
    [RelayCommand] private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;
    [RelayCommand] private void ToggleConstruction() => IsConstructionMode = !IsConstructionMode;
    [RelayCommand] private void SelectTool(string toolId) => ActiveToolId = toolId;
    [RelayCommand] private void ZoomToFit() => ZoomToFitRequested?.Invoke();

    [RelayCommand]
    private void ToggleCommandPalette()
    {
        IsQuickMenuOpen = false;
        IsCommandPaletteOpen = !IsCommandPaletteOpen;
        if (IsCommandPaletteOpen)
        {
            CommandPaletteQuery = string.Empty;
            FilterPalette();
        }
    }

    [RelayCommand]
    private void ToggleQuickMenu()
    {
        IsCommandPaletteOpen = false;
        IsQuickMenuOpen = !IsQuickMenuOpen;
    }

    [RelayCommand]
    private void SelectToolFromQuickMenu(string toolId)
    {
        ActiveToolId = toolId;
        IsQuickMenuOpen = false;
    }

    [RelayCommand]
    private void ExecutePaletteEntry(CommandPaletteEntry? entry)
    {
        if (entry is null) return;
        IsCommandPaletteOpen = false;
        entry.Execute();
    }

    [RelayCommand]
    private void Undo()
    {
        if (ActiveTab.Session.History.Undo())
        {
            ActiveTab.IsDirty = true;
            RefreshFromActiveTab();
            StatusMessage = "Undo";
        }
    }

    [RelayCommand]
    private void Redo()
    {
        if (ActiveTab.Session.History.Redo())
        {
            ActiveTab.IsDirty = true;
            RefreshFromActiveTab();
            StatusMessage = "Redo";
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        ActiveTab.SelectedEntityIds.Clear();
        foreach (SketchEntity e in CurrentDocument.Entities)
        {
            if (e is PointEntity pt && pt.IsOrigin) continue;
            if (CurrentDocument.GetLayer(e.LayerId) is { IsVisible: false } or { IsLocked: true }) continue;
            ActiveTab.SelectedEntityIds.Add(e.Id);
        }
        RefreshFromActiveTab();
    }

    [RelayCommand]
    private void DeleteSelection()
    {
        if (ActiveTab.SelectedEntityIds.Count == 0) return;
        var ids = ActiveTab.SelectedEntityIds.ToList();
        ActiveTab.Session.History.Execute(new RemoveEntitiesCommand(ids, "Delete Selection"));
        ActiveTab.SelectedEntityIds.Clear();
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Deleted {ids.Count} entity(s).";
    }

    [RelayCommand]
    private void ApplyDocumentSettings()
    {
        ActiveTab.Session.History.Execute(new UpdateDocumentSettingsCommand(
            SelectedUnit,
            GridMajorStepMm,
            GridSubdivisions,
            SnapEnabled,
            "Update Document Settings"));
        _settings.DefaultUnit = SelectedUnit;
        _settings.GridMajorStepMm = GridMajorStepMm;
        _settings.GridSubdivisions = GridSubdivisions;
        _settings.SnapEnabled = SnapEnabled;
        AppSettingsService.Save(_settings);
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Document settings updated ({UnitConverter.GetUnitSymbol(SelectedUnit)}, grid {GridMajorStepMm:F1} mm).";
    }

    [RelayCommand]
    private void SetDisplayUnit(DisplayUnit unit)
    {
        SelectedUnit = unit;
        ApplyDocumentSettings();
    }

    // ==================== PARAMETERS CRUD ====================

    [RelayCommand]
    private void AddParameter()
    {
        string name = string.IsNullOrWhiteSpace(NewParamName)
            ? $"param_{CurrentDocument.Parameters.Count + 1}"
            : NewParamName.Trim();
        string expr = string.IsNullOrWhiteSpace(NewParamExpression) ? "25 mm" : NewParamExpression.Trim();

        var param = new ParameterDefinition
        {
            Name = name,
            Expression = expr,
            Comment = NewParamComment.Trim()
        };
        ActiveTab.Session.History.Execute(new AddParameterCommand(param));
        NewParamName = string.Empty;
        NewParamComment = string.Empty;
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Added parameter '{param.Name}'.";
    }

    [RelayCommand]
    private void UpdateParameter(ParameterItemViewModel? item)
    {
        if (item is null) return;
        string name = item.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusMessage = "Parameter name cannot be empty.";
            return;
        }

        ActiveTab.Session.History.Execute(new UpdateParameterCommand(
            item.Id, name, item.Expression.Trim(), item.Comment.Trim()));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Updated parameter '{name}'.";
    }

    [RelayCommand]
    private void DeleteParameter(ParameterItemViewModel? item)
    {
        if (item is null) return;
        ActiveTab.Session.History.Execute(new RemoveParameterCommand(item.Id));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Removed parameter '{item.Name}'.";
    }

    // ==================== LAYERS CRUD ====================

    [RelayCommand]
    private void AddLayer()
    {
        var layer = new Layer
        {
            Name = $"Layer {CurrentDocument.Layers.Count + 1}",
            ColorHex = "#38BDF8"
        };
        ActiveTab.Session.History.Execute(new AddLayerCommand(layer));
        ActiveTab.ActiveLayerId = layer.Id;
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Added layer '{layer.Name}'.";
    }

    [RelayCommand]
    private void SetActiveLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        ActiveTab.ActiveLayerId = item.Id;
        RefreshFromActiveTab();
        StatusMessage = $"Active layer: {item.Name}";
    }

    [RelayCommand]
    private void UpdateLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        CommitLayerChange(item);
    }

    private void CommitLayerChange(LayerItemViewModel item)
    {
        ActiveTab.Session.History.Execute(new UpdateLayerCommand(item.Id, l =>
        {
            l.Name = string.IsNullOrWhiteSpace(item.Name) ? l.Name : item.Name.Trim();
            l.IsVisible = item.IsVisible;
            l.IsLocked = item.IsLocked;
            l.IsPrintable = item.IsPrintable;
            l.IsCamExportable = item.IsCamExportable;
            l.ColorHex = string.IsNullOrWhiteSpace(item.ColorHex) ? l.ColorHex : item.ColorHex.Trim();
            l.LineWidthMm = Math.Clamp(item.LineWidthMm, 0.05, 5.0);
        }));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
    }

    [RelayCommand]
    private void DeleteLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        if (CurrentDocument.Layers.Count <= 1)
        {
            StatusMessage = "Cannot remove the last remaining layer.";
            return;
        }
        ActiveTab.Session.History.Execute(new RemoveLayerCommand(item.Id));
        if (CurrentDocument.GetLayer(ActiveTab.ActiveLayerId) is null)
        {
            ActiveTab.ActiveLayerId = CurrentDocument.Layers[0].Id;
        }
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Removed layer '{item.Name}'.";
    }

    // ==================== CONSTRAINTS & DIMENSIONS ====================

    [RelayCommand]
    private void ApplyConstraint(string kindName)
    {
        if (!Enum.TryParse<ConstraintKind>(kindName, ignoreCase: true, out ConstraintKind kind))
        {
            StatusMessage = $"Unknown constraint '{kindName}'.";
            return;
        }

        string? expr = kind.ToString().Contains("Distance", StringComparison.Ordinal) ||
                       kind is ConstraintKind.Angle or ConstraintKind.Radius or ConstraintKind.Diameter
            ? (string.IsNullOrWhiteSpace(DimensionExpression) ? null : DimensionExpression)
            : null;

        ModifyResult res = ConstraintHelper.ApplyConstraint(
            ActiveTab.Session,
            ActiveTab.SelectedEntityIds,
            kind,
            expr,
            DimensionIsDriving);

        if (res.Succeeded)
        {
            ActiveTab.IsDirty = true;
            RefreshFromActiveTab();
            StatusMessage = $"Applied {kind}.";
        }
        else
        {
            StatusMessage = res.ErrorMessage ?? $"Could not apply {kind}.";
        }
    }

    [RelayCommand]
    private void DeleteConstraint(ConstraintItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedConstraint?.Id;
        if (targetId is not { } id) return;
        ActiveTab.Session.History.Execute(new RemoveConstraintCommand(id));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Removed constraint.";
    }

    [RelayCommand]
    private void ApplySelectedDimension()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional) return;
        ConstraintDefinition? c = CurrentDocument.Constraints.FirstOrDefault(x => x.Id == SelectedConstraint.Id);
        if (c is null) return;

        string? expr = string.IsNullOrWhiteSpace(DimExpression) ? null : DimExpression.Trim();
        double val = c.Value;
        if (expr is not null)
        {
            try
            {
                ExpressionUnitKind expected = c.Kind == ConstraintKind.Angle
                    ? ExpressionUnitKind.Angle
                    : ExpressionUnitKind.Length;
                var evalCtx = new ExpressionEvaluationContext(
                    CurrentDocument.DefaultUnit, expected, ActiveTab.Session.ResolvedVariables);
                val = ExpressionEvaluator.Evaluate(expr, evalCtx).CanonicalValue;
            }
            catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
            {
                StatusMessage = $"Invalid expression: {ex.Message}";
                return;
            }
        }

        ActiveTab.Session.History.Execute(new UpdateConstraintCommand(c.Id, expr, val, DimIsDriving));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Updated dimension.";
    }

    [RelayCommand]
    private void ApplyDimensionFormat()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional) return;
        DisplayUnit? unitOverride = DimUnitOverride switch
        {
            "mm" => DisplayUnit.Millimeters,
            "cm" => DisplayUnit.Centimeters,
            "m" => DisplayUnit.Meters,
            "in" => DisplayUnit.Inches,
            "ft" => DisplayUnit.Feet,
            _ => null
        };

        ActiveTab.Session.History.Execute(new UpdateConstraintFormatCommand(SelectedConstraint.Id, f =>
        {
            f.DisplayUnitOverride = unitOverride;
            f.DecimalPlaces = Math.Clamp(DimDecimalPlaces, 0, 6);
            f.SuppressTrailingZeros = DimSuppressTrailingZeros;
            f.Prefix = DimPrefix ?? string.Empty;
            f.Suffix = DimSuffix ?? string.Empty;
            f.ToleranceMode = DimToleranceMode;
            f.UpperToleranceMm = DimUpperTolMm;
            f.LowerToleranceMm = DimLowerTolMm;
            f.ShowExpressionName = DimShowExpressionName;
        }));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Updated dimension formatting.";
    }

    // ==================== PATTERNS & SELECTION EDITING ====================

    [RelayCommand]
    private void ToggleLinearPattern()
    {
        IsCircularPatternOpen = false;
        IsLinearPatternOpen = !IsLinearPatternOpen;
        UpdateToolFlagsAndHints();
    }

    [RelayCommand]
    private void ToggleCircularPattern()
    {
        IsLinearPatternOpen = false;
        IsCircularPatternOpen = !IsCircularPatternOpen;
        UpdateToolFlagsAndHints();
    }

    [RelayCommand]
    private void ApplyLinearPattern()
    {
        if (ActiveTab.SelectedEntityIds.Count == 0)
        {
            StatusMessage = "Select source entities for Linear Pattern first.";
            return;
        }

        ModifyResult res;
        try
        {
            res = LinearPatternOperation.Create(
                ActiveTab.Session,
                ActiveTab.SelectedEntityIds.ToList(),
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
        ActiveTab.IsDirty |= res.Succeeded;
        RefreshFromActiveTab();
        StatusMessage = res.Succeeded ? $"Created linear pattern ({PatternCount} instances)." : res.ErrorMessage ?? "Linear pattern failed.";
    }

    [RelayCommand]
    private void ApplyCircularPattern()
    {
        if (ActiveTab.SelectedEntityIds.Count == 0)
        {
            StatusMessage = "Select source entities for Circular Pattern first.";
            return;
        }

        Guid centerId = ActiveTab.SelectedEntityIds
            .Select(CurrentDocument.GetEntity)
            .OfType<PointEntity>()
            .FirstOrDefault()?.Id
            ?? CurrentDocument.Entities.OfType<PointEntity>().FirstOrDefault(p => p.IsOrigin)?.Id
            ?? Guid.Empty;

        if (centerId == Guid.Empty)
        {
            StatusMessage = "No center point available for circular pattern.";
            return;
        }

        var sources = ActiveTab.SelectedEntityIds.Where(id => id != centerId).ToList();
        if (sources.Count == 0) sources = ActiveTab.SelectedEntityIds.ToList();

        ModifyResult res;
        try
        {
            res = CircularPatternOperation.Create(
                ActiveTab.Session,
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
        ActiveTab.IsDirty |= res.Succeeded;
        RefreshFromActiveTab();
        StatusMessage = res.Succeeded ? $"Created circular pattern ({CircularPatternCount} instances)." : res.ErrorMessage ?? "Circular pattern failed.";
    }

    [RelayCommand]
    private void ApplySelectionProperties()
    {
        if (!HasAnySelection) return;
        var ids = ActiveTab.SelectedEntityIds.ToList();

        ActiveTab.Session.History.BeginTransaction("Update Selection Properties");
        ActiveTab.Session.History.Execute(new UpdateEntityPropertiesCommand(
            ids,
            SelectedEntityLayer?.Id,
            SelectedEntityIsConstruction));

        if (ids.Count == 1)
        {
            SketchEntity? single = CurrentDocument.GetEntity(ids[0]);
            if (single is PointEntity pt && !pt.IsOrigin)
            {
                if (Math.Abs(pt.X - SelectedPointX) > 1e-9 || Math.Abs(pt.Y - SelectedPointY) > 1e-9)
                {
                    ActiveTab.Session.History.Execute(new MovePointsCommand(
                        new Dictionary<Guid, (double, double, double, double)>
                        {
                            [pt.Id] = (pt.X, pt.Y, SelectedPointX, SelectedPointY)
                        },
                        "Move Point"));
                }
            }
            else if (single is CircleEntity c && SelectedRadius > Tolerances.GeoEps)
            {
                ActiveTab.Session.History.Execute(new UpdateCircleRadiusCommand(c.Id, c.Radius, SelectedRadius));
            }
            else if (single is ArcEntity a && SelectedRadius > Tolerances.GeoEps)
            {
                ActiveTab.Session.History.Execute(new UpdateCircleRadiusCommand(a.Id, a.Radius, SelectedRadius));
            }
        }

        ActiveTab.Session.History.Commit();
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Updated selection properties.";
    }

    partial void OnSelectedRadiusChanged(double value)
    {
        if (!_suppressSelectionLoading)
        {
            _suppressSelectionLoading = true;
            SelectedDiameter = value * 2.0;
            _suppressSelectionLoading = false;
        }
    }

    partial void OnSelectedDiameterChanged(double value)
    {
        if (!_suppressSelectionLoading)
        {
            _suppressSelectionLoading = true;
            SelectedRadius = value * 0.5;
            _suppressSelectionLoading = false;
        }
    }

    // ==================== ANNOTATIONS ====================

    [RelayCommand]
    private void AddCenterMark()
    {
        var targets = ActiveTab.SelectedEntityIds
            .Select(CurrentDocument.GetEntity)
            .Where(e => e is CircleEntity or ArcEntity)
            .Cast<SketchEntity>()
            .ToList();

        if (targets.Count == 0)
        {
            StatusMessage = "Select 1 or more circles/arcs to add Center Marks.";
            return;
        }

        ActiveTab.Session.History.BeginTransaction("Add Center Marks");
        foreach (SketchEntity e in targets)
        {
            ActiveTab.Session.History.Execute(new AddAnnotationCommand(new CenterMark
            {
                LayerId = ActiveTab.ActiveLayerId,
                TargetCurveId = e.Id
            }));
        }
        ActiveTab.Session.History.Commit();
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Added {targets.Count} Center Mark(s).";
    }

    [RelayCommand]
    private void AddCenterLine()
    {
        var curves = ActiveTab.SelectedEntityIds
            .Select(CurrentDocument.GetEntity)
            .Where(e => e is LineEntity or CircleEntity or ArcEntity)
            .Cast<SketchEntity>()
            .ToList();

        if (curves.Count != 2)
        {
            StatusMessage = "Select exactly 2 lines or circles/arcs to add a CenterLine.";
            return;
        }

        ActiveTab.Session.History.Execute(new AddAnnotationCommand(new CenterLine
        {
            LayerId = ActiveTab.ActiveLayerId,
            FirstEntityId = curves[0].Id,
            SecondEntityId = curves[1].Id
        }, "Add CenterLine"));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Added CenterLine.";
    }

    [RelayCommand]
    private void AddHatch()
    {
        var boundaryIds = ActiveTab.SelectedEntityIds
            .Select(CurrentDocument.GetEntity)
            .Where(e => e is LineEntity or CircleEntity or ArcEntity)
            .Select(e => e!.Id)
            .ToList();

        if (boundaryIds.Count == 0)
        {
            boundaryIds = CurrentDocument.Entities
                .Where(e => !e.IsConstruction && e is LineEntity or CircleEntity or ArcEntity)
                .Select(e => e.Id)
                .ToList();
        }

        var hatch = new HatchRegion { LayerId = ActiveTab.ActiveLayerId };
        hatch.BoundaryEntityIds.AddRange(boundaryIds);

        HatchGeometry resolved = HatchLoopResolver.Resolve(CurrentDocument, hatch);
        if (resolved.Loops.Count == 0)
        {
            StatusMessage = "No closed profile loop found for hatching.";
            return;
        }

        ActiveTab.Session.History.Execute(new AddAnnotationCommand(hatch, "Add Hatch"));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Added Hatch ({resolved.Loops.Count} loop(s), net area {resolved.NetAreaMm2:F1} mm²).";
    }

    [RelayCommand]
    private void ApplyAnnotationEdits()
    {
        if (SelectedAnnotation is null) return;
        ActiveTab.Session.History.Execute(new UpdateAnnotationCommand(SelectedAnnotation.Id, ann =>
        {
            switch (ann)
            {
                case TextNote tn:
                    tn.Text = AnnText;
                    tn.FontSizeMm = Math.Clamp(AnnFontSizeMm, 1.0, 50.0);
                    tn.RotationDeg = AnnRotationDeg;
                    tn.Alignment = AnnTextAlignment;
                    tn.HasBorder = AnnHasBorder;
                    break;
                case LeaderCallout lc:
                    lc.Text = AnnText;
                    lc.FontSizeMm = Math.Clamp(AnnFontSizeMm, 1.0, 50.0);
                    lc.UseDotTerminator = AnnUseDotTerminator;
                    break;
                case HatchRegion hr:
                    hr.Pattern = AnnHatchPattern;
                    hr.Scale = Math.Clamp(AnnHatchScale, 0.1, 10.0);
                    hr.AngleDeg = AnnHatchAngleDeg;
                    hr.ColorHex = string.IsNullOrWhiteSpace(AnnHatchColorHex) ? hr.ColorHex : AnnHatchColorHex;
                    hr.Opacity = Math.Clamp(AnnHatchOpacity, 0.05, 1.0);
                    break;
            }
        }));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Updated annotation.";
    }

    [RelayCommand]
    private void DeleteAnnotation(AnnotationItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedAnnotation?.Id;
        if (targetId is not { } id) return;
        ActiveTab.Session.History.Execute(new RemoveAnnotationCommand(id));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Removed annotation.";
    }

    // ==================== PAPER SHEETS & TITLE BLOCK ====================

    [RelayCommand]
    private void AddSheet()
    {
        PaperSheet sheet = PaperSheetService.CreateSheet(
            $"Sheet {CurrentDocument.Sheets.Count + 1}",
            NewSheetSize,
            NewSheetOrientation);
        sheet.TitleBlock.Units = UnitConverter.GetUnitSymbol(CurrentDocument.DefaultUnit);

        ActiveTab.Session.History.Execute(new AddSheetCommand(sheet));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        SelectedSheet = Sheets.FirstOrDefault(s => s.Id == sheet.Id);
        StatusMessage = $"Added {sheet.Name} ({sheet.StandardSize} {sheet.Orientation}).";
    }

    [RelayCommand]
    private void ApplySheetEdits()
    {
        if (SelectedSheet is null) return;
        ActiveTab.Session.History.Execute(new UpdateSheetCommand(SelectedSheet.Id, s =>
        {
            s.Name = string.IsNullOrWhiteSpace(SheetName) ? s.Name : SheetName.Trim();
            s.StandardSize = SheetSize;
            s.Orientation = SheetOrientation;
            if (SheetSize != PaperStandardSize.Custom)
            {
                (double w, double h) = PaperSheetService.GetStandardSizeMm(SheetSize, SheetOrientation);
                s.WidthMm = w;
                s.HeightMm = h;
            }
            else
            {
                s.WidthMm = Math.Max(10.0, SheetWidthMm);
                s.HeightMm = Math.Max(10.0, SheetHeightMm);
            }
            s.OriginX = SheetOriginX;
            s.OriginY = SheetOriginY;
            s.ScaleNumerator = Math.Max(1, SheetScaleNum);
            s.ScaleDenominator = Math.Max(1, SheetScaleDen);
            s.MarginMm = Math.Max(0.0, SheetMarginMm);
            s.TitleBlock.Title = TbTitle;
            s.TitleBlock.PartNumber = TbPartNumber;
            s.TitleBlock.Revision = TbRevision;
            s.TitleBlock.Author = TbAuthor;
            s.TitleBlock.Date = TbDate;
            s.TitleBlock.Material = TbMaterial;
            s.TitleBlock.Units = TbUnits;
        }));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Updated Paper Sheet & Title Block.";
    }

    [RelayCommand]
    private void DeleteSheet(SheetItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedSheet?.Id;
        if (targetId is not { } id) return;
        ActiveTab.Session.History.Execute(new RemoveSheetCommand(id));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = "Removed Paper Sheet.";
    }

    // ==================== REFERENCE IMAGES ====================

    [RelayCommand]
    private void StartCalibrateImage(ReferenceImageItemViewModel? item)
    {
        if (item is null) return;
        ActiveTab.ToolContext.Options.CalibrateImageId = item.Id;
        ActiveToolId = "calibrate_image";
    }

    private void CommitReferenceImageChange(ReferenceImageItemViewModel item)
    {
        ActiveTab.Session.History.Execute(new UpdateReferenceImageCommand(item.Id, r =>
        {
            r.Opacity = Math.Clamp(item.Opacity, 0.1, 1.0);
            r.IsLocked = item.IsLocked;
        }));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
    }

    [RelayCommand]
    private void DeleteReferenceImage(ReferenceImageItemViewModel? item)
    {
        if (item is null) return;
        ActiveTab.Session.History.Execute(new RemoveReferenceImageCommand(item.Id));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        StatusMessage = $"Removed reference image '{item.FileName}'.";
    }

    // ==================== DOF DIAGNOSTICS ====================

    [RelayCommand]
    private void HighlightDofIssues()
    {
        ActiveTab.HighlightedEntityIds.Clear();
        SolveResult? res = ActiveTab.Session.LastSolveResult;
        if (res is null) return;

        bool hasConflicts = res.ConflictingConstraintIds.Count > 0;
        foreach (var (id, state) in res.EntityStates)
        {
            if ((hasConflicts && state == EntityConstraintState.Conflicting) ||
                (!hasConflicts && state == EntityConstraintState.UnderConstrained))
            {
                ActiveTab.HighlightedEntityIds.Add(id);
            }
        }

        if (hasConflicts && ActiveTab.HighlightedEntityIds.Count > 0)
        {
            ZoomToEntitiesRequested?.Invoke(ActiveTab.HighlightedEntityIds.ToList());
            StatusMessage = $"Isolated {res.ConflictingConstraintIds.Count} conflicting constraint(s).";
        }
        else if (ActiveTab.HighlightedEntityIds.Count > 0)
        {
            StatusMessage = $"Highlighted {ActiveTab.HighlightedEntityIds.Count} under-constrained entity(s).";
        }
        else
        {
            StatusMessage = "Sketch is fully constrained.";
        }
        UpdateRenderOptions();
    }

    // ==================== INTERACTIVE HUD SYNC ====================

    public void UpdateCursor(Vec2 world)
    {
        CursorX = world.X;
        CursorY = world.Y;
        string sym = UnitConverter.GetUnitSymbol(CurrentDocument.DefaultUnit);
        double ux = UnitConverter.FromMillimeters(world.X, CurrentDocument.DefaultUnit);
        double uy = UnitConverter.FromMillimeters(world.Y, CurrentDocument.DefaultUnit);
        CursorXText = $"X: {ux:F2} {sym}";
        CursorYText = $"Y: {uy:F2} {sym}";
    }

    public void SyncHudFromActiveTab()
    {
        InlineHudState hud = ActiveTab.ToolContext.Hud;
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
                    DisplayText = f.FormatBadge(CurrentDocument.DefaultUnit),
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
        InlineHudState hud = ActiveTab.ToolContext.Hud;
        if (!hud.IsActive || index < 0 || index >= hud.Fields.Count) return;

        hud.SetFieldText(index, text, CurrentDocument);
        if (string.Equals(ActiveToolId, "fillet", StringComparison.OrdinalIgnoreCase) && !hud.Fields[index].HasError)
        {
            FilletRadiusExpr = text;
        }
        else if (string.Equals(ActiveToolId, "offset", StringComparison.OrdinalIgnoreCase) && !hud.Fields[index].HasError)
        {
            OffsetDistanceExpr = text;
        }
        else if (string.Equals(ActiveToolId, "calibrate_image", StringComparison.OrdinalIgnoreCase) && !hud.Fields[index].HasError)
        {
            CalibrateDistanceExpr = text;
        }
        SyncHudFromActiveTab();
        ActiveTab.ToolContext.Invalidate();
    }

    [RelayCommand]
    private void CommitHudEnter()
    {
        ActiveTab.Tools.OnKeyDown(new ToolKeyEvent("Enter", "\r"));
        SyncHudFromActiveTab();
        RefreshFromActiveTab();
        FocusViewportRequested?.Invoke();
    }

    // ==================== REFRESH & LOAD INSPECTORS ====================

    public void RefreshFromActiveTab()
    {
        CadDocument doc = ActiveTab.Session.Document;
        SolveResult? res = ActiveTab.Session.LastSolveResult;

        SelectedUnit = doc.DefaultUnit;
        GridMajorStepMm = doc.Grid.MajorStepMm;
        GridSubdivisions = doc.Grid.Subdivisions;
        _suppressSelectionLoading = true;
        SnapEnabled = doc.Grid.SnapEnabled;
        _suppressSelectionLoading = false;

        Parameters.Clear();
        string unitSym = UnitConverter.GetUnitSymbol(doc.DefaultUnit);
        foreach (ParameterDefinition p in doc.Parameters)
        {
            ActiveTab.Session.ParameterDiagnostics.TryGetValue(p.Id, out var diag);
            double converted = UnitConverter.FromMillimeters(p.EvaluatedMm, doc.DefaultUnit);
            Parameters.Add(new ParameterItemViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Expression = p.Expression,
                EvaluatedMm = p.EvaluatedMm,
                EvaluatedDisplay = $"{converted.ToString("F2", CultureInfo.InvariantCulture)} {unitSym}",
                Comment = p.Comment,
                ErrorMessage = diag is { IsSuccess: false } ? diag.ErrorMessage : null
            });
        }

        Guid? prevSelectedLayerId = SelectedLayer?.Id;
        Layers.Clear();
        foreach (Layer l in doc.Layers)
        {
            var lvm = new LayerItemViewModel
            {
                SuppressCallbacks = true,
                Id = l.Id,
                Name = l.Name,
                IsVisible = l.IsVisible,
                IsLocked = l.IsLocked,
                IsPrintable = l.IsPrintable,
                IsCamExportable = l.IsCamExportable,
                ColorHex = l.ColorHex,
                LineWidthMm = l.LineWidthMm,
                IsActive = l.Id == ActiveTab.ActiveLayerId
            };
            lvm.SuppressCallbacks = false;
            lvm.CommitCallback = CommitLayerChange;
            Layers.Add(lvm);
        }
        SelectedLayer = Layers.FirstOrDefault(l => l.Id == prevSelectedLayerId) ?? Layers.FirstOrDefault();

        Guid? prevConstraintId = SelectedConstraint?.Id;
        var conflictIds = res?.ConflictingConstraintIds.ToHashSet() ?? [];
        var redundantIds = res?.RedundantConstraintIds.ToHashSet() ?? [];
        ActiveConstraints.Clear();
        foreach (ConstraintDefinition c in doc.Constraints)
        {
            string formatted = c.IsDimensional
                ? DimensionFormatter.Format(c, doc, res)
                : c.Kind.ToString();
            string summary = c.IsDimensional
                ? $"{c.Kind}: {formatted}{(c.IsDriving ? "" : " (Ref)")}"
                : $"{c.Kind} ({c.EntityIds.Count})";

            ActiveConstraints.Add(new ConstraintItemViewModel
            {
                Id = c.Id,
                Kind = c.Kind.ToString(),
                Summary = summary,
                Expression = c.Expression,
                MeasuredDisplay = formatted,
                IsDimensional = c.IsDimensional,
                IsDriving = c.IsDriving,
                IsConflicting = conflictIds.Contains(c.Id),
                IsRedundant = redundantIds.Contains(c.Id)
            });
        }
        SelectedConstraint = ActiveConstraints.FirstOrDefault(c => c.Id == prevConstraintId);

        Guid? prevAnnotationId = SelectedAnnotation?.Id;
        Annotations.Clear();
        foreach (AnnotationEntity ann in doc.Annotations)
        {
            (string kindLabel, string summary) = ann switch
            {
                TextNote tn => ("Text", tn.Text),
                LeaderCallout lc => ("Leader", lc.Text),
                CenterMark => ("CenterMark", "Center Mark"),
                CenterLine => ("CenterLine", "CenterLine"),
                HatchRegion hr => ("Hatch", $"{hr.Pattern} ({hr.Scale:F1}x)"),
                _ => ("Annotation", ann.GetType().Name)
            };
            Annotations.Add(new AnnotationItemViewModel
            {
                Id = ann.Id,
                KindLabel = kindLabel,
                Summary = $"{kindLabel}: {summary}"
            });
        }
        SelectedAnnotation = Annotations.FirstOrDefault(a => a.Id == prevAnnotationId);

        Guid? prevSheetId = SelectedSheet?.Id;
        Sheets.Clear();
        foreach (PaperSheet s in doc.Sheets)
        {
            Sheets.Add(new SheetItemViewModel
            {
                Id = s.Id,
                Name = s.Name,
                Summary = $"{s.Name} ({s.StandardSize} {PaperSheetService.GetScaleText(s)})"
            });
        }
        SelectedSheet = Sheets.FirstOrDefault(s => s.Id == prevSheetId) ?? Sheets.FirstOrDefault();

        ReferenceImages.Clear();
        foreach (ReferenceImage img in doc.ReferenceImages)
        {
            var rvm = new ReferenceImageItemViewModel
            {
                SuppressCallbacks = true,
                Id = img.Id,
                FileName = Path.GetFileName(img.FilePath),
                WidthMm = img.WidthMm,
                HeightMm = img.HeightMm,
                Opacity = img.Opacity,
                IsLocked = img.IsLocked
            };
            rvm.SuppressCallbacks = false;
            rvm.CommitCallback = CommitReferenceImageChange;
            ReferenceImages.Add(rvm);
        }

        if (res is null)
        {
            DofStatusText = "DOF: --";
            DofStatusColor = "#94A3B8";
        }
        else
        {
            (DofStatusText, DofStatusColor) = res.Status switch
            {
                SolveStatus.FullyConstrained => ("DOF: Fully Constrained (0) ✓", "#22C55E"),
                SolveStatus.UnderConstrained => ($"DOF: Under Constrained ({res.DegreesOfFreedom})", "#60A5FA"),
                SolveStatus.OverConstrainedRedundant => ($"Redundant ({res.RedundantConstraintIds.Count}) | DOF: {res.DegreesOfFreedom}", "#F59E0B"),
                SolveStatus.Conflicting => ($"Conflicting ({res.ConflictingConstraintIds.Count})", "#EF4444"),
                _ => ($"{res.Status} ({res.DegreesOfFreedom})", "#F59E0B")
            };
        }

        LoadSelectionInspector(doc);
        UpdateRenderOptions();
        OnPropertyChanged(nameof(CurrentDocument));
        OnPropertyChanged(nameof(CurrentSolveResult));
    }

    private void LoadSelectionInspector(CadDocument doc)
    {
        _suppressSelectionLoading = true;
        int count = ActiveTab.SelectedEntityIds.Count;
        HasAnySelection = count > 0;
        HasSinglePointSelection = false;
        HasSingleCircleOrArcSelection = false;
        HasSingleLineSelection = false;

        if (count == 0)
        {
            SelectionSummary = "No selection";
            _suppressSelectionLoading = false;
            return;
        }

        SketchEntity? first = doc.GetEntity(ActiveTab.SelectedEntityIds.First());
        if (first is not null)
        {
            SelectedEntityLayer = Layers.FirstOrDefault(l => l.Id == first.LayerId);
            SelectedEntityIsConstruction = first.IsConstruction;
        }

        if (count == 1 && first is not null)
        {
            switch (first)
            {
                case PointEntity pt:
                    HasSinglePointSelection = true;
                    SelectedPointX = pt.X;
                    SelectedPointY = pt.Y;
                    SelectedPointIsOrigin = pt.IsOrigin;
                    SelectionSummary = pt.IsOrigin ? "Origin Point (0, 0)" : "Point";
                    break;
                case LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b:
                    HasSingleLineSelection = true;
                    Vec2 d = new(b.X - a.X, b.Y - a.Y);
                    double lenDisplay = UnitConverter.FromMillimeters(d.Length, doc.DefaultUnit);
                    SelectedLineLengthText = $"{lenDisplay:F2} {UnitConverter.GetUnitSymbol(doc.DefaultUnit)}";
                    SelectedLineAngleText = $"{UnitConverter.RadiansToDegrees(d.Angle()):F1}°";
                    SelectionSummary = "Line";
                    break;
                case CircleEntity c:
                    HasSingleCircleOrArcSelection = true;
                    SelectedRadius = c.Radius;
                    SelectedDiameter = c.Radius * 2.0;
                    SelectionSummary = "Circle";
                    break;
                case ArcEntity arc:
                    HasSingleCircleOrArcSelection = true;
                    SelectedRadius = arc.Radius;
                    SelectedDiameter = arc.Radius * 2.0;
                    SelectionSummary = "Arc";
                    break;
                default:
                    SelectionSummary = first.GetType().Name;
                    break;
            }
        }
        else
        {
            SelectionSummary = $"{count} items selected";
        }
        _suppressSelectionLoading = false;
    }

    private void LoadSelectedConstraint()
    {
        if (SelectedConstraint is null || !SelectedConstraint.IsDimensional)
        {
            HasSelectedDimensionalConstraint = false;
            return;
        }

        ConstraintDefinition? c = CurrentDocument.Constraints.FirstOrDefault(x => x.Id == SelectedConstraint.Id);
        if (c is null)
        {
            HasSelectedDimensionalConstraint = false;
            return;
        }

        HasSelectedDimensionalConstraint = true;
        DimExpression = c.Expression ?? string.Empty;
        DimIsDriving = c.IsDriving;
        DimUnitOverride = c.Format.DisplayUnitOverride switch
        {
            DisplayUnit.Millimeters => "mm",
            DisplayUnit.Centimeters => "cm",
            DisplayUnit.Meters => "m",
            DisplayUnit.Inches => "in",
            DisplayUnit.Feet => "ft",
            _ => "Inherit"
        };
        DimDecimalPlaces = c.Format.DecimalPlaces;
        DimSuppressTrailingZeros = c.Format.SuppressTrailingZeros;
        DimPrefix = c.Format.Prefix;
        DimSuffix = c.Format.Suffix;
        DimToleranceMode = c.Format.ToleranceMode;
        DimUpperTolMm = c.Format.UpperToleranceMm;
        DimLowerTolMm = c.Format.LowerToleranceMm;
        DimShowExpressionName = c.Format.ShowExpressionName;
    }

    private void LoadSelectedAnnotation()
    {
        HasSelectedTextOrLeader = false;
        HasSelectedTextNote = false;
        HasSelectedLeader = false;
        HasSelectedHatch = false;
        if (SelectedAnnotation is null) return;

        AnnotationEntity? ann = CurrentDocument.Annotations.FirstOrDefault(a => a.Id == SelectedAnnotation.Id);
        switch (ann)
        {
            case TextNote tn:
                HasSelectedTextOrLeader = true;
                HasSelectedTextNote = true;
                AnnText = tn.Text;
                AnnFontSizeMm = tn.FontSizeMm;
                AnnRotationDeg = tn.RotationDeg;
                AnnTextAlignment = tn.Alignment;
                AnnHasBorder = tn.HasBorder;
                break;
            case LeaderCallout lc:
                HasSelectedTextOrLeader = true;
                HasSelectedLeader = true;
                AnnText = lc.Text;
                AnnFontSizeMm = lc.FontSizeMm;
                AnnUseDotTerminator = lc.UseDotTerminator;
                break;
            case HatchRegion hr:
                HasSelectedHatch = true;
                AnnHatchPattern = hr.Pattern;
                AnnHatchScale = hr.Scale;
                AnnHatchAngleDeg = hr.AngleDeg;
                AnnHatchColorHex = hr.ColorHex;
                AnnHatchOpacity = hr.Opacity;
                break;
        }
    }

    private void LoadSelectedSheet()
    {
        if (SelectedSheet is null) return;
        PaperSheet? s = CurrentDocument.Sheets.FirstOrDefault(x => x.Id == SelectedSheet.Id);
        if (s is null) return;

        SheetName = s.Name;
        SheetSize = s.StandardSize;
        SheetOrientation = s.Orientation;
        SheetWidthMm = s.WidthMm;
        SheetHeightMm = s.HeightMm;
        SheetOriginX = s.OriginX;
        SheetOriginY = s.OriginY;
        SheetScaleNum = s.ScaleNumerator;
        SheetScaleDen = s.ScaleDenominator;
        SheetMarginMm = s.MarginMm;
        TbTitle = s.TitleBlock.Title;
        TbPartNumber = s.TitleBlock.PartNumber;
        TbRevision = s.TitleBlock.Revision;
        TbAuthor = s.TitleBlock.Author;
        TbDate = s.TitleBlock.Date;
        TbMaterial = s.TitleBlock.Material;
        TbUnits = s.TitleBlock.Units;
    }

    public void UpdateRenderOptions()
    {
        CurrentRenderOptions = new RenderOptions
        {
            Theme = IsDarkTheme ? RenderTheme.Dark : RenderTheme.Light,
            IsCamView = IsCamView,
            PrintLineweights = PrintLineweights,
            ShowGrid = ShowGrid,
            ShowConstraintBadges = !IsCamView && ShowConstraintBadges,
            ShowPoints = !IsCamView,
            SelectedEntityIds = new HashSet<Guid>(ActiveTab.SelectedEntityIds),
            HoveredEntityId = ActiveTab.ToolContext.HoveredEntityId,
            HighlightedEntityIds = new HashSet<Guid>(ActiveTab.HighlightedEntityIds)
        };
    }

    private void BuildCommandPalette()
    {
        _allPaletteEntries.Clear();
        _allPaletteEntries.AddRange([
            // Sketch Tools
            new("Select Tool", "Tools", "Esc", () => ActiveToolId = "select"),
            new("Point Tool", "Tools", "", () => ActiveToolId = "point"),
            new("Line Tool", "Tools", "L", () => ActiveToolId = "line"),
            new("Polyline Tool", "Tools", "", () => ActiveToolId = "polyline"),
            new("2-Point Rectangle", "Tools", "R", () => ActiveToolId = "rect2pt"),
            new("Center Rectangle", "Tools", "", () => ActiveToolId = "crect"),
            new("Center-Radius Circle", "Tools", "C", () => ActiveToolId = "circle"),
            new("3-Point Circle", "Tools", "", () => ActiveToolId = "circle3pt"),
            new("3-Point Arc", "Tools", "A", () => ActiveToolId = "arc3pt"),
            new("Center-Start-End Arc", "Tools", "", () => ActiveToolId = "carc"),
            new("Slot Tool", "Tools", "", () => ActiveToolId = "slot"),
            new("Regular Polygon Tool", "Tools", "", () => ActiveToolId = "polygon"),
            // Modify Tools
            new("Trim Tool", "Modify", "T", () => ActiveToolId = "trim"),
            new("Extend Tool", "Modify", "", () => ActiveToolId = "extend"),
            new("Fillet Tool", "Modify", "F", () => ActiveToolId = "fillet"),
            new("Chamfer Tool", "Modify", "", () => ActiveToolId = "chamfer"),
            new("Offset Tool", "Modify", "O", () => ActiveToolId = "offset"),
            new("Mirror Tool", "Modify", "", () => ActiveToolId = "mirror"),
            new("Linear Pattern", "Modify", "", ToggleLinearPattern),
            new("Circular Pattern", "Modify", "", ToggleCircularPattern),
            // Constraints & Dimensions
            new("Dimension Tool", "Dimensions", "D", () => ActiveToolId = "dimension"),
            new("Coincident Constraint", "Constraints", "", () => ApplyConstraint("Coincident")),
            new("Fix Constraint", "Constraints", "", () => ApplyConstraint("Fix")),
            new("Point On Line Constraint", "Constraints", "", () => ApplyConstraint("PointOnLine")),
            new("Point On Circle Constraint", "Constraints", "", () => ApplyConstraint("PointOnCircle")),
            new("Horizontal Constraint", "Constraints", "", () => ApplyConstraint("Horizontal")),
            new("Vertical Constraint", "Constraints", "", () => ApplyConstraint("Vertical")),
            new("Parallel Constraint", "Constraints", "", () => ApplyConstraint("Parallel")),
            new("Perpendicular Constraint", "Constraints", "", () => ApplyConstraint("Perpendicular")),
            new("Tangent Constraint", "Constraints", "", () => ApplyConstraint("Tangent")),
            new("Concentric Constraint", "Constraints", "", () => ApplyConstraint("Concentric")),
            new("Equal Constraint", "Constraints", "", () => ApplyConstraint("Equal")),
            new("Midpoint Constraint", "Constraints", "", () => ApplyConstraint("Midpoint")),
            new("Symmetric Constraint", "Constraints", "", () => ApplyConstraint("Symmetric")),
            // Annotations & Document
            new("Text Note Tool", "Annotations", "", () => ActiveToolId = "textnote"),
            new("Leader Callout Tool", "Annotations", "", () => ActiveToolId = "leader"),
            new("Add Center Mark", "Annotations", "", AddCenterMark),
            new("Add CenterLine", "Annotations", "", AddCenterLine),
            new("Add Hatch Region", "Annotations", "", AddHatch),
            new("Add Paper Sheet", "Sheets", "", AddSheet),
            new("Add Parameter", "Parameters", "", AddParameter),
            new("Add Layer", "Layers", "", AddLayer),
            new("Calibrate Reference Image", "Image", "", () => ActiveToolId = "calibrate_image"),
            // Mode & View
            new("Toggle Construction", "Mode", "X", () => IsConstructionMode = !IsConstructionMode),
            new("Design View", "View", "", () => IsCamView = false),
            new("Clean CAM View", "View", "", () => IsCamView = true),
            new("Zoom to Fit", "View", "Z", ZoomToFit),
            new("Toggle Dark / Light Theme", "View", "", () => IsDarkTheme = !IsDarkTheme),
            new("Toggle Print Lineweights", "View", "", () => PrintLineweights = !PrintLineweights),
            new("Highlight DOF Issues", "View", "", HighlightDofIssues),
            // File & Edit
            new("New Drawing Tab", "File", "Ctrl+N", NewTab),
            new("Export CAM DXF (Desktop)", "Export", "", () => ExportToDesktop("dxf")),
            new("Export CAM SVG (Desktop)", "Export", "", () => ExportToDesktop("svg")),
            new("Export Vector PDF (Desktop)", "Export", "", () => ExportToDesktop("pdf")),
            new("Undo", "Edit", "Ctrl+Z", Undo),
            new("Redo", "Edit", "Ctrl+Y", Redo),
            new("Select All", "Edit", "Ctrl+A", SelectAll),
            new("Delete Selection", "Edit", "Del", DeleteSelection)
        ]);
        FilterPalette();
    }

    private void FilterPalette()
    {
        FilteredPaletteEntries.Clear();
        string q = CommandPaletteQuery.Trim();
        foreach (CommandPaletteEntry entry in _allPaletteEntries)
        {
            if (string.IsNullOrEmpty(q) ||
                entry.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                entry.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredPaletteEntries.Add(entry);
            }
        }
    }

    private static CadDocument CreateSampleStarterDocument()
    {
        var doc = CadDocument.CreateDefault("Bracket.p2d");
        Guid geomLayer = doc.Layers[0].Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        doc.Parameters.Add(new ParameterDefinition { Name = "plate_w", Expression = "80 mm", Comment = "Overall width" });
        doc.Parameters.Add(new ParameterDefinition { Name = "hole_d", Expression = "plate_w / 8", Comment = "Center bore" });

        var p1 = new PointEntity { LayerId = geomLayer, X = 80, Y = 0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 80, Y = 40 };
        var p3 = new PointEntity { LayerId = geomLayer, X = 0, Y = 40 };
        var pHole = new PointEntity { LayerId = geomLayer, X = 40, Y = 20 };

        var l0 = new LineEntity { LayerId = geomLayer, StartPointId = origin.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = geomLayer, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = geomLayer, StartPointId = p3.Id, EndPointId = origin.Id };
        var cHole = new CircleEntity { LayerId = geomLayer, CenterPointId = pHole.Id, Radius = 5.0 };

        doc.Entities.AddRange([p1, p2, p3, pHole, l0, l1, l2, l3, cHole]);
        doc.Constraints.AddRange([
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { origin.Id, p1.Id }, Expression = "plate_w", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { p1.Id, p2.Id }, Expression = "plate_w / 2", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, pHole.Id }, Expression = "plate_w / 2", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, pHole.Id }, Expression = "plate_w / 4", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Diameter, EntityIds = { cHole.Id }, Expression = "hole_d", IsDriving = true }
        ]);
        return doc;
    }
}
