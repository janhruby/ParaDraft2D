namespace ParaDraft.Core;

public enum SnapGlyphKind
{
    None,
    Endpoint,
    Center,
    Midpoint,
    Quadrant,
    Intersection,
    Tangent,
    Perpendicular,
    PointOnCurve,
    Alignment,
    Grid
}

public enum SelectionBoxMode
{
    Window,
    Crossing
}

/// <summary>
/// Toolkit-agnostic overlay drawing contract shared by interactive tools and the viewport renderer.
/// </summary>
public interface IRenderOverlay
{
    void DrawPreviewLine(Vec2 a, Vec2 b, bool isConstruction = false);
    void DrawPreviewCircle(Vec2 center, double radius, bool isConstruction = false);
    void DrawPreviewArc(Vec2 center, double radius, Vec2 start, Vec2 endPoint, bool isCcw, bool isConstruction = false);
    void DrawPreviewPoint(Vec2 position);
    void DrawGuideLine(Vec2 a, Vec2 b);
    void DrawSnapGlyph(Vec2 worldPos, SnapGlyphKind kind, string? label = null);
    void DrawSelectionBox(Vec2 screenStart, Vec2 screenEnd, SelectionBoxMode mode);
    void DrawHudBadge(Vec2 worldPos, string text, bool isFocused);
}
