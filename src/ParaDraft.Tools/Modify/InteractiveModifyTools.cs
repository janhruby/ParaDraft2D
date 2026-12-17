using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

public sealed class TrimTool : ITool
{
    public string Id => "trim";
    public string DisplayName => "Trim";

    public void OnActivate(ToolContext ctx) => ctx.Hud.Clear();

    public void OnDeactivate(ToolContext ctx)
    {
        ctx.HoveredEntityId = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        Guid? hit = EntityHitTester.HitTestCurve(e.WorldPos, ctx);
        if (hit is not { } id) return;

        ModifyResult res = TrimOperation.Trim(ctx.Session, id, e.WorldPos);
        ctx.ReportStatus(res.Succeeded ? "Trimmed segment." : res.ErrorMessage ?? "Trim failed.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        Guid? hovered = EntityHitTester.HitTestCurve(e.WorldPos, ctx);
        if (ctx.HoveredEntityId != hovered)
        {
            ctx.HoveredEntityId = hovered;
            ctx.Invalidate();
        }
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }
    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx) { }
    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}

public sealed class ExtendTool : ITool
{
    public string Id => "extend";
    public string DisplayName => "Extend";

    public void OnActivate(ToolContext ctx) => ctx.Hud.Clear();

    public void OnDeactivate(ToolContext ctx)
    {
        ctx.HoveredEntityId = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;
        Guid? hit = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
        if (hit is not { } id) return;

        ModifyResult res = ExtendOperation.Extend(ctx.Session, id, e.WorldPos);
        ctx.ReportStatus(res.Succeeded ? "Extended line." : res.ErrorMessage ?? "Extend failed.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        Guid? hovered = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
        if (ctx.HoveredEntityId != hovered)
        {
            ctx.HoveredEntityId = hovered;
            ctx.Invalidate();
        }
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }
    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx) { }
    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}

public sealed class FilletTool : ITool
{
    private Guid? _firstLineId;

    public string Id => "fillet";
    public string DisplayName => "Fillet";

    public void OnActivate(ToolContext ctx)
    {
        _firstLineId = null;
        ctx.Hud.Configure(("Radius", ExpressionUnitKind.Length));
        ctx.Hud.SetFieldText(0, ctx.Options.FilletRadiusExpr, ctx.Document);
    }

    public void OnDeactivate(ToolContext ctx)
    {
        _firstLineId = null;
        ctx.HoveredEntityId = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _firstLineId = null;
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        Guid? hit = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
        if (hit is not { } lineId) return;

        if (_firstLineId is null)
        {
            _firstLineId = lineId;
            ctx.SelectedEntityIds.Clear();
            ctx.SelectedEntityIds.Add(lineId);
            ctx.ReportStatus("Fillet: select second line.");
            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (_firstLineId.Value == lineId) return;
        ApplyFillet(ctx, _firstLineId.Value, lineId);
        _firstLineId = null;
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        Guid? hovered = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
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
            _firstLineId = null;
            ctx.Invalidate();
            return;
        }

        if (ctx.Hud.HandleKey(e, ctx.Document, out bool commitRequested))
        {
            if (!ctx.Hud.Fields[0].HasError && !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText))
            {
                ctx.Options.FilletRadiusExpr = ctx.Hud.Fields[0].RawText;
            }
            if (commitRequested)
            {
                var selectedLines = ctx.SelectedEntityIds
                    .Select(ctx.Document.GetEntity)
                    .OfType<LineEntity>()
                    .ToList();
                if (selectedLines.Count == 2)
                {
                    ApplyFillet(ctx, selectedLines[0].Id, selectedLines[1].Id);
                }
            }
            ctx.Invalidate();
        }
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        if (_firstLineId is { } id && ctx.Document.GetEntity(id) is LineEntity l &&
            ctx.Document.GetPoint(l.StartPointId) is { } a &&
            ctx.Document.GetPoint(l.EndPointId) is { } b)
        {
            Vec2 mid = Vec2.Lerp(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y), 0.5);
            overlay.DrawHudBadge(mid, ctx.Hud.Fields[0].FormatBadge(ctx.Document.DefaultUnit), true);
        }
    }

    private static void ApplyFillet(ToolContext ctx, Guid line1Id, Guid line2Id)
    {
        string expr = !string.IsNullOrWhiteSpace(ctx.Hud.Fields[0].RawText)
            ? ctx.Hud.Fields[0].RawText
            : ctx.Options.FilletRadiusExpr;
        double radius;
        try
        {
            radius = OffsetOperation.EvaluateLength(ctx.Session, expr);
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            ctx.ReportStatus($"Invalid fillet radius: {ex.Message}");
            return;
        }

        ModifyResult res = FilletAndChamferOperations.Fillet(ctx.Session, line1Id, line2Id, radius, expr);
        ctx.SelectedEntityIds.Clear();
        ctx.ReportStatus(res.Succeeded ? $"Created R{radius:F2} mm fillet." : res.ErrorMessage ?? "Fillet failed.");
        ctx.DocumentMutated();
        ctx.Invalidate();
    }
}

