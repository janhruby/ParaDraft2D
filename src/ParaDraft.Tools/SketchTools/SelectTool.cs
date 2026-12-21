using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;

namespace ParaDraft.Tools.SketchTools;

public sealed class SelectTool : ITool
{
    private Guid? _draggingPointId;
    private Dictionary<Guid, (double X, double Y)>? _preDragPositions;
    private bool _isBoxSelecting;
    private Vec2 _boxStartScreen;
    private Vec2 _boxCurrentScreen;

    public string Id => "select";
    public string DisplayName => "Select";

    public void OnActivate(ToolContext ctx) => ctx.Hud.Clear();

    public void OnDeactivate(ToolContext ctx)
    {
        _draggingPointId = null;
        _preDragPositions = null;
        _isBoxSelecting = false;
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;

        Guid? hitConstraintId = ConstraintVisualLayout.HitTestConstraint(
            e.ScreenPos,
            ctx.Document,
            ctx.Session.LastSolveResult,
            ctx.Camera,
            ctx.ViewportWidth,
            ctx.ViewportHeight);
        if (hitConstraintId is { } cid)
        {
            if (e.Modifiers.HasFlag(ToolModifiers.Shift))
            {
                if (!ctx.SelectedConstraintIds.Remove(cid))
                {
                    ctx.SelectedConstraintIds.Add(cid);
                }
            }
            else
            {
                ctx.SelectedEntityIds.Clear();
                ctx.SelectedConstraintIds.Clear();
                ctx.SelectedConstraintIds.Add(cid);
            }

            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        Guid? hitId = HitTest(e.WorldPos, ctx);
        if (hitId is { } id)
        {
            if (e.Modifiers.HasFlag(ToolModifiers.Shift))
            {
                if (!ctx.SelectedEntityIds.Remove(id))
                {
                    ctx.SelectedEntityIds.Add(id);
                }
            }
            else
            {
                ctx.SelectedConstraintIds.Clear();
                ctx.SelectedEntityIds.Clear();
                ctx.SelectedEntityIds.Add(id);
            }

            if (ctx.Document.GetPoint(id) is { } pt && !pt.IsOrigin)
            {
                _draggingPointId = pt.Id;
                _preDragPositions = ctx.Document.Entities
                    .OfType<PointEntity>()
                    .Where(p => !p.IsOrigin)
                    .ToDictionary(p => p.Id, p => (p.X, p.Y));
            }

            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (!e.Modifiers.HasFlag(ToolModifiers.Shift))
        {
            ctx.SelectedEntityIds.Clear();
            ctx.SelectedConstraintIds.Clear();
        }
        _isBoxSelecting = true;
        _boxStartScreen = e.ScreenPos;
        _boxCurrentScreen = e.ScreenPos;
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        if (_draggingPointId is { } ptId)
        {
            bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
            var exclude = new HashSet<Guid> { ptId };
            SnapResult snap = ctx.SnapEngine.Evaluate(
                e.WorldPos, ctx.Camera, ctx.Document, exclude, suppressSnaps: suppress);

            ctx.Session.PreviewDrag(new DragTarget(ptId, snap.Position.X, snap.Position.Y));
            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (_isBoxSelecting)
        {
            _boxCurrentScreen = e.ScreenPos;
            ctx.Invalidate();
            return;
        }

        Guid? hoveredConstraint = ConstraintVisualLayout.HitTestConstraint(
            e.ScreenPos,
            ctx.Document,
            ctx.Session.LastSolveResult,
            ctx.Camera,
            ctx.ViewportWidth,
            ctx.ViewportHeight);
        Guid? hoveredEntity = hoveredConstraint is null ? HitTest(e.WorldPos, ctx) : null;
        if (ctx.HoveredConstraintId != hoveredConstraint || ctx.HoveredEntityId != hoveredEntity)
        {
            ctx.HoveredConstraintId = hoveredConstraint;
            ctx.HoveredEntityId = hoveredEntity;
            ctx.Invalidate();
        }
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx)
    {
        if (_draggingPointId.HasValue && _preDragPositions is not null)
        {
            ctx.Session.CommitDrag(_preDragPositions, "Drag Point");
            _draggingPointId = null;
            _preDragPositions = null;
            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (_isBoxSelecting)
        {
            _isBoxSelecting = false;
            if (_boxStartScreen.DistanceTo(_boxCurrentScreen) > 3.0)
            {
                bool isWindow = _boxCurrentScreen.X >= _boxStartScreen.X;
                Vec2 w1 = ctx.Camera.ScreenToWorld(_boxStartScreen, ctx.ViewportWidth, ctx.ViewportHeight);
                Vec2 w2 = ctx.Camera.ScreenToWorld(_boxCurrentScreen, ctx.ViewportWidth, ctx.ViewportHeight);
                var box = new BoundingBox2D(
                    Math.Min(w1.X, w2.X), Math.Min(w1.Y, w2.Y),
                    Math.Max(w1.X, w2.X), Math.Max(w1.Y, w2.Y));

                foreach (SketchEntity entity in ctx.Document.Entities)
                {
                    if (entity is PointEntity pt && pt.IsOrigin) continue;
                    if (ctx.Document.GetLayer(entity.LayerId) is { IsVisible: false }) continue;
                    if (ctx.Document.GetLayer(entity.LayerId) is { IsLocked: true }) continue;

                    if (isWindow ? IsCompletelyInside(ctx.Document, entity, box) : IntersectsBox(ctx.Document, entity, box))
                    {
                        ctx.SelectedEntityIds.Add(entity.Id);
                    }
                }
            }
            ctx.DocumentMutated();
            ctx.Invalidate();
        }
    }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
        }
        else if (e.Key == "Delete" && (ctx.SelectedEntityIds.Count > 0 || ctx.SelectedConstraintIds.Count > 0))
        {
            ctx.Session.History.BeginTransaction("Delete Selection");
            if (ctx.SelectedConstraintIds.Count > 0)
            {
                foreach (Guid cid in ctx.SelectedConstraintIds.ToList())
                {
                    ctx.Session.History.Execute(new RemoveConstraintCommand(cid));
                }
                ctx.SelectedConstraintIds.Clear();
            }
            if (ctx.SelectedEntityIds.Count > 0)
            {
                var ids = ctx.SelectedEntityIds.ToList();
                ctx.Session.History.Execute(new RemoveEntitiesCommand(ids, "Delete Selection"));
                ctx.SelectedEntityIds.Clear();
            }
            ctx.Session.History.Commit();
            ctx.DocumentMutated();
            ctx.Invalidate();
        }
        else if (e.Key == "X" && ctx.SelectedEntityIds.Count > 0)
        {
            foreach (Guid id in ctx.SelectedEntityIds)
            {
                SketchEntity? entity = ctx.Document.GetEntity(id);
                if (entity is not null and not PointEntity)
                {
                    entity.IsConstruction = !entity.IsConstruction;
                }
            }
            ctx.DocumentMutated();
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (_draggingPointId.HasValue)
        {
            if (_preDragPositions is not null)
            {
                foreach (var (id, (x, y)) in _preDragPositions)
                {
                    if (ctx.Document.GetPoint(id) is { } pt)
                    {
                        pt.X = x;
                        pt.Y = y;
                    }
                }
                ctx.Session.Recompute();
            }
            _draggingPointId = null;
            _preDragPositions = null;
            ctx.DocumentMutated();
            ctx.Invalidate();
            return true;
        }

        if (_isBoxSelecting)
        {
            _isBoxSelecting = false;
            ctx.Invalidate();
            return true;
        }

        if (ctx.SelectedEntityIds.Count > 0 || ctx.SelectedConstraintIds.Count > 0)
        {
            ctx.SelectedEntityIds.Clear();
            ctx.SelectedConstraintIds.Clear();
            ctx.DocumentMutated();
            ctx.Invalidate();
            return true;
        }

        return false;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_isBoxSelecting)
        {
            SelectionBoxMode mode = _boxCurrentScreen.X >= _boxStartScreen.X
                ? SelectionBoxMode.Window
                : SelectionBoxMode.Crossing;
            overlay.DrawSelectionBox(_boxStartScreen, _boxCurrentScreen, mode);
        }
    }

    private static Guid? HitTest(Vec2 worldPos, ToolContext ctx) =>
        EntityHitTester.HitTestAll(worldPos, ctx);

    private static bool IsCompletelyInside(CadDocument doc, SketchEntity entity, BoundingBox2D box) => entity switch
    {
        PointEntity p => box.Contains(new Vec2(p.X, p.Y)),
        LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b =>
            box.Contains(new Vec2(a.X, a.Y)) && box.Contains(new Vec2(b.X, b.Y)),
        CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp =>
            box.Contains(BoundingBox2D.FromCircle(new Vec2(cp.X, cp.Y), c.Radius)),
        ArcEntity a when doc.GetPoint(a.CenterPointId) is { } cp &&
                         doc.GetPoint(a.StartPointId) is { } sp &&
                         doc.GetPoint(a.EndPointId) is { } ep =>
            box.Contains(BoundingBox2D.FromArc(new Vec2(cp.X, cp.Y), a.Radius, new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y), a.IsCounterClockwise)),
        _ => false
    };

    private static bool IntersectsBox(CadDocument doc, SketchEntity entity, BoundingBox2D box)
    {
        if (IsCompletelyInside(doc, entity, box)) return true;
        if (entity is LineEntity l && doc.GetPoint(l.StartPointId) is { } aPt && doc.GetPoint(l.EndPointId) is { } bPt)
        {
            var a = new Vec2(aPt.X, aPt.Y);
            var b = new Vec2(bPt.X, bPt.Y);
            if (box.Contains(a) || box.Contains(b)) return true;
            var c0 = new Vec2(box.MinX, box.MinY);
            var c1 = new Vec2(box.MaxX, box.MinY);
            var c2 = new Vec2(box.MaxX, box.MaxY);
            var c3 = new Vec2(box.MinX, box.MaxY);
            return Geometry2D.IntersectSegments(a, b, c0, c1, out _) ||
                   Geometry2D.IntersectSegments(a, b, c1, c2, out _) ||
                   Geometry2D.IntersectSegments(a, b, c2, c3, out _) ||
                   Geometry2D.IntersectSegments(a, b, c3, c0, out _);
        }
        return false;
    }
}
