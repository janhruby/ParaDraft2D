using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Tools.Modify;

namespace ParaDraft.Tools;

[Flags]
public enum ToolModifiers
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4
}

public enum ToolMouseButton
{
    None,
    Left,
    Middle,
    Right
}

public sealed record ToolPointerEvent(
    Vec2 ScreenPos,
    Vec2 WorldPos,
    ToolMouseButton Button,
    ToolModifiers Modifiers,
    int ClickCount = 1
);

public sealed record ToolKeyEvent(
    string Key,
    string? Text = null,
    ToolModifiers Modifiers = ToolModifiers.None
);

public sealed class ToolContext
{
    public ToolContext(DocumentSession session)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
        ActiveLayerId = session.Document.Layers.FirstOrDefault()?.Id ?? Guid.Empty;
    }

    public DocumentSession Session { get; }
    public CadDocument Document => Session.Document;
    public CameraState Camera { get; set; } = new(0.0, 0.0, 4.0);
    public double ViewportWidth { get; set; } = 1280.0;
    public double ViewportHeight { get; set; } = 720.0;
    public Guid ActiveLayerId { get; set; }
    public bool IsConstructionMode { get; set; }
    public HashSet<Guid> SelectedEntityIds { get; } = [];
    public Guid? HoveredEntityId { get; set; }
    public HashSet<Guid> SelectedConstraintIds { get; } = [];
    public Guid? HoveredConstraintId { get; set; }
    public SnapEngine SnapEngine { get; } = new();
    public InlineHudState Hud { get; } = new();
    public ToolOptions Options { get; } = new();
    public Action? RequestInvalidate { get; set; }
    public Action? NotifyDocumentMutated { get; set; }
    public Action<string>? NotifyStatus { get; set; }

    public void Invalidate() => RequestInvalidate?.Invoke();
    public void DocumentMutated() => NotifyDocumentMutated?.Invoke();
    public void ReportStatus(string message) => NotifyStatus?.Invoke(message);
}

public sealed class ToolOptions
{
    public string FilletRadiusExpr { get; set; } = "5 mm";
    public ChamferMode ChamferMode { get; set; } = ChamferMode.Equal;
    public string ChamferDistance1Expr { get; set; } = "5 mm";
    public string ChamferDistance2OrAngleExpr { get; set; } = "5 mm";
    public string OffsetDistanceExpr { get; set; } = "5 mm";
    public bool AutoDimensionKind { get; set; } = true;
    public ConstraintKind DimensionKindOverride { get; set; } = ConstraintKind.Distance;
    public bool DimensionIsDriving { get; set; } = true;
    public string DimensionExpression { get; set; } = string.Empty;
    public string AnnotationText { get; set; } = "Note";
    public double AnnotationFontSizeMm { get; set; } = 3.5;
    public bool AnnotationHasBorder { get; set; }
    public bool AnnotationUseDot { get; set; }
    public int PolygonSides { get; set; } = 6;
    public Guid? CalibrateImageId { get; set; }
    public string CalibrateDistanceExpr { get; set; } = "50 mm";
}

public interface ITool
{
    string Id { get; }
    string DisplayName { get; }
    void OnActivate(ToolContext ctx);
    void OnDeactivate(ToolContext ctx);
    void OnPointerDown(ToolPointerEvent e, ToolContext ctx);
    void OnPointerMove(ToolPointerEvent e, ToolContext ctx);
    void OnPointerUp(ToolPointerEvent e, ToolContext ctx);
    void OnKeyDown(ToolKeyEvent e, ToolContext ctx);
    bool TryHandleEscape(ToolContext ctx) => false;
    void RenderOverlay(IRenderOverlay overlay, ToolContext ctx);
}
