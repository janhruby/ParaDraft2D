using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.SketchTools;

public sealed class CenterRadiusCircleTool : ITool
{
    private bool _hasCenter;
    private Vec2 _center;
    private SnapResult? _centerSnap;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "circle";
    public string DisplayName => "Center-Radius Circle";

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
            ctx.Hud.Configure(("Diameter", ExpressionUnitKind.Length));
            ctx.Invalidate();
            return;
        }

        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        double r = ComputeRadius(ctx, _currentSnap.Position);
        Commit(ctx, r);
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        if (_hasCenter)
        {
            ctx.Hud.Fields[0].LiveValueCanonical = _center.DistanceTo(_currentSnap.Position) * 2.0;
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
                Commit(ctx, ComputeRadius(ctx, _currentSnap.Position));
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
            double r = ComputeRadius(ctx, _currentSnap.Position);
            overlay.DrawPreviewCircle(_center, r, ctx.IsConstructionMode);
            overlay.DrawPreviewPoint(_center);
            if (ctx.Hud.IsActive)
            {
                overlay.DrawHudBadge(_currentSnap.Position, ctx.Hud.Fields[0].FormatBadge(ctx.Document.DefaultUnit), true);
            }
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private double ComputeRadius(ToolContext ctx, Vec2 pointer) =>
        ctx.Hud.IsActive && ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError
            ? ctx.Hud.Fields[0].LockedValueCanonical * 0.5
            : _center.DistanceTo(pointer);

    private void Commit(ToolContext ctx, double radius)
    {
        if (radius <= Tolerances.GeoEps) return;

        var cp = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X, Y = _center.Y };
        var circle = new CircleEntity
        {
            LayerId = ctx.ActiveLayerId,
            CenterPointId = cp.Id,
            Radius = radius,
            IsConstruction = ctx.IsConstructionMode
        };

        ctx.Session.History.BeginTransaction("Create Circle");
        ctx.Session.History.Execute(new AddEntitiesCommand([cp, circle]));

        if (_centerSnap is not null)
        {
            SnapEngine.EmitSnapAutoConstraints(ctx.Session, cp.Id, _centerSnap);
        }

        if (ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError)
        {
            ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.Diameter,
                EntityIds = { circle.Id },
                Expression = ctx.Hud.Fields[0].RawText,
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
