using CommunityToolkit.Mvvm.ComponentModel;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using ParaDraft.Tools;
using ParaDraft.Tools.Modify;

namespace ParaDraft.App.ViewModels;

public sealed partial class DocumentTabViewModel : ObservableObject
{
    public DocumentTabViewModel(
        CadDocument document,
        string? filePath = null,
        IConstraintSolver? solver = null,
        IFeatureGroupRegenerator? featureRegenerator = null)
    {
        Session = new DocumentSession(
            document,
            solver: solver,
            featureRegenerator: featureRegenerator ?? new FeatureGroupRegenerator());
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
    private bool _isActive;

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
    public HashSet<Guid> SelectedConstraintIds => ToolContext.SelectedConstraintIds;
    public HashSet<Guid> HighlightedEntityIds { get; } = [];
}
