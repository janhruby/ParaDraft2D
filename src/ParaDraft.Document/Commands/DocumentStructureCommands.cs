using ParaDraft.Core;

namespace ParaDraft.Document;

public sealed class AddParameterCommand(
    ParameterDefinition parameter,
    string description = "Add Parameter") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Parameters.All(p => p.Id != parameter.Id))
        {
            document.Parameters.Add(parameter);
        }
    }

    public void Undo(CadDocument document) =>
        document.Parameters.RemoveAll(p => p.Id == parameter.Id);
}

public sealed class UpdateParameterCommand(
    Guid parameterId,
    string newName,
    string newExpression,
    string newComment,
    string description = "Update Parameter") : IUndoableCommand
{
    private string _oldName = string.Empty;
    private string _oldExpression = string.Empty;
    private string _oldComment = string.Empty;
    private bool _captured;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        ParameterDefinition? p = document.GetParameter(parameterId);
        if (p is null) return;
        if (!_captured)
        {
            _oldName = p.Name;
            _oldExpression = p.Expression;
            _oldComment = p.Comment;
            _captured = true;
        }
        p.Name = newName;
        p.Expression = newExpression;
        p.Comment = newComment;
    }

    public void Undo(CadDocument document)
    {
        ParameterDefinition? p = document.GetParameter(parameterId);
        if (p is null || !_captured) return;
        p.Name = _oldName;
        p.Expression = _oldExpression;
        p.Comment = _oldComment;
    }
}

public sealed class RemoveParameterCommand(
    Guid parameterId,
    string description = "Remove Parameter") : IUndoableCommand
{
    private ParameterDefinition? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.GetParameter(parameterId);
        if (_removed is not null)
        {
            document.Parameters.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Parameters.All(p => p.Id != _removed.Id))
        {
            document.Parameters.Add(_removed);
        }
    }
}

public sealed class AddLayerCommand(
    Layer layer,
    string description = "Add Layer") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Layers.All(l => l.Id != layer.Id))
        {
            document.Layers.Add(layer);
        }
    }

    public void Undo(CadDocument document) =>
        document.Layers.RemoveAll(l => l.Id == layer.Id);
}

public sealed class UpdateLayerCommand(
    Guid layerId,
    Action<Layer> applyNewState,
    string description = "Update Layer") : IUndoableCommand
{
    private (string Name, bool Vis, bool Lock, bool Print, bool Cam, string Color, double Width)? _old;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        Layer? layer = document.GetLayer(layerId);
        if (layer is null) return;
        _old ??= (layer.Name, layer.IsVisible, layer.IsLocked, layer.IsPrintable, layer.IsCamExportable, layer.ColorHex, layer.LineWidthMm);
        applyNewState(layer);
    }

    public void Undo(CadDocument document)
    {
        Layer? layer = document.GetLayer(layerId);
        if (layer is null || _old is not { } o) return;
        layer.Name = o.Name;
        layer.IsVisible = o.Vis;
        layer.IsLocked = o.Lock;
        layer.IsPrintable = o.Print;
        layer.IsCamExportable = o.Cam;
        layer.ColorHex = o.Color;
        layer.LineWidthMm = o.Width;
    }
}

public sealed class RemoveLayerCommand(
    Guid layerId,
    string description = "Remove Layer") : IUndoableCommand
{
    private Layer? _removed;
    private int _removedIndex;
    private readonly List<Guid> _reassignedEntities = [];
    private readonly List<Guid> _reassignedAnnotations = [];
    private readonly List<Guid> _reassignedImages = [];

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Layers.Count <= 1) return;
        _removedIndex = document.Layers.FindIndex(l => l.Id == layerId);
        if (_removedIndex < 0) return;
        _removed = document.Layers[_removedIndex];
        Layer fallback = document.Layers.First(l => l.Id != layerId);

        _reassignedEntities.Clear();
        foreach (SketchEntity e in document.Entities)
        {
            if (e.LayerId == layerId) { e.LayerId = fallback.Id; _reassignedEntities.Add(e.Id); }
        }
        _reassignedAnnotations.Clear();
        foreach (AnnotationEntity a in document.Annotations)
        {
            if (a.LayerId == layerId) { a.LayerId = fallback.Id; _reassignedAnnotations.Add(a.Id); }
        }
        _reassignedImages.Clear();
        foreach (ReferenceImage r in document.ReferenceImages)
        {
            if (r.LayerId == layerId) { r.LayerId = fallback.Id; _reassignedImages.Add(r.Id); }
        }

        document.Layers.RemoveAt(_removedIndex);
    }

    public void Undo(CadDocument document)
    {
        if (_removed is null) return;
        int idx = Math.Clamp(_removedIndex, 0, document.Layers.Count);
        document.Layers.Insert(idx, _removed);

        foreach (Guid id in _reassignedEntities)
        {
            if (document.GetEntity(id) is { } e) e.LayerId = _removed.Id;
        }
        foreach (Guid id in _reassignedAnnotations)
        {
            AnnotationEntity? a = document.Annotations.FirstOrDefault(x => x.Id == id);
            if (a is not null) a.LayerId = _removed.Id;
        }
        foreach (Guid id in _reassignedImages)
        {
            ReferenceImage? r = document.ReferenceImages.FirstOrDefault(x => x.Id == id);
            if (r is not null) r.LayerId = _removed.Id;
        }
    }
}

public sealed class AddFeatureGroupCommand(
    FeatureGroup group,
    string description = "Add Feature Group") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.FeatureGroups.All(g => g.Id != group.Id))
        {
            document.FeatureGroups.Add(group);
        }
    }

    public void Undo(CadDocument document) =>
        document.FeatureGroups.RemoveAll(g => g.Id == group.Id);
}

public sealed class RemoveFeatureGroupCommand(
    Guid groupId,
    string description = "Remove Feature Group") : IUndoableCommand
{
    private FeatureGroup? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.FeatureGroups.FirstOrDefault(g => g.Id == groupId);
        if (_removed is not null)
        {
            document.FeatureGroups.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.FeatureGroups.All(g => g.Id != _removed.Id))
        {
            document.FeatureGroups.Add(_removed);
        }
    }
}

public sealed class UpdateDocumentSettingsCommand(
    DisplayUnit? newDefaultUnit,
    double? newGridMajorStepMm,
    int? newGridSubdivisions,
    bool? newGridSnapEnabled,
    string description = "Update Document Settings") : IUndoableCommand
{
    private (DisplayUnit Unit, double Major, int Sub, bool Snap)? _old;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _old ??= (document.DefaultUnit, document.Grid.MajorStepMm, document.Grid.Subdivisions, document.Grid.SnapEnabled);
        if (newDefaultUnit is { } u) document.DefaultUnit = u;
        if (newGridMajorStepMm is { } m && m > 0.01) document.Grid.MajorStepMm = m;
        if (newGridSubdivisions is { } s && s >= 1) document.Grid.Subdivisions = s;
        if (newGridSnapEnabled is { } sn) document.Grid.SnapEnabled = sn;
    }

    public void Undo(CadDocument document)
    {
        if (_old is not { } o) return;
        document.DefaultUnit = o.Unit;
        document.Grid.MajorStepMm = o.Major;
        document.Grid.Subdivisions = o.Sub;
        document.Grid.SnapEnabled = o.Snap;
    }
}
