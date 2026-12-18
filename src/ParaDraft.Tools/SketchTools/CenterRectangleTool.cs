using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.SketchTools;

public sealed class CenterRectangleTool : ITool
{
    private bool _hasCenter;
    private Vec2 _center;
    private SnapResult? _centerSnap;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "rectcenter";
    public string DisplayName => "Center Rectangle";

    public void OnActivate(ToolContext ctx) => Reset(ctx);
    public void OnDeactivate(ToolContext ctx) => Reset(ctx);

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        if (!_hasCenter)
        {
            _centerSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
            _center = _centerSnap.Position;
            _hasCenter = true;
            ctx.Hud.Configure(("Width", ExpressionUnitKind.Length), ("Height", ExpressionUnitKind.Length));
            ctx.Invalidate();
            return;
        }

        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        var (halfW, halfH) = ComputeHalfExtents(ctx, _currentSnap.Position);
        Commit(ctx, halfW, halfH);
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        if (_hasCenter)
        {
            ctx.Hud.Fields[0].LiveValueCanonical = Math.Abs(_currentSnap.Position.X - _center.X) * 2.0;
            ctx.Hud.Fields[1].LiveValueCanonical = Math.Abs(_currentSnap.Position.Y - _center.Y) * 2.0;
        }
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
            return;
        }
        if (_hasCenter && ctx.Hud.HandleKey(e, ctx.Document, out bool commitRequested))
        {
            if (commitRequested)
            {
                var (halfW, halfH) = ComputeHalfExtents(ctx, _currentSnap.Position);
                Commit(ctx, halfW, halfH);
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_hasCenter) return false;
        Reset(ctx);
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_hasCenter)
        {
            var (hw, hh) = ComputeHalfExtents(ctx, _currentSnap.Position);
            Vec2 p0 = new(_center.X - hw, _center.Y - hh);
            Vec2 p1 = new(_center.X + hw, _center.Y - hh);
            Vec2 p2 = new(_center.X + hw, _center.Y + hh);
            Vec2 p3 = new(_center.X - hw, _center.Y + hh);

            overlay.DrawPreviewLine(p0, p1, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p1, p2, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p2, p3, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p3, p0, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p0, p2, true);
            overlay.DrawPreviewLine(p1, p3, true);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private (double HalfW, double HalfH) ComputeHalfExtents(ToolContext ctx, Vec2 pointer)
    {
        double hw = ctx.Hud.IsActive && ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError
            ? ctx.Hud.Fields[0].LockedValueCanonical * 0.5
            : Math.Abs(pointer.X - _center.X);
        double hh = ctx.Hud.IsActive && ctx.Hud.Fields[1].IsLocked && !ctx.Hud.Fields[1].HasError
            ? ctx.Hud.Fields[1].LockedValueCanonical * 0.5
            : Math.Abs(pointer.Y - _center.Y);
        return (hw, hh);
    }

    private void Commit(ToolContext ctx, double hw, double hh)
    {
        if (hw <= Tolerances.GeoEps || hh <= Tolerances.GeoEps) return;

        var pc = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X, Y = _center.Y };
        var p0 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X - hw, Y = _center.Y - hh };
        var p1 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X + hw, Y = _center.Y - hh };
        var p2 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X + hw, Y = _center.Y + hh };
        var p3 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X - hw, Y = _center.Y + hh };

        var l0 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p0.Id, EndPointId = p1.Id, IsConstruction = ctx.IsConstructionMode };
        var l1 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p1.Id, EndPointId = p2.Id, IsConstruction = ctx.IsConstructionMode };
        var l2 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p2.Id, EndPointId = p3.Id, IsConstruction = ctx.IsConstructionMode };
        var l3 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p3.Id, EndPointId = p0.Id, IsConstruction = ctx.IsConstructionMode };
        var d0 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p0.Id, EndPointId = p2.Id, IsConstruction = true };
        var d1 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p1.Id, EndPointId = p3.Id, IsConstruction = true };

        ctx.Session.History.BeginTransaction("Create Center Rectangle");
        ctx.Session.History.Execute(new AddEntitiesCommand([pc, p0, p1, p2, p3, l0, l1, l2, l3, d0, d1]));

        if (_centerSnap is not null)
        {
            SnapEngine.EmitSnapAutoConstraints(ctx.Session, pc.Id, _centerSnap);
        }

        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Midpoint, EntityIds = { pc.Id, d0.Id } }));

        if (ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { p0.Id, p1.Id },
                Expression = ctx.Hud.Fields[0].RawText,
                IsDriving = true
            }));
        }
        if (ctx.Hud.Fields[1].IsLocked && !ctx.Hud.Fields[1].HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { p1.Id, p2.Id },
                Expression = ctx.Hud.Fields[1].RawText,
                IsDriving = true
            }));
        }

        ctx.Session.History.Commit();
        Reset(ctx);
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    private void Reset(ToolContext ctx)
    {
        _hasCenter = false;
        _centerSnap = null;
        ctx.Hud.Clear();
    }
}
