using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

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
            TryHandleEscape(ctx);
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

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_firstLineId.HasValue) return false;
        _firstLineId = null;
        ctx.SelectedEntityIds.Clear();
        ctx.DocumentMutated();
        ctx.Invalidate();
        return true;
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
        if (e.Key == "Escape")
        {
            TryHandleEscape(ctx);
            ctx.Invalidate();
        }
    }

    public bool TryHandleEscape(ToolContext ctx)
    {
        if (!_firstLineId.HasValue) return false;
        _firstLineId = null;
        ctx.SelectedEntityIds.Clear();
        ctx.DocumentMutated();
        ctx.Invalidate();
        return true;
    }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx) { }
}
