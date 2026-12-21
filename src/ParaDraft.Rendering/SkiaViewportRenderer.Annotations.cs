using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.Rendering;

public static partial class SkiaViewportRenderer
{
    private static void DrawConstraintBadges(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        RenderTheme theme,
        RenderOptions options)
    {
        using var font = new SKFont { Size = 10f };
        using var bgPaint = new SKPaint { Color = theme.BadgeBackground, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var selectedBgPaint = new SKPaint { Color = new SKColor(0x1B, 0x3B, 0x5A, 0xEA), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var borderPaint = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true };
        using var textPaint = new SKPaint { Color = theme.BadgeText, IsAntialias = true };
        using var selectedTextPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        List<ConstraintBadgePlacement> badges = ConstraintVisualLayout.ComputeBadgePlacements(doc, camera, width, height);
        foreach (ConstraintBadgePlacement b in badges)
        {
            bool isSelected = options.SelectedConstraintIds.Contains(b.Constraint.Id);
            bool isHovered = options.HoveredConstraintId == b.Constraint.Id;

            var rect = SKRect.Create((float)b.Left, (float)b.Top, (float)b.Width, (float)b.Height);
            canvas.DrawRoundRect(rect, 3f, 3f, isSelected ? selectedBgPaint : bgPaint);

            if (isSelected || isHovered)
            {
                borderPaint.Color = isSelected ? theme.Selected : theme.Hovered;
                borderPaint.StrokeWidth = isSelected ? 1.8f : 1.2f;
                canvas.DrawRoundRect(rect, 3f, 3f, borderPaint);
            }

            canvas.DrawText(
                b.Glyph,
                rect.Left + 4f,
                rect.Bottom - 3.5f,
                SKTextAlign.Left,
                font,
                isSelected ? selectedTextPaint : textPaint);
        }
    }

    private static void DrawDimensions(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        SolveResult? solveResult,
        CameraState camera,
        RenderTheme theme,
        RenderOptions options)
    {
        using var font = new SKFont { Size = 11.5f };
        using var linePaint = new SKPaint { IsAntialias = true };
        using var textPaint = new SKPaint { IsAntialias = true };
        using var highlightBg = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        using var highlightBorder = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true };

        List<DimensionVisualLayout> dims = ConstraintVisualLayout.ComputeDimensionLayouts(doc, solveResult, camera, width, height);
        foreach (DimensionVisualLayout d in dims)
        {
            bool isSelected = options.SelectedConstraintIds.Contains(d.Constraint.Id);
            bool isHovered = options.HoveredConstraintId == d.Constraint.Id;

            SKColor color = isSelected
                ? theme.Selected
                : isHovered
                    ? theme.Hovered
                    : theme.DimensionColor;

            linePaint.Color = isSelected || isHovered ? color : color.WithAlpha(190);
            linePaint.StrokeWidth = isSelected ? 2.0f : isHovered ? 1.5f : 1.0f;

            if (d.Ext1StartScreen is { } s1 &&
                d.Ext2StartScreen is { } s2 &&
                d.DimLineStartScreen is { } d1 &&
                d.DimLineEndScreen is { } d2)
            {
                canvas.DrawLine((float)s1.X, (float)s1.Y, (float)d1.X, (float)d1.Y, linePaint);
                canvas.DrawLine((float)s2.X, (float)s2.Y, (float)d2.X, (float)d2.Y, linePaint);
                canvas.DrawLine((float)d1.X, (float)d1.Y, (float)d2.X, (float)d2.Y, linePaint);
            }

            if (isSelected || isHovered)
            {
                var pill = SKRect.Create((float)d.LabelLeft, (float)d.LabelTop, (float)d.LabelWidth, (float)d.LabelHeight);
                highlightBg.Color = isSelected
                    ? new SKColor(0x1B, 0x3B, 0x5A, 0xEB)
                    : theme.BadgeBackground;
                highlightBorder.Color = color;
                highlightBorder.StrokeWidth = isSelected ? 1.6f : 1.1f;
                canvas.DrawRoundRect(pill, 4f, 4f, highlightBg);
                canvas.DrawRoundRect(pill, 4f, 4f, highlightBorder);
            }

            textPaint.Color = isSelected ? SKColors.White : color;
            canvas.DrawText(d.FormattedText, (float)d.LabelScreen.X, (float)d.LabelScreen.Y, SKTextAlign.Center, font, textPaint);
        }
    }

