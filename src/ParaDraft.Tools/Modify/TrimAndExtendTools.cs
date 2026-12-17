using ParaDraft.Core;
using ParaDraft.Document;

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
