using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Services;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.IO;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using ParaDraft.Tools;
using ParaDraft.Tools.Modify;

namespace ParaDraft.App.ViewModels;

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
    private string? _errorMessage;
}

public sealed partial class LayerItemViewModel : ObservableObject
{
    public Guid Id { get; init; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private bool _isVisible = true;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _isCamExportable = true;

    [ObservableProperty]
    private string _colorHex = "#E5E7EB";
}

public sealed record CommandPaletteEntry(string Title, string Category, string Shortcut, Action Execute);

public sealed partial class DocumentTabViewModel : ObservableObject
{
    public DocumentTabViewModel(CadDocument document)
    {
        Session = new DocumentSession(document, featureRegenerator: new FeatureGroupRegenerator());
        _title = document.Name;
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
    [ObservableProperty]
    private DocumentTabViewModel _activeTab = null!;

    [ObservableProperty]
    private bool _isCamView;

    [ObservableProperty]
    private bool _isDarkTheme = true;

    [ObservableProperty]
    private bool _printLineweights;

    [ObservableProperty]
    private bool _snapEnabled = true;

    [ObservableProperty]
    private string _activeToolId = "select";

    [ObservableProperty]
    private bool _isConstructionMode;

    [ObservableProperty]
    private double _cursorX;

    [ObservableProperty]
    private double _cursorY;

    [ObservableProperty]
    private string _dofStatusText = "DOF: Fully Constrained (0)";

    [ObservableProperty]
    private string _dofStatusColor = "#22C55E";

    [ObservableProperty]
    private string _selectionSummary = "No selection";

    [ObservableProperty]
    private bool _isCommandPaletteOpen;

    [ObservableProperty]
    private bool _isQuickMenuOpen;

    [ObservableProperty]
    private string _commandPaletteQuery = string.Empty;

    [ObservableProperty]
    private RenderOptions _currentRenderOptions = new();

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    private readonly List<CommandPaletteEntry> _allPaletteEntries = [];
    private readonly AppSettings _settings;

    public MainWindowViewModel()
    {
        _settings = AppSettingsService.Load();
        _isDarkTheme = _settings.IsDarkTheme;
        _snapEnabled = _settings.SnapEnabled;
        _printLineweights = _settings.PrintLineweights;

        var initialDoc = CreateSampleStarterDocument();
        initialDoc.DefaultUnit = _settings.DefaultUnit;
        initialDoc.Grid.MajorStepMm = _settings.GridMajorStepMm;
        initialDoc.Grid.Subdivisions = _settings.GridSubdivisions;
        initialDoc.Grid.SnapEnabled = _settings.SnapEnabled;

        BuildCommandPalette();

        var tab = new DocumentTabViewModel(initialDoc);
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    public ObservableCollection<DocumentTabViewModel> Tabs { get; } = [];
    public ObservableCollection<ParameterItemViewModel> Parameters { get; } = [];
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];
    public ObservableCollection<PaperSheet> Sheets { get; } = [];
    public ObservableCollection<string> ActiveConstraints { get; } = [];
    public ObservableCollection<CommandPaletteEntry> FilteredPaletteEntries { get; } = [];

    public CadDocument CurrentDocument => ActiveTab.Session.Document;
    public SolveResult? CurrentSolveResult => ActiveTab.Session.LastSolveResult;

    partial void OnActiveTabChanged(DocumentTabViewModel value)
    {
        value.Tools.Activate(ActiveToolId);
        value.ToolContext.IsConstructionMode = IsConstructionMode;
        RefreshFromActiveTab();
    }

    partial void OnActiveToolIdChanged(string value) => ActiveTab?.Tools.Activate(value);

    partial void OnIsConstructionModeChanged(bool value)
    {
        if (ActiveTab is not null)
        {
            ActiveTab.ToolContext.IsConstructionMode = value;
        }
    }

    partial void OnIsCamViewChanged(bool value) => UpdateRenderOptions();

    partial void OnIsDarkThemeChanged(bool value)
    {
        _settings.IsDarkTheme = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
    }

    partial void OnPrintLineweightsChanged(bool value)
    {
        _settings.PrintLineweights = value;
        AppSettingsService.Save(_settings);
        UpdateRenderOptions();
    }

    partial void OnSnapEnabledChanged(bool value)
    {
        _settings.SnapEnabled = value;
        if (ActiveTab is not null)
        {
            ActiveTab.Session.Document.Grid.SnapEnabled = value;
        }
        AppSettingsService.Save(_settings);
    }

    partial void OnCommandPaletteQueryChanged(string value) => FilterPalette();

    [RelayCommand]
    private void NewTab()
    {
        var doc = CadDocument.CreateDefault($"Drawing {Tabs.Count + 1}");
        var tab = new DocumentTabViewModel(doc);
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    [RelayCommand]
    private void SelectTab(DocumentTabViewModel tab) => ActiveTab = tab;

    [RelayCommand]
    private void SetDesignView() => IsCamView = false;

    [RelayCommand]
    private void SetCamView() => IsCamView = true;

    [RelayCommand]
    private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;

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
    private void ExportToDesktop(string format)
    {
        string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.GetTempPath();
        string baseName = Path.GetFileNameWithoutExtension(CurrentDocument.Name);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "drawing";
        string outPath = Path.Combine(dir, $"{baseName}.{format}");

        var options = new ExportOptions(Preset: IsCamView ? ExportPreset.CamOnly : ExportPreset.FullDrawing);
        switch (format.ToLowerInvariant())
        {
            case "dxf":
                DxfExporter.ExportToFile(CurrentDocument, outPath, options);
                break;
            case "svg":
                SvgExporter.ExportToFile(CurrentDocument, outPath, options, CurrentSolveResult);
                break;
            case "pdf":
                PdfExporter.ExportToFile(CurrentDocument, outPath, options, CurrentSolveResult);
                break;
        }
        StatusMessage = $"Exported {outPath}";
    }

    [RelayCommand]
    private void ExecutePaletteEntry(CommandPaletteEntry? entry)
    {
        if (entry is null) return;
        IsCommandPaletteOpen = false;
        entry.Execute();
    }

    [RelayCommand]
    private void SelectTool(string toolId) => ActiveToolId = toolId;

    [RelayCommand]
    private void ToggleConstruction() => IsConstructionMode = !IsConstructionMode;

    [RelayCommand]
    private void Undo()
    {
        if (ActiveTab.Session.History.Undo())
        {
            ActiveTab.IsDirty = true;
            RefreshFromActiveTab();
        }
    }

    [RelayCommand]
    private void Redo()
    {
        if (ActiveTab.Session.History.Redo())
        {
            ActiveTab.IsDirty = true;
            RefreshFromActiveTab();
        }
    }

    [RelayCommand]
    private void AddSampleParameter()
    {
        var param = new ParameterDefinition
        {
            Name = $"param_{CurrentDocument.Parameters.Count + 1}",
            Expression = "25 mm",
            Comment = "User parameter"
        };
        ActiveTab.Session.History.Execute(new AddParameterCommand(param));
        ActiveTab.IsDirty = true;
        RefreshFromActiveTab();
    }

    [RelayCommand]
    private void HighlightDofIssues()
    {
        ActiveTab.HighlightedEntityIds.Clear();
        SolveResult? res = ActiveTab.Session.LastSolveResult;
        if (res is null) return;

        bool hasConflicts = res.ConflictingConstraintIds.Count > 0;
        foreach (var (id, state) in res.EntityStates)
        {
            if (hasConflicts && state == EntityConstraintState.Conflicting)
            {
                ActiveTab.HighlightedEntityIds.Add(id);
            }
            else if (!hasConflicts && state == EntityConstraintState.UnderConstrained)
            {
                ActiveTab.HighlightedEntityIds.Add(id);
            }
        }
        UpdateRenderOptions();
    }

    public void UpdateCursor(Vec2 world)
    {
        CursorX = world.X;
        CursorY = world.Y;
    }

    public void RefreshFromActiveTab()
    {
        CadDocument doc = ActiveTab.Session.Document;
        SolveResult? res = ActiveTab.Session.LastSolveResult;

        Parameters.Clear();
        foreach (ParameterDefinition p in doc.Parameters)
        {
            ActiveTab.Session.ParameterDiagnostics.TryGetValue(p.Id, out var diag);
            Parameters.Add(new ParameterItemViewModel
            {
                Id = p.Id,
                Name = p.Name,
                Expression = p.Expression,
                EvaluatedMm = p.EvaluatedMm,
                ErrorMessage = diag is { IsSuccess: false } ? diag.ErrorMessage : null
            });
        }

        Layers.Clear();
        foreach (Layer l in doc.Layers)
        {
            Layers.Add(new LayerItemViewModel
            {
                Id = l.Id,
                Name = l.Name,
                IsVisible = l.IsVisible,
                IsLocked = l.IsLocked,
                IsCamExportable = l.IsCamExportable,
                ColorHex = l.ColorHex
            });
        }

        Sheets.Clear();
        foreach (PaperSheet s in doc.Sheets)
        {
            Sheets.Add(s);
        }

        ActiveConstraints.Clear();
        foreach (ConstraintDefinition c in doc.Constraints)
        {
            string detail = c.IsDimensional
                ? $"{c.Kind}: {c.Expression ?? c.Value.ToString("F2")}"
                : c.Kind.ToString();
            ActiveConstraints.Add(detail);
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

        SelectionSummary = ActiveTab.SelectedEntityIds.Count == 0
            ? "No selection"
            : $"{ActiveTab.SelectedEntityIds.Count} item(s) selected";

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
            ShowGrid = true,
            ShowConstraintBadges = !IsCamView,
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
            new("Select Tool", "Tools", "Esc", () => ActiveToolId = "select"),
            new("Line Tool", "Tools", "L", () => ActiveToolId = "line"),
            new("2-Point Rectangle", "Tools", "R", () => ActiveToolId = "rect2pt"),
            new("Center-Radius Circle", "Tools", "C", () => ActiveToolId = "circle"),
            new("3-Point Arc", "Tools", "A", () => ActiveToolId = "arc3pt"),
            new("Slot Tool", "Tools", "", () => ActiveToolId = "slot"),
            new("Toggle Construction", "Mode", "X", () => IsConstructionMode = !IsConstructionMode),
            new("Design View", "View", "", () => IsCamView = false),
            new("Clean CAM View", "View", "", () => IsCamView = true),
            new("Toggle Dark / Light Theme", "View", "", () => IsDarkTheme = !IsDarkTheme),
            new("Toggle Print Lineweights", "View", "", () => PrintLineweights = !PrintLineweights),
            new("Export CAM DXF", "Export", "", () => ExportToDesktop("dxf")),
            new("Export CAM SVG", "Export", "", () => ExportToDesktop("svg")),
            new("Export Vector PDF", "Export", "", () => ExportToDesktop("pdf")),
            new("New Drawing Tab", "File", "Ctrl+N", NewTab),
            new("Undo", "Edit", "Ctrl+Z", Undo),
            new("Redo", "Edit", "Ctrl+Y", Redo)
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
