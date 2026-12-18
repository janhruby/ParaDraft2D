using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class PolylineTool : ITool
{
    private readonly List<(Vec2 Pos, SnapResult Snap)> _vertices = [];
    private SnapResult _currentSnap = SnapResult.None(Vec2.Zero);

    public string Id => "polyline";
    public string DisplayName => "Polyline";

    public void OnActivate(ToolContext ctx)
    {
        _vertices.Clear();
        ctx.Hud.Clear();
    }

    public void OnDeactivate(ToolContext ctx) => _vertices.Clear();

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            CommitPolyline(ctx);
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        Vec2? anchor = _vertices.Count > 0 ? _vertices[^1].Pos : null;
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, anchorPoint: anchor, suppressSnaps: suppress);

        if (_vertices.Count >= 2 && _currentSnap.Position.DistanceTo(_vertices[0].Pos) <= Tolerances.MergePointEps)
        {
            _vertices.Add((_vertices[0].Pos, _currentSnap));
            CommitPolyline(ctx, closeToFirst: true);
            return;
        }

        _vertices.Add((_currentSnap.Position, _currentSnap));
        if (e.ClickCount >= 2 && _vertices.Count >= 2)
        {
            CommitPolyline(ctx);
        }
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        Vec2? anchor = _vertices.Count > 0 ? _vertices[^1].Pos : null;
        _currentSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, anchorPoint: anchor, suppressSnaps: suppress);
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }

    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key is "Enter" or "Return" && _vertices.Count >= 2)
        {
            CommitPolyline(ctx);
        }
        else if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (_vertices.Count == 0) return false;
        _vertices.Clear();
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        for (int i = 0; i < _vertices.Count - 1; i++)
        {
            overlay.DrawPreviewLine(_vertices[i].Pos, _vertices[i + 1].Pos, ctx.IsConstructionMode);
        }
        if (_vertices.Count > 0)
        {
            overlay.DrawPreviewLine(_vertices[^1].Pos, _currentSnap.Position, ctx.IsConstructionMode);
        }
        overlay.DrawSnapGlyph(_currentSnap.Position, _currentSnap.Kind, _currentSnap.Label);
    }

    private void CommitPolyline(ToolContext ctx, bool closeToFirst = false)
    {
        if (_vertices.Count < 2)
        {
            _vertices.Clear();
            return;
        }

        ctx.Session.History.BeginTransaction("Draw Polyline");
        var pts = new List<PointEntity>();
        var lines = new List<LineEntity>();

        int vertexCount = closeToFirst ? _vertices.Count - 1 : _vertices.Count;
        for (int i = 0; i < vertexCount; i++)
        {
            pts.Add(new PointEntity
            {
                LayerId = ctx.ActiveLayerId,
                X = _vertices[i].Pos.X,
                Y = _vertices[i].Pos.Y
            });
        }

        for (int i = 0; i < vertexCount - 1; i++)
        {
            lines.Add(new LineEntity
            {
                LayerId = ctx.ActiveLayerId,
                StartPointId = pts[i].Id,
                EndPointId = pts[i + 1].Id,
                IsConstruction = ctx.IsConstructionMode
            });
        }
        if (closeToFirst && vertexCount >= 3)
        {
            lines.Add(new LineEntity
            {
                LayerId = ctx.ActiveLayerId,
                StartPointId = pts[^1].Id,
                EndPointId = pts[0].Id,
                IsConstruction = ctx.IsConstructionMode
            });
        }

        var all = new List<SketchEntity>(pts.Count + lines.Count);
        all.AddRange(pts);
        all.AddRange(lines);
        ctx.Session.History.Execute(new AddEntitiesCommand(all, "Add Polyline"));

        for (int i = 0; i < vertexCount; i++)
        {
            SnapEngine.EmitSnapAutoConstraints(ctx.Session, pts[i].Id, _vertices[i].Snap);
        }

        ctx.Session.History.Commit();
        _vertices.Clear();
        ctx.DocumentMutated();
        ctx.Invalidate();
    }
}
