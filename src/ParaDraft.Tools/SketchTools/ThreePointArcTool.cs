using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class ThreePointArcTool : ITool
{
    private readonly List<(Vec2 Pos, SnapResult Snap)> _points = [];
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "arc3pt";
    public string DisplayName => "3-Point Arc";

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
            Vec2 start = _points[0].Pos;
            Vec2 end = _points[1].Pos;
            Vec2 through = _points[2].Pos;

            if (TryBuildArc(start, end, through, out Vec2 center, out double radius, out bool isCcw))
            {
                var cp = new PointEntity { LayerId = ctx.ActiveLayerId, X = center.X, Y = center.Y };
                var sp = new PointEntity { LayerId = ctx.ActiveLayerId, X = start.X, Y = start.Y };
                var ep = new PointEntity { LayerId = ctx.ActiveLayerId, X = end.X, Y = end.Y };
                var arc = new ArcEntity
                {
                    LayerId = ctx.ActiveLayerId,
                    CenterPointId = cp.Id,
                    StartPointId = sp.Id,
                    EndPointId = ep.Id,
                    Radius = radius,
                    IsCounterClockwise = isCcw,
                    IsConstruction = ctx.IsConstructionMode
                };

                ctx.Session.History.BeginTransaction("Create 3-Point Arc");
                ctx.Session.History.Execute(new AddEntitiesCommand([cp, sp, ep, arc]));
                SnapEngine.EmitSnapAutoConstraints(ctx.Session, sp.Id, _points[0].Snap);
                SnapEngine.EmitSnapAutoConstraints(ctx.Session, ep.Id, _points[1].Snap);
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
        if (_points.Count == 1)
        {
            overlay.DrawPreviewLine(_points[0].Pos, _currentSnap.Position, true);
        }
        else if (_points.Count == 2 &&
                 TryBuildArc(_points[0].Pos, _points[1].Pos, _currentSnap.Position, out Vec2 c, out double r, out bool ccw))
        {
            overlay.DrawPreviewArc(c, r, _points[0].Pos, _points[1].Pos, ccw, ctx.IsConstructionMode);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    public static bool TryBuildArc(Vec2 start, Vec2 end, Vec2 through, out Vec2 center, out double radius, out bool isCcw)
    {
        if (!ThreePointCircleTool.TryComputeCircumcircle(start, end, through, out center, out radius))
        {
            isCcw = true;
            return false;
        }

        double sAng = (start - center).Angle();
        double eAng = (end - center).Angle();
        double tAng = (through - center).Angle();
        isCcw = Geometry2D.IsAngleOnArc(tAng, sAng, eAng, true);
        return true;
    }
}
