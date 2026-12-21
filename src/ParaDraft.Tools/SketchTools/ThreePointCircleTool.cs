using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class ThreePointCircleTool : ITool
{
    private readonly List<(Vec2 Pos, SnapResult Snap)> _points = [];
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "circle3pt";
    public string DisplayName => "3-Point Circle";

    public void OnActivate(ToolContext ctx)
    {
        _points.Clear();
        ctx.Hud.Clear();
    }

    public void OnDeactivate(ToolContext ctx) => _points.Clear();

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        _points.Add((_currentSnap.Position, _currentSnap));

        if (_points.Count == 3)
        {
            if (TryComputeCircumcircle(_points[0].Pos, _points[1].Pos, _points[2].Pos, out Vec2 center, out double radius))
            {
                var cp = new PointEntity { LayerId = ctx.ActiveLayerId, X = center.X, Y = center.Y };
                var circle = new CircleEntity
                {
                    LayerId = ctx.ActiveLayerId,
                    CenterPointId = cp.Id,
                    Radius = radius,
                    IsConstruction = ctx.IsConstructionMode
                };
                ctx.Session.History.BeginTransaction("Create 3-Point Circle");
                ctx.Session.History.Execute(new AddEntitiesCommand([cp, circle]));
                ctx.Session.History.Commit();
                ctx.DocumentMutated();
            }
            _points.Clear();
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
        if (_points.Count == 0) return false;
        _points.RemoveAt(_points.Count - 1);
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        foreach (var (pos, _) in _points)
        {
            overlay.DrawPreviewPoint(pos);
        }
        if (_points.Count == 2 &&
            TryComputeCircumcircle(_points[0].Pos, _points[1].Pos, _currentSnap.Position, out Vec2 c, out double r))
        {
            overlay.DrawPreviewCircle(c, r, ctx.IsConstructionMode);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    public static bool TryComputeCircumcircle(Vec2 a, Vec2 b, Vec2 c, out Vec2 center, out double radius)
    {
        double d = 2.0 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (Math.Abs(d) <= Tolerances.GeoEps)
        {
            center = default;
            radius = 0.0;
            return false;
        }

        double a2 = a.LengthSquared;
        double b2 = b.LengthSquared;
        double c2 = c.LengthSquared;

        double ux = (a2 * (b.Y - c.Y) + b2 * (c.Y - a.Y) + c2 * (a.Y - b.Y)) / d;
        double uy = (a2 * (c.X - b.X) + b2 * (a.X - c.X) + c2 * (b.X - a.X)) / d;
        center = new Vec2(ux, uy);
        radius = center.DistanceTo(a);
        return radius > Tolerances.GeoEps;
    }
}