    private static void DrawNonConstraintAnnotations(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        RenderTheme theme,
        Dictionary<Guid, Layer> layersById)
    {
        using var paint = new SKPaint { Color = theme.TextColor, StrokeWidth = 1.1f, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var fillPaint = new SKPaint { Color = theme.TextColor, IsAntialias = true, Style = SKPaintStyle.Fill };
        using var centerDash = SKPathEffect.CreateDash([10f, 3f, 3f, 3f], 0f);
        using var centerPaint = new SKPaint
        {
            Color = theme.DimensionColor,
            StrokeWidth = 1.0f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            PathEffect = centerDash
        };

        foreach (AnnotationEntity ann in doc.Annotations)
        {
            if (layersById.TryGetValue(ann.LayerId, out Layer? layer) && !layer.IsVisible) continue;

            switch (ann)
            {
                case TextNote note:
                    DrawTextNote(canvas, width, height, camera, note, paint, fillPaint);
                    break;
                case LeaderCallout leader when leader.Points.Count >= 2:
                    DrawLeaderCallout(canvas, width, height, camera, leader, paint, fillPaint);
                    break;
                case CenterMark cm:
                    DrawCenterMark(canvas, width, height, doc, camera, cm, centerPaint);
                    break;
                case CenterLine cl:
                    DrawCenterLine(canvas, width, height, doc, camera, cl, centerPaint);
                    break;
            }
        }
    }

    private static void DrawTextNote(
        SKCanvas canvas,
        float width,
        float height,
        CameraState camera,
        TextNote note,
        SKPaint borderPaint,
        SKPaint fillPaint)
    {
        Vec2 s = camera.WorldToScreen(new Vec2(note.X, note.Y), width, height);
        float pxSize = Math.Max(8f, (float)(note.FontSizeMm * camera.ZoomPxPerMm));
        using var font = new SKFont { Size = pxSize };
        SKTextAlign align = note.Alignment switch
        {
            TextAlignment.Center => SKTextAlign.Center,
            TextAlignment.Right => SKTextAlign.Right,
            _ => SKTextAlign.Left
        };

        string[] lines = note.Text.Replace("\r\n", "\n").Split('\n');
        canvas.Save();
        if (Math.Abs(note.RotationDeg) > 1e-6)
        {
            canvas.RotateDegrees(-(float)note.RotationDeg, (float)s.X, (float)s.Y);
        }

        float lineHeight = pxSize * 1.25f;
        float maxW = 0f;
        for (int i = 0; i < lines.Length; i++)
        {
            maxW = Math.Max(maxW, font.MeasureText(lines[i]));
            canvas.DrawText(lines[i], (float)s.X, (float)s.Y + i * lineHeight, align, font, fillPaint);
        }

        if (note.HasBorder)
        {
            float boxX = align == SKTextAlign.Center ? (float)s.X - maxW * 0.5f - 4f
                : align == SKTextAlign.Right ? (float)s.X - maxW - 4f
                : (float)s.X - 4f;
            var box = SKRect.Create(boxX, (float)s.Y - pxSize, maxW + 8f, lines.Length * lineHeight + 4f);
            canvas.DrawRect(box, borderPaint);
        }
        canvas.Restore();
    }

    private static void DrawLeaderCallout(
        SKCanvas canvas,
        float width,
        float height,
        CameraState camera,
        LeaderCallout leader,
        SKPaint linePaint,
        SKPaint fillPaint)
    {
        for (int i = 0; i < leader.Points.Count - 1; i++)
        {
            Vec2 sa = camera.WorldToScreen(new Vec2(leader.Points[i].X, leader.Points[i].Y), width, height);
            Vec2 sb = camera.WorldToScreen(new Vec2(leader.Points[i + 1].X, leader.Points[i + 1].Y), width, height);
            canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, linePaint);
        }

        Vec2 pHead = camera.WorldToScreen(new Vec2(leader.Points[0].X, leader.Points[0].Y), width, height);
        if (leader.UseDotTerminator)
        {
            canvas.DrawCircle((float)pHead.X, (float)pHead.Y, 3f, fillPaint);
        }
        else
        {
            Vec2 pNext = camera.WorldToScreen(new Vec2(leader.Points[1].X, leader.Points[1].Y), width, height);
            Vec2 d = (pNext - pHead).Normalized();
            Vec2 n = d.Perpendicular();
            Vec2 w1 = pHead + d * 8f + n * 3.5f;
            Vec2 w2 = pHead + d * 8f - n * 3.5f;
            canvas.DrawLine((float)pHead.X, (float)pHead.Y, (float)w1.X, (float)w1.Y, linePaint);
            canvas.DrawLine((float)pHead.X, (float)pHead.Y, (float)w2.X, (float)w2.Y, linePaint);
        }

        Vec2 tail = camera.WorldToScreen(new Vec2(leader.Points[^1].X, leader.Points[^1].Y), width, height);
        float pxSize = Math.Max(9f, (float)(leader.FontSizeMm * camera.ZoomPxPerMm));
        using var font = new SKFont { Size = pxSize };
        string[] lines = leader.Text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            canvas.DrawText(lines[i], (float)tail.X + 4f, (float)tail.Y - 4f + i * pxSize * 1.2f, SKTextAlign.Left, font, fillPaint);
        }
    }

    private static void DrawCenterMark(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        CenterMark cm,
        SKPaint centerPaint)
    {
        SketchEntity? target = doc.GetEntity(cm.TargetCurveId);
        (PointEntity? center, double radius) = target switch
        {
            CircleEntity c => (doc.GetPoint(c.CenterPointId), c.Radius),
            ArcEntity a => (doc.GetPoint(a.CenterPointId), a.Radius),
            _ => (null, 0.0)
        };
        if (center is null) return;

        Vec2 sc = camera.WorldToScreen(new Vec2(center.X, center.Y), width, height);
        const float crossPx = 5f;
        canvas.DrawLine((float)sc.X - crossPx, (float)sc.Y, (float)sc.X + crossPx, (float)sc.Y, centerPaint);
        canvas.DrawLine((float)sc.X, (float)sc.Y - crossPx, (float)sc.X, (float)sc.Y + crossPx, centerPaint);

        if (!cm.ShowExtensionLines || radius <= Tolerances.GeoEps) return;

        float gapPx = (float)(cm.GapMm * camera.ZoomPxPerMm);
        float extPx = (float)((radius + cm.ExtensionMm) * camera.ZoomPxPerMm);
        if (extPx <= crossPx + gapPx) return;

        float inner = crossPx + gapPx;
        canvas.DrawLine((float)sc.X + inner, (float)sc.Y, (float)sc.X + extPx, (float)sc.Y, centerPaint);
        canvas.DrawLine((float)sc.X - inner, (float)sc.Y, (float)sc.X - extPx, (float)sc.Y, centerPaint);
        canvas.DrawLine((float)sc.X, (float)sc.Y + inner, (float)sc.X, (float)sc.Y + extPx, centerPaint);
        canvas.DrawLine((float)sc.X, (float)sc.Y - inner, (float)sc.X, (float)sc.Y - extPx, centerPaint);
    }

    private static void DrawCenterLine(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        CenterLine cl,
        SKPaint centerPaint)
    {
        if (doc.GetEntity(cl.FirstEntityId) is not LineEntity l1 ||
            doc.GetEntity(cl.SecondEntityId) is not LineEntity l2 ||
            doc.GetPoint(l1.StartPointId) is not { } a1 || doc.GetPoint(l1.EndPointId) is not { } b1 ||
            doc.GetPoint(l2.StartPointId) is not { } a2 || doc.GetPoint(l2.EndPointId) is not { } b2)
        {
            return;
        }

        Vec2 p1a = new(a1.X, a1.Y);
        Vec2 p1b = new(b1.X, b1.Y);
        Vec2 p2a = new(a2.X, a2.Y);
        Vec2 p2b = new(b2.X, b2.Y);
        if ((p1b - p1a).Dot(p2b - p2a) < 0)
        {
            (p2a, p2b) = (p2b, p2a);
        }
        Vec2 midA = Vec2.Lerp(p1a, p2a, 0.5);
        Vec2 midB = Vec2.Lerp(p1b, p2b, 0.5);
        Vec2 dir = (midB - midA).Normalized();
        Vec2 sa = camera.WorldToScreen(midA - dir * cl.ExtensionMm, width, height);
        Vec2 sb = camera.WorldToScreen(midB + dir * cl.ExtensionMm, width, height);
        canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, centerPaint);
    }
}
