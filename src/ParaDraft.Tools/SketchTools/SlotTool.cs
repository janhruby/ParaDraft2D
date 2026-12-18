using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class SlotTool : ITool
{
    private int _step;
    private Vec2 _c1;
    private Vec2 _c2;
    private SnapResult? _c1Snap;
    private SnapResult? _c2Snap;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "slot";
    public string DisplayName => "Center-to-Center Slot";

    public void OnActivate(ToolContext ctx) => Reset(ctx);
    public void OnDeactivate(ToolContext ctx) => Reset(ctx);

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        if (_step == 0)
        {
            _c1Snap = _currentSnap;
            _c1 = _currentSnap.Position;
            _step = 1;
        }
        else if (_step == 1)
        {
            if (_currentSnap.Position.DistanceTo(_c1) <= Tolerances.GeoEps) return;
            _c2Snap = _currentSnap;
            _c2 = _currentSnap.Position;
            _step = 2;
        }
        else if (_step == 2)
        {
            double radius = Geometry2D.DistancePointToSegment(_currentSnap.Position, _c1, _c2);
            if (radius > Tolerances.GeoEps)
            {
                CommitSlot(ctx, radius);
            }
        }
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (_step == 2)
        {
            _step = 1;
            _c2Snap = null;
            ctx.Invalidate();
            return true;
        }

        if (_step == 1)
        {
            Reset(ctx);
            ctx.Invalidate();
            return true;
        }

        return false;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_step == 1)
        {
            overlay.DrawPreviewLine(_c1, _currentSnap.Position, true);
        }
        else if (_step == 2)
        {
            double r = Geometry2D.DistancePointToSegment(_currentSnap.Position, _c1, _c2);
            if (r > Tolerances.GeoEps)
            {
                Vec2 dir = (_c2 - _c1).Normalized();
                Vec2 n = dir.Perpendicular() * r;
                overlay.DrawPreviewLine(_c1, _c2, true);
                overlay.DrawPreviewLine(_c1 + n, _c2 + n, ctx.IsConstructionMode);
                overlay.DrawPreviewLine(_c2 - n, _c1 - n, ctx.IsConstructionMode);
                overlay.DrawPreviewArc(_c1, r, _c1 + n, _c1 - n, true, ctx.IsConstructionMode);
                overlay.DrawPreviewArc(_c2, r, _c2 - n, _c2 + n, true, ctx.IsConstructionMode);
            }
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private void CommitSlot(ToolContext ctx, double radius)
    {
        Vec2 dir = (_c2 - _c1).Normalized();
        Vec2 n = dir.Perpendicular() * radius;

        var c1Pt = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c1.X, Y = _c1.Y };
        var c2Pt = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c2.X, Y = _c2.Y };
        var t1 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c1.X + n.X, Y = _c1.Y + n.Y };
        var t2 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c2.X + n.X, Y = _c2.Y + n.Y };
        var b1 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c1.X - n.X, Y = _c1.Y - n.Y };
        var b2 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _c2.X - n.X, Y = _c2.Y - n.Y };

        var axisLine = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = c1Pt.Id, EndPointId = c2Pt.Id, IsConstruction = true };
        var lTop = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = t1.Id, EndPointId = t2.Id, IsConstruction = ctx.IsConstructionMode };
        var lBot = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = b2.Id, EndPointId = b1.Id, IsConstruction = ctx.IsConstructionMode };
        var arc1 = new ArcEntity { LayerId = ctx.ActiveLayerId, CenterPointId = c1Pt.Id, StartPointId = t1.Id, EndPointId = b1.Id, Radius = radius, IsCounterClockwise = true, IsConstruction = ctx.IsConstructionMode };
        var arc2 = new ArcEntity { LayerId = ctx.ActiveLayerId, CenterPointId = c2Pt.Id, StartPointId = b2.Id, EndPointId = t2.Id, Radius = radius, IsCounterClockwise = true, IsConstruction = ctx.IsConstructionMode };

        var rad1 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = c1Pt.Id, EndPointId = t1.Id, IsConstruction = true };
        var rad2 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = c2Pt.Id, EndPointId = t2.Id, IsConstruction = true };
        var rad3 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = c1Pt.Id, EndPointId = b1.Id, IsConstruction = true };
        var rad4 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = c2Pt.Id, EndPointId = b2.Id, IsConstruction = true };

        ctx.Session.History.BeginTransaction("Create Slot");
        ctx.Session.History.Execute(new AddEntitiesCommand([c1Pt, c2Pt, t1, t2, b1, b2, axisLine, lTop, lBot, arc1, arc2, rad1, rad2, rad3, rad4]));

        if (_c1Snap is not null) SnapEngine.EmitSnapAutoConstraints(ctx.Session, c1Pt.Id, _c1Snap);
        if (_c2Snap is not null) SnapEngine.EmitSnapAutoConstraints(ctx.Session, c2Pt.Id, _c2Snap);

        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Equal, EntityIds = { arc1.Id, arc2.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Perpendicular, EntityIds = { axisLine.Id, rad1.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Perpendicular, EntityIds = { axisLine.Id, rad2.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Perpendicular, EntityIds = { axisLine.Id, rad3.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Perpendicular, EntityIds = { axisLine.Id, rad4.Id } }));

        ctx.Session.History.Commit();
        Reset(ctx);
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    private void Reset(ToolContext ctx)
    {
        _step = 0;
        _c1Snap = null;
        _c2Snap = null;
        ctx.Hud.Clear();
    }
}
