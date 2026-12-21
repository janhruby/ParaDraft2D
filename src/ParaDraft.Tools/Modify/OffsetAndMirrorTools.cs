using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

public sealed class OffsetTool : ITool
{
    private Guid? _targetEntityId;
    private Vec2 _cursorWorld;

    public string Id => "offset";
    public string DisplayName => "Offset";

    public void OnActivate(ToolContext ctx)
    {
        _targetEntityId = ctx.SelectedEntityIds
            .Select(ctx.Document.GetEntity)
            .FirstOrDefault(e => e is LineEntity or CircleEntity or ArcEntity)?.Id;
        ctx.Hud.Configure(("Offset", ExpressionUnitKind.Length));
        ctx.Hud.SetFieldText(0, ctx.Options.OffsetDistanceExpr, ctx.Document);
    }

    public void OnDeactivate(ToolContext ctx)
    {
        _targetEntityId = null;
        ctx.HoveredEntityId = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _targetEntityId = null;
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        if (_targetEntityId is null)
        {
            Guid? hit = EntityHitTester.HitTestCurve(e.WorldPos, ctx);
            if (hit is { } id)
            {
                _targetEntityId = id;
                ctx.SelectedEntityIds.Clear();
                ctx.SelectedEntityIds.Add(id);
                ctx.ReportStatus("Offset: click side to place offset.");
                ctx.DocumentMutated();
                ctx.Invalidate();
            }
            return;
        }

        IReadOnlyList<Guid> sources = ctx.SelectedEntityIds.Count > 0
            ? ctx.SelectedEntityIds.ToList()
            : [_targetEntityId.Value];

        int sideSign = DetermineSideSign(ctx.Document, _targetEntityId.Value, e.WorldPos);
        string expr = !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText)
            ? ctx.Hud.Fields[0].RawText
            : ctx.Options.OffsetDistanceExpr;

        ModifyResult res;
        try
        {
            res = OffsetOperation.Offset(ctx.Session, sources, expr, sideSign);
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            res = new ModifyResult(false, $"Invalid offset expression: {ex.Message}");
        }

        _targetEntityId = null;
        ctx.ReportStatus(res.Succeeded ? "Created offset." : res.ErrorMessage ?? "Offset failed.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        _cursorWorld = e.WorldPos;
        Guid? hovered = EntityHitTester.HitTestCurve(e.WorldPos, ctx);
        if (ctx.HoveredEntityId != hovered)
        {
            ctx.HoveredEntityId = hovered;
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

        if (ctx.Hud.HandleKey(e, ctx.Document, out _))
        {
            if (!ctx.Hud.Fields[0].HasError && !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText))
            {
                ctx.Options.OffsetDistanceExpr = ctx.Hud.Fields[0].RawText;
            }
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_targetEntityId.HasValue) return false;
        _targetEntityId = null;
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_targetEntityId is not { } id) return;
        overlay.DrawHudBadge(_cursorWorld, ctx.Hud.Fields[0].FormatBadge(ctx.Document.DefaultUnit), true);

        int sign = DetermineSideSign(ctx.Document, id, _cursorWorld);
        if (ctx.Hud.Fields[0].HasError) return;
        double d = ctx.Hud.Fields[0].EffectiveCanonicalValue;
        if (d <= Tolerances.GeoEps) return;

        switch (ctx.Document.GetEntity(id))
        {
            case LineEntity l when ctx.Document.GetPoint(l.StartPointId) is { } a && ctx.Document.GetPoint(l.EndPointId) is { } b:
                Vec2 va = new(a.X, a.Y);
                Vec2 vb = new(b.X, b.Y);
                Vec2 n = (vb - va).Normalized().Perpendicular() * (sign * d);
                overlay.DrawPreviewLine(va + n, vb + n, true);
                break;
            case CircleEntity c when ctx.Document.GetPoint(c.CenterPointId) is { } cp && c.Radius + sign * d > Tolerances.GeoEps:
                overlay.DrawPreviewCircle(new Vec2(cp.X, cp.Y), c.Radius + sign * d, true);
                break;
        }
    }

    private static int DetermineSideSign(CadDocument doc, Guid entityId, Vec2 pick) =>
        doc.GetEntity(entityId) switch
        {
            LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b =>
                (pick - new Vec2(a.X, a.Y)).Dot((new Vec2(b.X, b.Y) - new Vec2(a.X, a.Y)).Normalized().Perpendicular()) >= 0 ? 1 : -1,
            CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp =>
                pick.DistanceTo(new Vec2(cp.X, cp.Y)) >= c.Radius ? 1 : -1,
            ArcEntity arc when doc.GetPoint(arc.CenterPointId) is { } cp =>
                pick.DistanceTo(new Vec2(cp.X, cp.Y)) >= arc.Radius ? 1 : -1,
            _ => 1
        };
}

public sealed class MirrorTool : ITool
{
    private readonly List<Guid> _sourceIds = [];

    public string Id => "mirror";
    public string DisplayName => "Mirror";

    public void OnActivate(ToolContext ctx)
    {
        _sourceIds.Clear();
        _sourceIds.AddRange(ctx.SelectedEntityIds.Where(id => ctx.Document.GetEntity(id) is not null));
        ctx.Hud.Clear();
        ctx.ReportStatus(_sourceIds.Count > 0
            ? $"Mirror: click mirror line ({_sourceIds.Count} selected)."
            : "Mirror: select entities first, then click mirror line.");
    }

    public void OnDeactivate(ToolContext ctx)
    {
        _sourceIds.Clear();
        ctx.HoveredEntityId = null;
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _sourceIds.Clear();
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        if (_sourceIds.Count == 0 && ctx.SelectedEntityIds.Count > 0)
        {
            _sourceIds.AddRange(ctx.SelectedEntityIds);
        }

        Guid? hit = EntityHitTester.HitTestAll(e.WorldPos, ctx);
        if (hit is not { } id) return;

        if (_sourceIds.Count > 0 && ctx.Document.GetEntity(id) is LineEntity && !_sourceIds.Contains(id))
        {
            ModifyResult res = MirrorOperation.Mirror(ctx.Session, _sourceIds, id);
            ctx.ReportStatus(res.Succeeded ? "Mirrored selection." : res.ErrorMessage ?? "Mirror failed.");
            _sourceIds.Clear();
            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (!_sourceIds.Contains(id))
        {
            _sourceIds.Add(id);
            ctx.SelectedEntityIds.Add(id);
            ctx.ReportStatus($"Mirror: {_sourceIds.Count} source entity(s). Click mirror line.");
            ctx.DocumentMutated();
            ctx.Invalidate();
        }
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        Guid? hovered = EntityHitTester.HitTestAll(e.WorldPos, ctx);
        if (ctx.HoveredEntityId != hovered)
        {
            ctx.HoveredEntityId = hovered;
            ctx.Invalidate();
        }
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
        if (_sourceIds.Count == 0) return false;
        _sourceIds.Clear();
        ctx.SelectedEntityIds.Clear();
        ctx.DocumentMutated();
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}