public sealed class ChamferTool : ITool
{
    private Guid? _firstLineId;

    public string Id => "chamfer";
    public string DisplayName => "Chamfer";

    public void OnActivate(ToolContext ctx)
    {
        _firstLineId = null;
        ctx.Hud.Clear();
    }

    public void OnDeactivate(ToolContext ctx)
    {
        _firstLineId = null;
        ctx.HoveredEntityId = null;
        ctx.Hud.Clear();
    }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button == ToolMouseButton.Right)
        {
            _firstLineId = null;
            ctx.Invalidate();
            return;
        }
        if (e.Button != ToolMouseButton.Left) return;

        Guid? hit = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
        if (hit is not { } lineId) return;

        if (_firstLineId is null)
        {
            _firstLineId = lineId;
            ctx.SelectedEntityIds.Clear();
            ctx.SelectedEntityIds.Add(lineId);
            ctx.ReportStatus("Chamfer: select second line.");
            ctx.DocumentMutated();
            ctx.Invalidate();
            return;
        }

        if (_firstLineId.Value == lineId) return;

        try
        {
            double d1 = OffsetOperation.EvaluateLength(ctx.Session, ctx.Options.ChamferDistance1Expr);
            double d2OrAng = ctx.Options.ChamferMode == ChamferMode.DistanceAngle
                ? CircularPatternOperation.EvaluateAngle(ctx.Session, ctx.Options.ChamferDistance2OrAngleExpr)
                : OffsetOperation.EvaluateLength(ctx.Session, ctx.Options.ChamferDistance2OrAngleExpr);

            ModifyResult res = FilletAndChamferOperations.Chamfer(
                ctx.Session, _firstLineId.Value, lineId, ctx.Options.ChamferMode, d1, d2OrAng);
            ctx.ReportStatus(res.Succeeded ? "Created chamfer." : res.ErrorMessage ?? "Chamfer failed.");
        }
        catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
        {
            ctx.ReportStatus($"Invalid chamfer parameter: {ex.Message}");
        }

        _firstLineId = null;
        ctx.SelectedEntityIds.Clear();
        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        Guid? hovered = EntityHitTester.HitTestCurve(e.WorldPos, ctx, entity => entity is LineEntity);
        if (ctx.HoveredEntityId != hovered)
        {
            ctx.HoveredEntityId = hovered;
            ctx.Invalidate();
        }
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }
    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx)
    {
        if (e.Key == "Escape") { _firstLineId = null; ctx.Invalidate(); }
    }
    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}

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
            _targetEntityId = null;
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

    private static int DetermineSideSign(CadDocument doc, Guid entityId, Vec2 pick)
    {
        return doc.GetEntity(entityId) switch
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
        if (e.Key == "Escape") { _sourceIds.Clear(); ctx.Invalidate(); }
    }
    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}
