using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Services;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.IO;
using ParaDraft.Rendering;
using ParaDraft.Solver;

namespace ParaDraft.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IWorkspaceHost
{
    private readonly AppSettings _settings;
    private IFileDialogService _fileDialogs = NullFileDialogService.Instance;
    private IThemeService _themeService = AvaloniaThemeService.Instance;
    private IViewportController? _viewport;
    private bool _isRefreshing;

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

        ToolHud = new ToolHudViewModel(this);
        ParametersPanel = new ParametersPanelViewModel(this);
        LayersPanel = new LayersPanelViewModel(this);
        SheetsPanel = new SheetsPanelViewModel(this);
        ReferenceImagesPanel = new ReferenceImagesPanelViewModel(this);
        SelectionInspector = new SelectionInspectorViewModel(this, LayersPanel);
        ConstraintsInspector = new ConstraintsInspectorViewModel(this, ToolHud);
        AnnotationsInspector = new AnnotationsInspectorViewModel(this);
        CommandPalette = new CommandPaletteViewModel();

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

    public ParametersPanelViewModel ParametersPanel { get; }
    public LayersPanelViewModel LayersPanel { get; }
    public SheetsPanelViewModel SheetsPanel { get; }
    public ReferenceImagesPanelViewModel ReferenceImagesPanel { get; }
    public SelectionInspectorViewModel SelectionInspector { get; }
    public ConstraintsInspectorViewModel ConstraintsInspector { get; }
    public AnnotationsInspectorViewModel AnnotationsInspector { get; }
    public ToolHudViewModel ToolHud { get; }
    public CommandPaletteViewModel CommandPalette { get; }

    public ObservableCollection<DocumentTabViewModel> Tabs { get; } = [];
    public ObservableCollection<string> RecentFiles { get; } = [];
    public IReadOnlyList<DisplayUnit> AllUnits { get; } = Enum.GetValues<DisplayUnit>();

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
    [ObservableProperty] private bool _isQuickMenuOpen;
    [ObservableProperty] private RenderOptions _currentRenderOptions = new();
    [ObservableProperty] private string _statusMessage = "Ready";
    [ObservableProperty] private DisplayUnit _selectedUnit = DisplayUnit.Millimeters;
    [ObservableProperty] private double _gridMajorStepMm = 10.0;
    [ObservableProperty] private int _gridSubdivisions = 5;

    public CadDocument CurrentDocument => ActiveTab.Session.Document;
    public SolveResult? CurrentSolveResult => ActiveTab.Session.LastSolveResult;

    public void AttachServices(
        IFileDialogService fileDialogs,
        IThemeService themeService,
        IViewportController? viewportController)
    {
        _fileDialogs = fileDialogs ?? NullFileDialogService.Instance;
        _themeService = themeService ?? AvaloniaThemeService.Instance;
        _viewport = viewportController;
        ReferenceImagesPanel.AttachDialogService(_fileDialogs);
        _themeService.ApplyTheme(IsDarkTheme);
    }

    // ==================== IWorkspaceHost ====================

    void IWorkspaceHost.NotifyDocumentChanged(bool markDirty)
    {
        if (markDirty) ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        _viewport?.InvalidateViewport();
    }

    void IWorkspaceHost.SetStatus(string message) => StatusMessage = message;
    void IWorkspaceHost.SelectTool(string toolId) => ActiveToolId = toolId;
    void IWorkspaceHost.InvalidateViewport() => _viewport?.InvalidateViewport();
    void IWorkspaceHost.FocusViewport() => _viewport?.FocusViewport();
    void IWorkspaceHost.SyncHud() => ToolHud.SyncHudFromActiveTab();

    // ==================== PROPERTY HOOKS ====================

    private void AttachTabCallbacks(DocumentTabViewModel tab) =>
        tab.ToolContext.NotifyStatus ??= msg => StatusMessage = msg;

