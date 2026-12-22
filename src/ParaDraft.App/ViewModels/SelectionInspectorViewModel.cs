using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

public sealed partial class SelectionInspectorViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;
    private bool _suppressSelectionLoading;

    internal SelectionInspectorViewModel(IDocumentWorkspaceHost host, LayersPanelViewModel layersPanel)
    {
        _host = host;
        LayersPanel = layersPanel;
    }

    public LayersPanelViewModel LayersPanel { get; }

    [ObservableProperty] private string _selectionSummary = "No selection";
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

    partial void OnSelectedRadiusChanged(double value)
    {
        if (_suppressSelectionLoading) return;
        _suppressSelectionLoading = true;
        SelectedDiameter = value * 2.0;
        _suppressSelectionLoading = false;
    }

    partial void OnSelectedDiameterChanged(double value)
    {
        if (_suppressSelectionLoading) return;
        _suppressSelectionLoading = true;
        SelectedRadius = value * 0.5;
        _suppressSelectionLoading = false;
    }

    public void Refresh()
    {
        _suppressSelectionLoading = true;
        CadDocument doc = _host.CurrentDocument;
        int count = _host.ActiveTab.SelectedEntityIds.Count;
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

        SketchEntity? first = doc.GetEntity(_host.ActiveTab.SelectedEntityIds.First());
        if (first is not null)
        {
            SelectedEntityLayer = LayersPanel.Layers.FirstOrDefault(l => l.Id == first.LayerId);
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

    [RelayCommand]
    private void ApplySelectionProperties()
    {
        if (!HasAnySelection) return;
        var ids = _host.ActiveTab.SelectedEntityIds.ToList();

        _host.ActiveTab.Session.History.BeginTransaction("Update Selection Properties");
        _host.ActiveTab.Session.History.Execute(new UpdateEntityPropertiesCommand(
            ids,
            SelectedEntityLayer?.Id,
            SelectedEntityIsConstruction));

        if (ids.Count == 1)
        {
            SketchEntity? single = _host.CurrentDocument.GetEntity(ids[0]);
            if (single is PointEntity pt && !pt.IsOrigin)
            {
                if (Math.Abs(pt.X - SelectedPointX) > 1e-9 || Math.Abs(pt.Y - SelectedPointY) > 1e-9)
                {
                    _host.ActiveTab.Session.History.Execute(new MovePointsCommand(
                        new Dictionary<Guid, (double, double, double, double)>
                        {
                            [pt.Id] = (pt.X, pt.Y, SelectedPointX, SelectedPointY)
                        },
                        "Move Point"));
                }
            }
            else if (single is CircleEntity c && SelectedRadius > Tolerances.GeoEps)
            {
                _host.ActiveTab.Session.History.Execute(new UpdateCircleRadiusCommand(c.Id, c.Radius, SelectedRadius));
            }
            else if (single is ArcEntity a && SelectedRadius > Tolerances.GeoEps)
            {
                _host.ActiveTab.Session.History.Execute(new UpdateCircleRadiusCommand(a.Id, a.Radius, SelectedRadius));
            }
        }

        _host.ActiveTab.Session.History.Commit();
        _host.NotifyDocumentChanged();
        _host.SetStatus("Updated selection properties.");
    }

    [RelayCommand]
    public void DeleteSelection()
    {
        if (_host.ActiveTab.SelectedEntityIds.Count == 0) return;
        var ids = _host.ActiveTab.SelectedEntityIds.ToList();
        _host.ActiveTab.Session.History.Execute(new RemoveEntitiesCommand(ids, "Delete Selection"));
        _host.ActiveTab.SelectedEntityIds.Clear();
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Deleted {ids.Count} entity(s).");
    }
}
