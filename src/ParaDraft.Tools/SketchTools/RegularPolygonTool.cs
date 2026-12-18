using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class RegularPolygonTool : ITool
{
    private bool _hasCenter;
    private Vec2 _center;
    private SnapResult? _centerSnap;
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public int Sides { get; set; } = 6;
    public bool Circumscribed { get; set; }

    public string Id => "polygon";
    public string DisplayName => "Regular Polygon";

    public void OnActivate(ToolContext ctx)
    {
        Sides = Math.Clamp(ctx.Options.PolygonSides, 3, 64);
        Reset(ctx);
    }
    public void OnDeactivate(ToolContext ctx) => Reset(ctx);

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        if (!_hasCenter)
        {
            _centerSnap = _currentSnap;
            _center = _currentSnap.Position;
            _hasCenter = true;
            ctx.Invalidate();
            return;
        }

        double dist = _center.DistanceTo(_currentSnap.Position);
        if (dist > Tolerances.GeoEps)
        {
            double baseAngle = (_currentSnap.Position - _center).Angle();
            CommitPolygon(ctx, dist, baseAngle);
        }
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
        else if (e.Key is "OemPlus" or "Add" or "Up")
        {
            Sides = Math.Min(64, Sides + 1);
            ctx.Invalidate();
        }
        else if (e.Key is "OemMinus" or "Subtract" or "Down")
        {
            Sides = Math.Max(3, Sides - 1);
            ctx.Invalidate();
        }
        else if (e.Key == "I")
        {
            Circumscribed = !Circumscribed;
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
            double dist = _center.DistanceTo(_currentSnap.Position);
            if (dist > Tolerances.GeoEps)
            {
                double baseAngle = (_currentSnap.Position - _center).Angle();
                double vertexRadius = Circumscribed ? dist / Math.Cos(Math.PI / Sides) : dist;
                overlay.DrawPreviewCircle(_center, dist, true);
                for (int i = 0; i < Sides; i++)
                {
                    double a0 = baseAngle + 2.0 * Math.PI * i / Sides;
                    double a1 = baseAngle + 2.0 * Math.PI * ((i + 1) % Sides) / Sides;
                    overlay.DrawPreviewLine(
                        _center + Vec2.FromPolar(vertexRadius, a0),
                        _center + Vec2.FromPolar(vertexRadius, a1),
                        ctx.IsConstructionMode);
                }
            }
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private void CommitPolygon(ToolContext ctx, double dist, double baseAngle)
    {
        int n = Math.Clamp(ctx.Options.PolygonSides, 3, 64);
        Sides = n;
        double vertexRadius = Circumscribed ? dist / Math.Cos(Math.PI / n) : dist;

        var cp = new PointEntity { LayerId = ctx.ActiveLayerId, X = _center.X, Y = _center.Y };
        var guideCircle = new CircleEntity
        {
            LayerId = ctx.ActiveLayerId,
            CenterPointId = cp.Id,
            Radius = dist,
            IsConstruction = true
        };

        var verts = new List<PointEntity>(n);
        for (int i = 0; i < n; i++)
        {
            double ang = baseAngle + 2.0 * Math.PI * i / n;
            Vec2 v = _center + Vec2.FromPolar(vertexRadius, ang);
            verts.Add(new PointEntity { LayerId = ctx.ActiveLayerId, X = v.X, Y = v.Y });
        }

        var edges = new List<LineEntity>(n);
        for (int i = 0; i < n; i++)
        {
            edges.Add(new LineEntity
            {
                LayerId = ctx.ActiveLayerId,
                StartPointId = verts[i].Id,
                EndPointId = verts[(i + 1) % n].Id,
                IsConstruction = ctx.IsConstructionMode
            });
        }

        var all = new List<SketchEntity> { cp, guideCircle };
        all.AddRange(verts);
        all.AddRange(edges);

        ctx.Session.History.BeginTransaction($"Create {n}-Gon");
        ctx.Session.History.Execute(new AddEntitiesCommand(all));
        if (_centerSnap is not null) SnapEngine.EmitSnapAutoConstraints(ctx.Session, cp.Id, _centerSnap);

        for (int i = 0; i < n; i++)
        {
            if (Circumscribed)
            {
                ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Tangent,
                    EntityIds = { edges[i].Id, guideCircle.Id }
                }));
            }
            else
            {
                ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.PointOnCircle,
                    EntityIds = { verts[i].Id, guideCircle.Id }
                }));
            }

            if (i > 0)
            {
                ctx.Session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Equal,
                    EntityIds = { edges[0].Id, edges[i].Id }
                }));
            }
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