    partial void OnActiveTabChanged(DocumentTabViewModel value)
    {
        AttachTabCallbacks(value);
        value.Tools.Activate(ActiveToolId);
        value.ToolContext.IsConstructionMode = IsConstructionMode;
        ToolHud.SyncToolOptionsToContext();
        RefreshFromActiveTab();
        ToolHud.SyncHudFromActiveTab();
    }

    partial void OnActiveToolIdChanged(string value)
    {
        if (ActiveTab is null) return;
        ToolHud.SyncToolOptionsToContext();
        ActiveTab.Tools.Activate(value);
        ToolHud.UpdateToolFlagsAndHints();
        ToolHud.SyncHudFromActiveTab();
        if (!string.Equals(value, "select", StringComparison.OrdinalIgnoreCase))
        {
            _viewport?.FocusViewport();
        }
    }

    partial void OnIsConstructionModeChanged(bool value)
    {
        if (ActiveTab is not null) ActiveTab.ToolContext.IsConstructionMode = value;
    }

    partial void OnIsCamViewChanged(bool value) => UpdateRenderOptions();
    partial void OnShowGridChanged(bool value) => UpdateRenderOptions();
    partial void OnShowConstraintBadgesChanged(bool value) => UpdateRenderOptions();

    partial void OnIsDarkThemeChanged(bool value)
    {
        _settings.IsDarkTheme = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
        _themeService.ApplyTheme(value);
    }

    partial void OnPrintLineweightsChanged(bool value)
    {
        _settings.PrintLineweights = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
    }

    partial void OnSnapEnabledChanged(bool value)
    {
        if (_isRefreshing) return;
        _settings.SnapEnabled = value;
        if (ActiveTab is not null && CurrentDocument.Grid.SnapEnabled != value)
        {
            ActiveTab.Session.History.Execute(new UpdateDocumentSettingsCommand(null, null, null, value, "Toggle Snap"));
            ActiveTab.IsDirty = true;
        }
        AppSettingsService.Save(_settings);
    }

    partial void OnSelectedUnitChanged(DisplayUnit value)
    {
        if (_isRefreshing || ActiveTab is null) return;
        if (CurrentDocument.DefaultUnit != value)
        {
            ApplyDocumentSettings();
        }
    }

    // ==================== FILE & TAB COMMANDS ====================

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

    [RelayCommand]
    private async Task OpenAsync()
    {
        string? path = await _fileDialogs.OpenFileAsync("Open ParaDraft2D Document", "ParaDraft2D Drawing", ["*.p2d"]);
        if (!string.IsNullOrWhiteSpace(path))
        {
            OpenDocumentFromPath(path);
        }
    }

    [RelayCommand]
    private Task SaveAsync()
    {
        if (!string.IsNullOrWhiteSpace(ActiveTab.FilePath))
        {
            SaveActiveTabToPath(ActiveTab.FilePath);
            return Task.CompletedTask;
        }
        return SaveAsAsync();
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        string baseName = GetSuggestedBaseName();
        string? path = await _fileDialogs.SaveFileAsync(
            "Save ParaDraft2D Document", baseName, "p2d", "ParaDraft2D Drawing", ["*.p2d"]);
        if (!string.IsNullOrWhiteSpace(path))
        {
            SaveActiveTabToPath(path);
        }
    }

    [RelayCommand]
    private async Task ImportDxfAsync()
    {
        string? path = await _fileDialogs.OpenFileAsync("Import DXF", "DXF Files", ["*.dxf"]);
        if (!string.IsNullOrWhiteSpace(path)) ImportDxfFromPath(path);
    }

    [RelayCommand]
    private async Task ImportSvgAsync()
    {
        string? path = await _fileDialogs.OpenFileAsync("Import SVG", "SVG Files", ["*.svg"]);
        if (!string.IsNullOrWhiteSpace(path)) ImportSvgFromPath(path);
    }

