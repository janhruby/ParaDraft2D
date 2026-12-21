using ParaDraft.Core;
using SkiaSharp;

namespace ParaDraft.Rendering;

public sealed class SkiaRenderOverlay(
    SKCanvas canvas,
    CameraState camera,
    float width,
    float height,
    RenderTheme theme) : IRenderOverlay
{
    public void DrawPreviewLine(Vec2 a, Vec2 b, bool isConstruction = false)
    {
        Vec2 sa = camera.WorldToScreen(a, width, height);
        Vec2 sb = camera.WorldToScreen(b, width, height);

        using var paint = new SKPaint
        {
            Color = (isConstruction ? theme.Construction : theme.Selected).WithAlpha(210),
            StrokeWidth = 1.6f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            PathEffect = isConstruction ? SKPathEffect.CreateDash([6f, 4f], 0f) : null
        };
        canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, paint);
    }

    public void DrawPreviewCircle(Vec2 center, double radius, bool isConstruction = false)
    {
        Vec2 sc = camera.WorldToScreen(center, width, height);
        float sr = (float)(radius * camera.ZoomPxPerMm);
        if (sr <= 0.1f) return;

        using var paint = new SKPaint
        {
            Color = (isConstruction ? theme.Construction : theme.Selected).WithAlpha(210),
            StrokeWidth = 1.6f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            PathEffect = isConstruction ? SKPathEffect.CreateDash([6f, 4f], 0f) : null
        };
        canvas.DrawCircle((float)sc.X, (float)sc.Y, sr, paint);
    }

    public void DrawPreviewArc(Vec2 center, double radius, Vec2 start, Vec2 endPoint, bool isCcw, bool isConstruction = false)
    {
        Vec2 sc = camera.WorldToScreen(center, width, height);
        float sr = (float)(radius * camera.ZoomPxPerMm);
        if (sr <= 0.1f) return;

        double startAng = (start - center).Angle();
        double endAng = (endPoint - center).Angle();
        double sweepWorld = Geometry2D.GetArcSweepRadians(startAng, endAng, isCcw);
        if (sweepWorld <= Tolerances.AngleEps) return;

        float startDegScreen = -(float)UnitConverter.RadiansToDegrees(startAng);
        float sweepDegScreen = isCcw
            ? -(float)UnitConverter.RadiansToDegrees(sweepWorld)
            : (float)UnitConverter.RadiansToDegrees(sweepWorld);

        var oval = new SKRect((float)sc.X - sr, (float)sc.Y - sr, (float)sc.X + sr, (float)sc.Y + sr);
        using var path = new SKPath();
        path.AddArc(oval, startDegScreen, sweepDegScreen);

        using var paint = new SKPaint
        {
            Color = (isConstruction ? theme.Construction : theme.Selected).WithAlpha(210),
            StrokeWidth = 1.6f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            PathEffect = isConstruction ? SKPathEffect.CreateDash([6f, 4f], 0f) : null
        };
        canvas.DrawPath(path, paint);
    }

    public void DrawPreviewPoint(Vec2 position)
    {
        Vec2 s = camera.WorldToScreen(position, width, height);
        using var paint = new SKPaint
        {
            Color = theme.Selected,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };
        canvas.DrawCircle((float)s.X, (float)s.Y, 3.5f, paint);
    }

    public void DrawGuideLine(Vec2 a, Vec2 b)
    {
        Vec2 sa = camera.WorldToScreen(a, width, height);
        Vec2 sb = camera.WorldToScreen(b, width, height);
        using var paint = new SKPaint
        {
            Color = theme.InferenceGuide.WithAlpha(200),
            StrokeWidth = 1.2f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            PathEffect = SKPathEffect.CreateDash([5f, 4f], 0f)
        };
        canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, paint);
    }

    public void DrawSnapGlyph(Vec2 worldPos, SnapGlyphKind kind, string? label = null)
    {
        if (kind == SnapGlyphKind.None) return;

        Vec2 s = camera.WorldToScreen(worldPos, width, height);
        float x = (float)s.X;
        float y = (float)s.Y;

        using var paint = new SKPaint
        {
            Color = theme.SnapGlyph,
            StrokeWidth = 1.8f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        };

        const float r = 5.5f;
        switch (kind)
        {
            case SnapGlyphKind.Endpoint:
                canvas.DrawRect(x - r, y - r, r * 2f, r * 2f, paint);
                break;
            case SnapGlyphKind.Center:
                canvas.DrawCircle(x, y, r, paint);
                canvas.DrawLine(x - r - 2, y, x + r + 2, y, paint);
                canvas.DrawLine(x, y - r - 2, x, y + r + 2, paint);
                break;
            case SnapGlyphKind.Midpoint:
                using (var path = new SKPath())
                {
                    path.MoveTo(x, y - r);
                    path.LineTo(x + r, y + r);
                    path.LineTo(x - r, y + r);
                    path.Close();
                    canvas.DrawPath(path, paint);
                }
                break;
            case SnapGlyphKind.Quadrant:
            case SnapGlyphKind.Intersection:
                using (var path = new SKPath())
                {
                    path.MoveTo(x, y - r);
                    path.LineTo(x + r, y);
                    path.LineTo(x, y + r);
                    path.LineTo(x - r, y);
                    path.Close();
                    canvas.DrawPath(path, paint);
                }
                break;
            default:
                canvas.DrawCircle(x, y, r, paint);
                break;
        }

        if (!string.IsNullOrEmpty(label))
        {
            using var font = new SKFont { Size = 11f };
            using var textPaint = new SKPaint { Color = theme.SnapGlyph, IsAntialias = true };
            canvas.DrawText(label, x + 9f, y - 8f, SKTextAlign.Left, font, textPaint);
        }
    }

    public void DrawSelectionBox(Vec2 screenStart, Vec2 screenEnd, SelectionBoxMode mode)
    {
        float x = (float)Math.Min(screenStart.X, screenEnd.X);
        float y = (float)Math.Min(screenStart.Y, screenEnd.Y);
        float w = (float)Math.Abs(screenEnd.X - screenStart.X);
        float h = (float)Math.Abs(screenEnd.Y - screenStart.Y);
        var rect = SKRect.Create(x, y, w, h);

        SKColor baseColor = mode == SelectionBoxMode.Window ? theme.Selected : theme.SnapGlyph;

        using var fillPaint = new SKPaint
        {
            Color = baseColor.WithAlpha(35),
            Style = SKPaintStyle.Fill
        };
        canvas.DrawRect(rect, fillPaint);

        using var strokePaint = new SKPaint
        {
            Color = baseColor,
            StrokeWidth = 1.4f,
            Style = SKPaintStyle.Stroke,
            PathEffect = mode == SelectionBoxMode.Crossing ? SKPathEffect.CreateDash([5f, 4f], 0f) : null
        };
        canvas.DrawRect(rect, strokePaint);
    }

    public void DrawHudBadge(Vec2 worldPos, string text, bool isFocused)
    {
        bool hasError = text.StartsWith('!');
        string display = hasError ? text[1..] : text;
        if (isFocused)
        {
            display += "|";
        }

        Vec2 s = camera.WorldToScreen(worldPos, width, height);
        using var font = new SKFont { Size = 12.5f };
        float textWidth = font.MeasureText(display);
        const float padX = 7f;
        const float boxH = 22f;

        float bx = (float)s.X + 12f;
        float by = (float)s.Y - 28f;
        var rect = SKRect.Create(bx, by, textWidth + padX * 2f, boxH);

        using var bgPaint = new SKPaint
        {
            Color = theme.BadgeBackground,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };
        canvas.DrawRoundRect(rect, 4f, 4f, bgPaint);

        using var borderPaint = new SKPaint
        {
            Color = hasError ? theme.Conflicting : (isFocused ? theme.Selected : theme.BadgeBorder),
            StrokeWidth = (isFocused || hasError) ? 1.8f : 1.0f,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };
        canvas.DrawRoundRect(rect, 4f, 4f, borderPaint);

        using var textPaint = new SKPaint
        {
            Color = hasError ? theme.Conflicting : theme.BadgeText,
            IsAntialias = true
        };
        canvas.DrawText(display, bx + padX, by + 15.5f, SKTextAlign.Left, font, textPaint);
    }
}
