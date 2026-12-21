namespace ParaDraft.Core;

/// <summary>
/// Maps between right-handed world space (mm, +Y up) and screen space (px, +Y down).
/// </summary>
public readonly record struct CameraState(double PanX, double PanY, double ZoomPxPerMm)
{
    public Vec2 WorldToScreen(Vec2 w, double viewportWidth, double viewportHeight) =>
        new(
            (w.X - PanX) * ZoomPxPerMm + viewportWidth * 0.5,
            viewportHeight * 0.5 - (w.Y - PanY) * ZoomPxPerMm
        );

    public Vec2 ScreenToWorld(Vec2 s, double viewportWidth, double viewportHeight) =>
        new(
            (s.X - viewportWidth * 0.5) / ZoomPxPerMm + PanX,
            (viewportHeight * 0.5 - s.Y) / ZoomPxPerMm + PanY
        );

    public double ScreenLengthToWorld(double pixels) => pixels / ZoomPxPerMm;
}