    [RelayCommand]
    private async Task ExportAsync(string formatAndPreset)
    {
        string[] parts = formatAndPreset.Split('|');
        if (parts.Length != 2) return;

        string format = parts[0];
        string mode = parts[1];
        string? path = await _fileDialogs.SaveFileAsync(
            $"Export {format.ToUpperInvariant()}",
            GetSuggestedBaseName(),
            format,
            $"{format.ToUpperInvariant()} Files",
            [$"*.{format}"]);

        if (!string.IsNullOrWhiteSpace(path))
        {
            ExportPreset preset = mode == "full" ? ExportPreset.FullDrawing : ExportPreset.CamOnly;
            ExportToPath(format, path, preset, svgHairline: mode == "hairline");
        }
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

    public void OpenDocumentFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        CadDocument doc = P2dSerializer.LoadFromFile(filePath);
        var tab = new DocumentTabViewModel(doc, filePath) { Title = Path.GetFileName(filePath) };
        AttachTabCallbacks(tab);
        Tabs.Add(tab);
        ActiveTab = tab;
        AddRecentFile(filePath);
        _viewport?.ZoomToFit();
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
        _viewport?.ZoomToFit();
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
        _viewport?.ZoomToFit();
        StatusMessage = $"Imported SVG: {filePath}";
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
        var options = new ExportOptions(preset, dxfVersion, svgHairline, SheetName: sheetName);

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

    // ==================== SHELL & DOCUMENT COMMANDS ====================

    [RelayCommand] private void SetDesignView() => IsCamView = false;
    [RelayCommand] private void SetCamView() => IsCamView = true;
    [RelayCommand] private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;
    [RelayCommand] private void ToggleConstruction() => IsConstructionMode = !IsConstructionMode;
    [RelayCommand] private void SelectTool(string toolId) => ActiveToolId = toolId;
    [RelayCommand] private void ZoomToFit() => _viewport?.ZoomToFit();
    [RelayCommand] private void SyncHud() => ToolHud.SyncHudFromActiveTab();
    [RelayCommand] private void CommitViewportInteraction()
    {
        ToolHud.SyncHudFromActiveTab();
        RefreshFromActiveTab();
    }

    [RelayCommand]
    private void ToggleCommandPalette()
    {
        IsQuickMenuOpen = false;
        CommandPalette.Toggle();
    }

    [RelayCommand]
    private void ToggleQuickMenu()
    {
        CommandPalette.IsOpen = false;
        IsQuickMenuOpen = !IsQuickMenuOpen;
    }

    [RelayCommand]
    private void CloseQuickMenu() => IsQuickMenuOpen = false;

    [RelayCommand]
    private void SelectToolFromQuickMenu(string toolId)
    {
        ActiveToolId = toolId;
        IsQuickMenuOpen = false;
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
    private void SetDisplayUnit(DisplayUnit unit) => SelectedUnit = unit;

    [RelayCommand]
    private void ApplyDocumentSettings()
    {
        ActiveTab.Session.History.Execute(new UpdateDocumentSettingsCommand(
            SelectedUnit, GridMajorStepMm, GridSubdivisions, SnapEnabled, "Update Document Settings"));
        _settings.DefaultUnit = SelectedUnit;
        _settings.GridMajorStepMm = GridMajorStepMm;
        _settings.GridSubdivisions = GridSubdivisions;
        _settings.SnapEnabled = SnapEnabled;
        AppSettingsService.Save(_settings);
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
        _viewport?.InvalidateViewport();
        StatusMessage = $"Document settings updated ({UnitConverter.GetUnitSymbol(SelectedUnit)}, grid {GridMajorStepMm:F1} mm).";
    }

    [RelayCommand]
    private void HighlightDofIssues()
    {
        ActiveTab.HighlightedEntityIds.Clear();
        SolveResult? res = CurrentSolveResult;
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
            _viewport?.ZoomToEntities(ActiveTab.HighlightedEntityIds.ToList());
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

    [RelayCommand]
    public void UpdateCursor(Vec2 world)
    {
        CursorX = world.X;
        CursorY = world.Y;
        string sym = UnitConverter.GetUnitSymbol(CurrentDocument.DefaultUnit);
        CursorXText = $"X: {UnitConverter.FromMillimeters(world.X, CurrentDocument.DefaultUnit):F2} {sym}";
        CursorYText = $"Y: {UnitConverter.FromMillimeters(world.Y, CurrentDocument.DefaultUnit):F2} {sym}";
    }

    public void RefreshFromActiveTab()
    {
        _isRefreshing = true;
        CadDocument doc = ActiveTab.Session.Document;
        SolveResult? res = ActiveTab.Session.LastSolveResult;

        SelectedUnit = doc.DefaultUnit;
        GridMajorStepMm = doc.Grid.MajorStepMm;
        GridSubdivisions = doc.Grid.Subdivisions;
        SnapEnabled = doc.Grid.SnapEnabled;
        _isRefreshing = false;

        ParametersPanel.Refresh();
        LayersPanel.Refresh();
        ConstraintsInspector.Refresh();
        AnnotationsInspector.Refresh();
        SheetsPanel.Refresh();
        ReferenceImagesPanel.Refresh();
        SelectionInspector.Refresh();
        UpdateDofBadge(res);
        UpdateRenderOptions();

        OnPropertyChanged(nameof(CurrentDocument));
        OnPropertyChanged(nameof(CurrentSolveResult));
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

    private void UpdateDofBadge(SolveResult? res)
    {
        if (res is null)
        {
            DofStatusText = "DOF: --";
            DofStatusColor = "#94A3B8";
            return;
        }

        (DofStatusText, DofStatusColor) = res.Status switch
        {
            SolveStatus.FullyConstrained => ("DOF: Fully Constrained (0) ✓", "#22C55E"),
            SolveStatus.UnderConstrained => ($"DOF: Under Constrained ({res.DegreesOfFreedom})", "#60A5FA"),
            SolveStatus.OverConstrainedRedundant => ($"Redundant ({res.RedundantConstraintIds.Count}) | DOF: {res.DegreesOfFreedom}", "#F59E0B"),
            SolveStatus.Conflicting => ($"Conflicting ({res.ConflictingConstraintIds.Count})", "#EF4444"),
            _ => ($"{res.Status} ({res.DegreesOfFreedom})", "#F59E0B")
        };
    }

    private string GetSuggestedBaseName()
    {
        string baseName = Path.GetFileNameWithoutExtension(CurrentDocument.Name);
        return string.IsNullOrWhiteSpace(baseName) ? "drawing" : baseName;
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
        foreach (string r in _settings.RecentFiles) RecentFiles.Add(r);
        AppSettingsService.Save(_settings);
    }

    private void BuildCommandPalette()
    {
        CommandPalette.SetEntries([
            new("Select Tool", "Tools", "Esc", () => ActiveToolId = "select"),
            new("Point Tool", "Tools", "", () => ActiveToolId = "point"),
            new("Line Tool", "Tools", "L", () => ActiveToolId = "line"),
            new("Polyline Tool", "Tools", "", () => ActiveToolId = "polyline"),
            new("2-Point Rectangle", "Tools", "R", () => ActiveToolId = "rect2pt"),
            new("Center Rectangle", "Tools", "", () => ActiveToolId = "rectcenter"),
            new("Center-Radius Circle", "Tools", "C", () => ActiveToolId = "circle"),
            new("3-Point Circle", "Tools", "", () => ActiveToolId = "circle3pt"),
            new("3-Point Arc", "Tools", "A", () => ActiveToolId = "arc3pt"),
            new("Center-Start-End Arc", "Tools", "", () => ActiveToolId = "arccse"),
            new("Slot Tool", "Tools", "", () => ActiveToolId = "slot"),
            new("Regular Polygon Tool", "Tools", "", () => ActiveToolId = "polygon"),
            new("Trim Tool", "Modify", "T", () => ActiveToolId = "trim"),
            new("Extend Tool", "Modify", "", () => ActiveToolId = "extend"),
            new("Fillet Tool", "Modify", "F", () => ActiveToolId = "fillet"),
            new("Chamfer Tool", "Modify", "", () => ActiveToolId = "chamfer"),
            new("Offset Tool", "Modify", "O", () => ActiveToolId = "offset"),
            new("Mirror Tool", "Modify", "", () => ActiveToolId = "mirror"),
            new("Linear Pattern", "Modify", "", ToolHud.ToggleLinearPattern),
            new("Circular Pattern", "Modify", "", ToolHud.ToggleCircularPattern),
            new("Dimension Tool", "Dimensions", "D", () => ActiveToolId = "dimension"),
            new("Coincident Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Coincident")),
            new("Fix Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Fix")),
            new("Point On Line Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("PointOnLine")),
            new("Point On Circle Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("PointOnCircle")),
            new("Horizontal Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Horizontal")),
            new("Vertical Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Vertical")),
            new("Parallel Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Parallel")),
            new("Perpendicular Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Perpendicular")),
            new("Tangent Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Tangent")),
            new("Concentric Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Concentric")),
            new("Equal Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Equal")),
            new("Midpoint Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Midpoint")),
            new("Symmetric Constraint", "Constraints", "", () => ConstraintsInspector.ApplyConstraint("Symmetric")),
            new("Text Note Tool", "Annotations", "", () => ActiveToolId = "textnote"),
            new("Leader Callout Tool", "Annotations", "", () => ActiveToolId = "leader"),
            new("Add Center Mark", "Annotations", "", AnnotationsInspector.AddCenterMark),
            new("Add CenterLine", "Annotations", "", AnnotationsInspector.AddCenterLine),
            new("Add Hatch Region", "Annotations", "", AnnotationsInspector.AddHatch),
            new("Add Paper Sheet", "Sheets", "", () => SheetsPanel.AddSheetCommand.Execute(null)),
            new("Add Parameter", "Parameters", "", () => ParametersPanel.AddParameterCommand.Execute(null)),
            new("Add Layer", "Layers", "", () => LayersPanel.AddLayerCommand.Execute(null)),
            new("Calibrate Reference Image", "Image", "", () => ActiveToolId = "calibrate_image"),
            new("Toggle Construction", "Mode", "X", () => IsConstructionMode = !IsConstructionMode),
            new("Design View", "View", "", () => IsCamView = false),
            new("Clean CAM View", "View", "", () => IsCamView = true),
            new("Zoom to Fit", "View", "Z", ZoomToFit),
            new("Toggle Dark / Light Theme", "View", "", () => IsDarkTheme = !IsDarkTheme),
            new("Toggle Print Lineweights", "View", "", () => PrintLineweights = !PrintLineweights),
            new("Highlight DOF Issues", "View", "", HighlightDofIssues),
            new("New Drawing Tab", "File", "Ctrl+N", NewTab),
            new("Open .p2d...", "File", "Ctrl+O", () => _ = OpenAsync()),
            new("Save", "File", "Ctrl+S", () => _ = SaveAsync()),
            new("Save As...", "File", "Ctrl+Shift+S", () => _ = SaveAsAsync()),
            new("Export CAM DXF...", "Export", "", () => _ = ExportAsync("dxf|cam")),
            new("Export CAM SVG...", "Export", "", () => _ = ExportAsync("svg|cam")),
            new("Export Vector PDF...", "Export", "", () => _ = ExportAsync("pdf|full")),
            new("Undo", "Edit", "Ctrl+Z", Undo),
            new("Redo", "Edit", "Ctrl+Y", Redo),
            new("Select All", "Edit", "Ctrl+A", SelectAll),
            new("Delete Selection", "Edit", "Del", SelectionInspector.DeleteSelection)
        ]);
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
