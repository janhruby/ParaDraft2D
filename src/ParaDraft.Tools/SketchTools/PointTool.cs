using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.SketchTools;

public sealed class PointTool : ITool
{
    private SnapResult _lastSnap = SnapResult.None(Vec2.Zero);

    public string Id => "point";
    public string DisplayName => "Point";

    public void OnActivate(ToolContext ctx) => ctx.Hud.Clear();
    public void OnDeactivate(ToolContext ctx) { }

    public void OnPointerDown(ToolPointerEvent e, ToolContext ctx)
    {
        if (e.Button != ToolMouseButton.Left) return;

        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _lastSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);

        var pt = new PointEntity
        {
            LayerId = ctx.ActiveLayerId,
            X = _lastSnap.Position.X,
            Y = _lastSnap.Position.Y,
            IsConstruction = ctx.IsConstructionMode
        };

        ctx.Session.History.BeginTransaction("Create Point");
        ctx.Session.History.Execute(new AddEntitiesCommand([pt], "Create Point"));
        SnapEngine.EmitSnapAutoConstraints(ctx.Session, pt.Id, _lastSnap);
        ctx.Session.History.Commit();

        ctx.DocumentMutated();
        ctx.Invalidate();
    }

    public void OnPointerMove(ToolPointerEvent e, ToolContext ctx)
    {
        bool suppress = e.Modifiers.HasFlag(ToolModifiers.Control);
        _lastSnap = ctx.SnapEngine.Evaluate(e.WorldPos, ctx.Camera, ctx.Document, suppressSnaps: suppress);
        ctx.Invalidate();
    }

    public void OnPointerUp(ToolPointerEvent e, ToolContext ctx) { }
    public void OnKeyDown(ToolKeyEvent e, ToolContext ctx) { }

    public void RenderOverlay(IRenderOverlay overlay, ToolContext ctx)
    {
        overlay.DrawPreviewPoint(_lastSnap.Position);
        if (_lastSnap.GuideStart is { } gs && _lastSnap.GuideEnd is { } ge)
        {
            overlay.DrawGuideLine(gs, ge);
        }
        overlay.DrawSnapGlyph(_lastSnap.Position, _lastSnap.Kind, _lastSnap.Label);
    }
}
