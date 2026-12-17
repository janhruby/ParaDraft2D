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

public sealed class UpdateAnnotationCommand(
    Guid annotationId,
    Action<AnnotationEntity> applyNewState,
    string description = "Update Annotation") : IUndoableCommand
{
    private object? _snapshot;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        AnnotationEntity? ann = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (ann is null) return;
        _snapshot ??= Capture(ann);
        applyNewState(ann);
    }

    public void Undo(CadDocument document)
    {
        AnnotationEntity? ann = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (ann is null || _snapshot is null) return;
        Restore(ann, _snapshot);
    }

    private static object Capture(AnnotationEntity ann) => ann switch
    {
        TextNote tn => (tn.LayerId, tn.X, tn.Y, tn.Text, tn.FontSizeMm, tn.RotationDeg, tn.Alignment, tn.HasBorder),
        LeaderCallout lc => (lc.LayerId, lc.Text, lc.FontSizeMm, lc.UseDotTerminator, lc.Points.ToList()),
        CenterMark cm => (cm.LayerId, cm.GapMm, cm.ExtensionMm, cm.ShowExtensionLines),
        CenterLine cl => (cl.LayerId, cl.ExtensionMm),
        HatchRegion hr => (hr.LayerId, hr.Pattern, hr.Scale, hr.AngleDeg, hr.ColorHex, hr.Opacity),
        _ => ann.LayerId
    };

    private static void Restore(AnnotationEntity ann, object snap)
    {
        switch (ann)
        {
            case TextNote tn when snap is (Guid lid, double x, double y, string text, double fs, double rot, TextAlignment align, bool border):
                tn.LayerId = lid; tn.X = x; tn.Y = y; tn.Text = text;
                tn.FontSizeMm = fs; tn.RotationDeg = rot; tn.Alignment = align; tn.HasBorder = border;
                break;
            case LeaderCallout lc when snap is (Guid lid, string text, double fs, bool dot, List<(double X, double Y)> pts):
                lc.LayerId = lid; lc.Text = text; lc.FontSizeMm = fs; lc.UseDotTerminator = dot;
                lc.Points.Clear(); lc.Points.AddRange(pts);
                break;
            case CenterMark cm when snap is (Guid lid, double gap, double ext, bool showExt):
                cm.LayerId = lid; cm.GapMm = gap; cm.ExtensionMm = ext; cm.ShowExtensionLines = showExt;
                break;
            case CenterLine cl when snap is (Guid lid, double ext):
                cl.LayerId = lid; cl.ExtensionMm = ext;
                break;
            case HatchRegion hr when snap is (Guid lid, HatchPattern pat, double scale, double ang, string col, double op):
                hr.LayerId = lid; hr.Pattern = pat; hr.Scale = scale; hr.AngleDeg = ang; hr.ColorHex = col; hr.Opacity = op;
                break;
        }
    }
}

public sealed class UpdateSheetCommand(
    Guid sheetId,
    Action<PaperSheet> applyNewState,
    string description = "Update Sheet") : IUndoableCommand
{
    private (string Name, PaperStandardSize Size, SheetOrientation Orient, double W, double H,
        double OX, double OY, int SN, int SD, double Margin,
        string TbTitle, string TbPn, string TbRev, string TbAuth, string TbDate, string TbMat, string TbUnits)? _old;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        PaperSheet? s = document.Sheets.FirstOrDefault(x => x.Id == sheetId);
        if (s is null) return;
        _old ??= (s.Name, s.StandardSize, s.Orientation, s.WidthMm, s.HeightMm, s.OriginX, s.OriginY,
            s.ScaleNumerator, s.ScaleDenominator, s.MarginMm,
            s.TitleBlock.Title, s.TitleBlock.PartNumber, s.TitleBlock.Revision,
            s.TitleBlock.Author, s.TitleBlock.Date, s.TitleBlock.Material, s.TitleBlock.Units);
        applyNewState(s);
    }

    public void Undo(CadDocument document)
    {
        PaperSheet? s = document.Sheets.FirstOrDefault(x => x.Id == sheetId);
        if (s is null || _old is not { } o) return;
        s.Name = o.Name; s.StandardSize = o.Size; s.Orientation = o.Orient;
        s.WidthMm = o.W; s.HeightMm = o.H; s.OriginX = o.OX; s.OriginY = o.OY;
        s.ScaleNumerator = o.SN; s.ScaleDenominator = o.SD; s.MarginMm = o.Margin;
        s.TitleBlock.Title = o.TbTitle; s.TitleBlock.PartNumber = o.TbPn;
        s.TitleBlock.Revision = o.TbRev; s.TitleBlock.Author = o.TbAuth;
        s.TitleBlock.Date = o.TbDate; s.TitleBlock.Material = o.TbMat;
        s.TitleBlock.Units = o.TbUnits;
    }
}

public sealed class AddReferenceImageCommand(
    ReferenceImage image,
    string description = "Add Reference Image") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.ReferenceImages.All(r => r.Id != image.Id))
        {
            document.ReferenceImages.Add(image);
        }
    }

    public void Undo(CadDocument document) =>
        document.ReferenceImages.RemoveAll(r => r.Id == image.Id);
}

public sealed class RemoveReferenceImageCommand(
    Guid imageId,
    string description = "Remove Reference Image") : IUndoableCommand
{
    private ReferenceImage? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (_removed is not null)
        {
            document.ReferenceImages.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.ReferenceImages.All(r => r.Id != _removed.Id))
        {
            document.ReferenceImages.Add(_removed);
        }
    }
}

public sealed class UpdateReferenceImageCommand(
    Guid imageId,
    Action<ReferenceImage> applyNewState,
    string description = "Update Reference Image") : IUndoableCommand
{
    private (Guid LayerId, double OX, double OY, double W, double H, double Rot, double Opacity, bool IsLocked)? _old;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        ReferenceImage? img = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (img is null) return;
        _old ??= (img.LayerId, img.OriginX, img.OriginY, img.WidthMm, img.HeightMm, img.RotationDeg, img.Opacity, img.IsLocked);
        applyNewState(img);
    }

    public void Undo(CadDocument document)
    {
        ReferenceImage? img = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (img is null || _old is not { } o) return;
        img.LayerId = o.LayerId; img.OriginX = o.OX; img.OriginY = o.OY;
        img.WidthMm = o.W; img.HeightMm = o.H; img.RotationDeg = o.Rot;
        img.Opacity = o.Opacity; img.IsLocked = o.IsLocked;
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
