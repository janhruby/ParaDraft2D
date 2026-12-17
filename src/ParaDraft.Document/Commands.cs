namespace ParaDraft.Document;

public sealed class AddEntitiesCommand(
    IReadOnlyList<SketchEntity> entities,
    string description = "Add Entities") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        foreach (SketchEntity entity in entities)
        {
            if (document.Entities.All(e => e.Id != entity.Id))
            {
                document.Entities.Add(entity);
            }
        }
    }

    public void Undo(CadDocument document)
    {
        var ids = entities.Select(e => e.Id).ToHashSet();
        document.Entities.RemoveAll(e => ids.Contains(e.Id));
    }
}

public sealed class RemoveEntitiesCommand(
    IReadOnlyList<Guid> entityIds,
    string description = "Remove Entities") : IUndoableCommand
{
    private readonly List<SketchEntity> _removedEntities = [];
    private readonly List<ConstraintDefinition> _removedConstraints = [];

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removedEntities.Clear();
        _removedConstraints.Clear();
        var ids = entityIds.ToHashSet();

        foreach (SketchEntity e in document.Entities)
        {
            if (ids.Contains(e.Id) && !(e is PointEntity pt && pt.IsOrigin))
            {
                _removedEntities.Add(e);
            }
        }
        var removedIds = _removedEntities.Select(e => e.Id).ToHashSet();
        document.Entities.RemoveAll(e => removedIds.Contains(e.Id));

        foreach (ConstraintDefinition c in document.Constraints)
        {
            if (c.EntityIds.Any(id => removedIds.Contains(id)))
            {
                _removedConstraints.Add(c);
            }
        }
        var removedConstraintIds = _removedConstraints.Select(c => c.Id).ToHashSet();
        document.Constraints.RemoveAll(c => removedConstraintIds.Contains(c.Id));
    }

    public void Undo(CadDocument document)
    {
        foreach (SketchEntity e in _removedEntities)
        {
            if (document.Entities.All(x => x.Id != e.Id))
            {
                document.Entities.Add(e);
            }
        }
        foreach (ConstraintDefinition c in _removedConstraints)
        {
            if (document.Constraints.All(x => x.Id != c.Id))
            {
                document.Constraints.Add(c);
            }
        }
    }
}

public sealed class MovePointsCommand(
    IReadOnlyDictionary<Guid, (double OldX, double OldY, double NewX, double NewY)> deltas,
    string description = "Move Points") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        foreach (var (id, delta) in deltas)
        {
            PointEntity? pt = document.GetPoint(id);
            if (pt is not null && !pt.IsOrigin)
            {
                pt.X = delta.NewX;
                pt.Y = delta.NewY;
            }
        }
    }

    public void Undo(CadDocument document)
    {
        foreach (var (id, delta) in deltas)
        {
            PointEntity? pt = document.GetPoint(id);
            if (pt is not null && !pt.IsOrigin)
            {
                pt.X = delta.OldX;
                pt.Y = delta.OldY;
            }
        }
    }
}

public sealed class UpdateCircleRadiusCommand(
    Guid entityId,
    double oldRadius,
    double newRadius,
    string description = "Update Radius") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document) => ApplyRadius(document, newRadius);
    public void Undo(CadDocument document) => ApplyRadius(document, oldRadius);

    private void ApplyRadius(CadDocument document, double radius)
    {
        SketchEntity? entity = document.GetEntity(entityId);
        if (entity is CircleEntity circle) circle.Radius = radius;
        else if (entity is ArcEntity arc) arc.Radius = radius;
    }
}

public sealed class AddConstraintCommand(
    ConstraintDefinition constraint,
    string description = "Add Constraint") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Constraints.All(c => c.Id != constraint.Id))
        {
            document.Constraints.Add(constraint);
        }
    }

    public void Undo(CadDocument document) =>
        document.Constraints.RemoveAll(c => c.Id == constraint.Id);
}

public sealed class RemoveConstraintCommand(
    Guid constraintId,
    string description = "Remove Constraint") : IUndoableCommand
{
    private ConstraintDefinition? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.Constraints.FirstOrDefault(c => c.Id == constraintId);
        if (_removed is not null)
        {
            document.Constraints.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Constraints.All(c => c.Id != _removed.Id))
        {
            document.Constraints.Add(_removed);
        }
    }
}

public sealed class UpdateConstraintCommand(
    Guid constraintId,
    string? newExpression,
    double newValue,
    bool newIsDriving,
    string description = "Update Constraint") : IUndoableCommand
{
    private string? _oldExpression;
    private double _oldValue;
    private bool _oldIsDriving;
    private bool _captured;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        ConstraintDefinition? c = document.Constraints.FirstOrDefault(x => x.Id == constraintId);
        if (c is null) return;
        if (!_captured)
        {
            _oldExpression = c.Expression;
            _oldValue = c.Value;
            _oldIsDriving = c.IsDriving;
            _captured = true;
        }
        c.Expression = newExpression;
        c.Value = newValue;
        c.IsDriving = newIsDriving;
    }

    public void Undo(CadDocument document)
    {
        ConstraintDefinition? c = document.Constraints.FirstOrDefault(x => x.Id == constraintId);
        if (c is null || !_captured) return;
        c.Expression = _oldExpression;
        c.Value = _oldValue;
        c.IsDriving = _oldIsDriving;
    }
}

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

public sealed class AddAnnotationCommand(
    AnnotationEntity annotation,
    string description = "Add Annotation") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Annotations.All(a => a.Id != annotation.Id))
        {
            document.Annotations.Add(annotation);
        }
    }

    public void Undo(CadDocument document) =>
        document.Annotations.RemoveAll(a => a.Id == annotation.Id);
}

public sealed class RemoveAnnotationCommand(
    Guid annotationId,
    string description = "Remove Annotation") : IUndoableCommand
{
    private AnnotationEntity? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (_removed is not null)
        {
            document.Annotations.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Annotations.All(a => a.Id != _removed.Id))
        {
            document.Annotations.Add(_removed);
        }
    }
}

public sealed class AddSheetCommand(
    PaperSheet sheet,
    string description = "Add Sheet") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Sheets.All(s => s.Id != sheet.Id))
        {
            document.Sheets.Add(sheet);
        }
    }

    public void Undo(CadDocument document) =>
        document.Sheets.RemoveAll(s => s.Id == sheet.Id);
}

public sealed class RemoveSheetCommand(
    Guid sheetId,
    string description = "Remove Sheet") : IUndoableCommand
{
    private PaperSheet? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.Sheets.FirstOrDefault(s => s.Id == sheetId);
        if (_removed is not null)
        {
            document.Sheets.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Sheets.All(s => s.Id != _removed.Id))
        {
            document.Sheets.Add(_removed);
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
