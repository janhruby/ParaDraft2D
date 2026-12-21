using ParaDraft.Core;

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

public sealed class UpdateEntityPropertiesCommand(
    IReadOnlyList<Guid> entityIds,
    Guid? newLayerId,
    bool? newIsConstruction,
    string description = "Update Entities") : IUndoableCommand
{
    private readonly List<(Guid Id, Guid LayerId, bool IsConstruction)> _oldStates = [];
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (_oldStates.Count == 0)
        {
            foreach (Guid id in entityIds)
            {
                if (document.GetEntity(id) is { } e)
                {
                    _oldStates.Add((e.Id, e.LayerId, e.IsConstruction));
                }
            }
        }

        foreach (var (id, _, _) in _oldStates)
        {
            if (document.GetEntity(id) is not { } e) continue;
            if (newLayerId is { } lid) e.LayerId = lid;
            if (newIsConstruction is { } ic && e is not PointEntity) e.IsConstruction = ic;
        }
    }

    public void Undo(CadDocument document)
    {
        foreach (var (id, layerId, isConstruction) in _oldStates)
        {
            if (document.GetEntity(id) is not { } e) continue;
            e.LayerId = layerId;
            e.IsConstruction = isConstruction;
        }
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

public sealed class UpdateConstraintFormatCommand(
    Guid constraintId,
    Action<DimensionFormatSettings> applyNewFormat,
    string description = "Update Dimension Format") : IUndoableCommand
{
    private (DisplayUnit? Unit, int Decimals, bool Suppress, string Prefix, string Suffix,
        ToleranceMode TolMode, double Upper, double Lower, bool ShowExpr)? _old;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        ConstraintDefinition? c = document.Constraints.FirstOrDefault(x => x.Id == constraintId);
        if (c is null) return;
        DimensionFormatSettings f = c.Format;
        _old ??= (f.DisplayUnitOverride, f.DecimalPlaces, f.SuppressTrailingZeros, f.Prefix, f.Suffix,
            f.ToleranceMode, f.UpperToleranceMm, f.LowerToleranceMm, f.ShowExpressionName);
        applyNewFormat(f);
    }

    public void Undo(CadDocument document)
    {
        ConstraintDefinition? c = document.Constraints.FirstOrDefault(x => x.Id == constraintId);
        if (c is null || _old is not { } o) return;
        DimensionFormatSettings f = c.Format;
        f.DisplayUnitOverride = o.Unit;
        f.DecimalPlaces = o.Decimals;
        f.SuppressTrailingZeros = o.Suppress;
        f.Prefix = o.Prefix;
        f.Suffix = o.Suffix;
        f.ToleranceMode = o.TolMode;
        f.UpperToleranceMm = o.Upper;
        f.LowerToleranceMm = o.Lower;
        f.ShowExpressionName = o.ShowExpr;
    }
}
