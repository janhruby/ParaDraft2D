using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.SketchTools;

public sealed class CenterStartEndArcTool : ITool
{
    private int _step;
    private Vec2 _center;
    private SnapResult? _centerSnap;
    private Vec2 _startPos;
    private SnapResult? _startSnap;
    private double _radius;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "arccse";
    public string DisplayName => "Center-Start-End Arc";

    public void OnActivate(ToolContext ctx) => Reset(ctx);
    public void OnDeactivate(ToolContext ctx) => Reset(ctx);

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        if (_step == 0)
        {
            _centerSnap = _currentSnap;
            _center = _currentSnap.Position;
            _step = 1;
            ctx.Hud.Configure(("Radius", ExpressionUnitKind.Length));
        }
        else if (_step == 1)
        {
            _startSnap = _currentSnap;
            double r = ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError
                ? ctx.Hud.Fields[0].LockedValueCanonical
                : _center.DistanceTo(_currentSnap.Position);
            if (r <= Tolerances.GeoEps) return;

            _radius = r;
            double ang = (_currentSnap.Position - _center).Angle();
            _startPos = _center + Vec2.FromPolar(_radius, ang);
            _step = 2;
            ctx.Hud.Configure(("Sweep", ExpressionUnitKind.Angle));
        }
        else if (_step == 2)
        {
            Vec2 endPos = ComputeEndPos(ctx, _currentSnap.Position);
            Commit(ctx, endPos);
        }
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        if (_step == 1 && ctx.Hud.Fields.Count > 0)
        {
            ctx.Hud.Fields[0].LiveValueCanonical = _center.DistanceTo(_currentSnap.Position);
        }
        else if (_step == 2 && ctx.Hud.Fields.Count > 0)
        {
            double sAng = (_startPos - _center).Angle();
            double eAng = (_currentSnap.Position - _center).Angle();
            ctx.Hud.Fields[0].LiveValueCanonical = Geometry2D.GetArcSweepRadians(sAng, eAng, true);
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
        if (_step >= 1 && ctx.Hud.HandleKey(e, ctx.Document, out bool commitRequested) && commitRequested)
        {
            if (_step == 1)
            {
                double r = ctx.Hud.Fields[0].LockedValueCanonical;
                if (r > Tolerances.GeoEps)
                {
                    _radius = r;
                    double ang = (_currentSnap.Position - _center).Length > Tolerances.GeoEps
                        ? (_currentSnap.Position - _center).Angle()
                        : 0.0;
                    _startPos = _center + Vec2.FromPolar(_radius, ang);
                    _step = 2;
                    ctx.Hud.Configure(("Sweep", ExpressionUnitKind.Angle));
                }
            }
            else if (_step == 2)
            {
                Commit(ctx, ComputeEndPos(ctx, _currentSnap.Position));
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (_step == 2)
        {
            _step = 1;
            _startSnap = null;
            ctx.Hud.Configure(("Radius", ExpressionUnitKind.Length));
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
            double r = ctx.Hud.Fields.Count > 0 && ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError
                ? ctx.Hud.Fields[0].LockedValueCanonical
                : _center.DistanceTo(_currentSnap.Position);
            overlay.DrawPreviewCircle(_center, r, true);
        }
        else if (_step == 2)
        {
            Vec2 endPos = ComputeEndPos(ctx, _currentSnap.Position);
            overlay.DrawPreviewArc(_center, _radius, _startPos, endPos, true, ctx.IsConstructionMode);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private Vec2 ComputeEndPos(ToolContext ctx, Vec2 pointer)
    {
        double sAng = (_startPos - _center).Angle();
        double eAng = ctx.Hud.IsActive && ctx.Hud.Fields[0].IsLocked && !ctx.Hud.Fields[0].HasError
            ? sAng + ctx.Hud.Fields[0].LockedValueCanonical
            : (pointer - _center).Angle();
        return _center + Vec2.FromPolar(_radius, eAng);
    }

    private void Commit(ToolContext ctx, Vec2 endPos)
    {
        var cp = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X, Y = _center.Y };
        var sp = new PointEntity { LayerId = ctx.ActiveLayerId, X = _startPos.X, Y = _startPos.Y };
        var ep = new PointEntity { LayerId = ctx.ActiveLayerId, X = endPos.X, Y = endPos.Y };
        var arc = new ArcEntity
        {
            LayerId = ctx.ActiveLayerId,
            CenterPointId = cp.Id,
            StartPointId = sp.Id,
            EndPointId = ep.Id,
            Radius = _radius,
            IsCounterClockwise = true,
            IsConstruction = ctx.IsConstructionMode
        };

        ctx.Session.History.BeginTransaction("Create Center-Start-End Arc");
        ctx.Session.History.Execute(new AddEntitiesCommand([cp, sp, ep, arc]));
        if (_centerSnap is not null) SnapEngine.EmitSnapAutoConstraints(ctx.Session, cp.Id, _centerSnap);
        if (_startSnap is not null) SnapEngine.EmitSnapAutoConstraints(ctx.Session, sp.Id, _startSnap);
        ctx.Session.History.Commit();
        Reset(ctx);
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    private void Reset(ToolContext ctx)
    {
        _step = 0;
        _centerSnap = null;
        _startSnap = null;
        ctx.Hud.Clear();
    }
}
