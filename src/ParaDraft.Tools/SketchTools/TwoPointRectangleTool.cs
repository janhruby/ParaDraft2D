using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.SketchTools;

public sealed class TwoPointRectangleTool : ITool
{
    private bool _hasFirst;
    private Vec2 _firstCorner;
    private SnapResult? _firstSnap;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "rect2pt";
    public string DisplayName => "2-Point Rectangle";

    public void OnActivate(ToolContext ctx) => Reset(ctx);
    public void OnDeactivate(ToolContext ctx) => Reset(ctx);

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        if (!_hasFirst)
        {
            _firstSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
            _firstCorner = _firstSnap.Position;
            _hasFirst = true;
            ctx.Hud.Configure(("Width", ExpressionUnitKind.Length), ("Height", ExpressionUnitKind.Length));
            ctx.Invalidate();
            return;
        }

        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        Vec2 second = ComputeSecondCorner(ctx, _currentSnap.Position);
        CommitRectangle(ctx, second);
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        if (_hasFirst)
        {
            ctx.Hud.Fields[0].LiveValueCanonical = Math.Abs(_currentSnap.Position.X - _firstCorner.X);
            ctx.Hud.Fields[1].LiveValueCanonical = Math.Abs(_currentSnap.Position.Y - _firstCorner.Y);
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

        if (_hasFirst && ctx.Hud.HandleKey(e, ctx.Document, out bool commitRequested))
        {
            if (commitRequested)
            {
                Vec2 second = ComputeSecondCorner(ctx, _currentSnap.Position);
                CommitRectangle(ctx, second);
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_hasFirst) return false;
        Reset(ctx);
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_hasFirst)
        {
            Vec2 c2 = ComputeSecondCorner(ctx, _currentSnap.Position);
            Vec2 p1 = new(c2.X, _firstCorner.Y);
            Vec2 p3 = new(_firstCorner.X, c2.Y);

            overlay.DrawPreviewLine(_firstCorner, p1, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p1, c2, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(c2, p3, ctx.IsConstructionMode);
            overlay.DrawPreviewLine(p3, _firstCorner, ctx.IsConstructionMode);

            if (ctx.Hud.IsActive)
            {
                Vec2 topMid = Vec2.Lerp(p3, c2, 0.5);
                overlay.DrawHudBadge(topMid, ctx.Hud.Fields[0].FormatBadge(ctx.Document.DefaultUnit), ctx.Hud.ActiveIndex == 0);
                Vec2 sideMid = Vec2.Lerp(p1, c2, 0.5);
                overlay.DrawHudBadge(sideMid, ctx.Hud.Fields[1].FormatBadge(ctx.Document.DefaultUnit), ctx.Hud.ActiveIndex == 1);
            }
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private Vec2 ComputeSecondCorner(ToolContext ctx, Vec2 pointerPos)
    {
        if (!ctx.Hud.IsActive) return pointerPos;

        HudField wField = ctx.Hud.Fields[0];
        HudField hField = ctx.Hud.Fields[1];

        double signX = pointerPos.X >= _firstCorner.X ? 1.0 : -1.0;
        double signY = pointerPos.Y >= _firstCorner.Y ? 1.0 : -1.0;

        double x = wField.IsLocked && !wField.HasError
            ? _firstCorner.X + signX * wField.LockedValueCanonical
            : pointerPos.X;
        double y = hField.IsLocked && !hField.HasError
            ? _firstCorner.Y + signY * hField.LockedValueCanonical
            : pointerPos.Y;

        return new Vec2(x, y);
    }

    private void CommitRectangle(ToolContext ctx, Vec2 secondCorner)
    {
        if (Math.Abs(secondCorner.X - _firstCorner.X) <= Tolerances.GeoEps ||
            Math.Abs(secondCorner.Y - _firstCorner.Y) <= Tolerances.GeoEps)
        {
            return;
        }

        var p0 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _firstCorner.X, Y = _firstCorner.Y };
        var p1 = new PointEntity { LayerId = ctx.ActiveLayerId, X = secondCorner.X, Y = _firstCorner.Y };
        var p2 = new PointEntity { LayerId = ctx.ActiveLayerId, X = secondCorner.X, Y = secondCorner.Y };
        var p3 = new PointEntity { LayerId = ctx.ActiveLayerId, X = _firstCorner.X, Y = secondCorner.Y };

        var l0 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p0.Id, EndPointId = p1.Id, IsConstruction = ctx.IsConstructionMode };
        var l1 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p1.Id, EndPointId = p2.Id, IsConstruction = ctx.IsConstructionMode };
        var l2 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p2.Id, EndPointId = p3.Id, IsConstruction = ctx.IsConstructionMode };
        var l3 = new LineEntity { LayerId = ctx.ActiveLayerId, StartPointId = p3.Id, EndPointId = p0.Id, IsConstruction = ctx.IsConstructionMode };

        ctx.Session.History.BeginTransaction("Create Rectangle");
        ctx.Session.History.Execute(new AddEntitiesCommand([p0, p1, p2, p3, l0, l1, l2, l3]));

        if (_firstSnap is not null)
        {
            SnapEngine.EmitSnapAutoConstraints(ctx.Session, p0.Id, _firstSnap);
        }

        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } }));
        ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } }));

        HudField wField = ctx.Hud.Fields[0];
        if (wField.IsLocked && !wField.HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { p0.Id, p1.Id },
                Expression = wField.RawText,
                IsDriving = true
            }));
        }

        HudField hField = ctx.Hud.Fields[1];
        if (hField.IsLocked && !hField.HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { p1.Id, p2.Id },
                Expression = hField.RawText,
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
        _hasFirst = false;
        _firstSnap = null;
        ctx.Hud.Clear();
    }
}
