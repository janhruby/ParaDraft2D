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
        Dictionary<Guid, Layer> layersById)
    {
        using var font = new SKFont { Size = 10f };
        using var bgPaint = new SKPaint { Color = theme.BadgeBackground, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var textPaint = new SKPaint { Color = theme.BadgeText, IsAntialias = true };

        foreach (ConstraintDefinition c in doc.Constraints)
        {
            if (c.IsDimensional || c.EntityIds.Count == 0) continue;

            string? glyph = c.Kind switch
            {
                ConstraintKind.Horizontal => "H",
                ConstraintKind.Vertical => "V",
                ConstraintKind.Parallel => "||",
                ConstraintKind.Perpendicular => "⊥",
                ConstraintKind.Tangent => "T",
                ConstraintKind.Equal => "=",
                ConstraintKind.Concentric => "◎",
                ConstraintKind.Midpoint => "M",
                ConstraintKind.Symmetric => "S",
                ConstraintKind.Fix => "Fix",
                _ => null
            };
            if (glyph is null) continue;

            SketchEntity? primary = doc.GetEntity(c.EntityIds[0]);
            if (primary is null) continue;
            if (layersById.TryGetValue(primary.LayerId, out Layer? layer) && !layer.IsVisible) continue;

            Vec2 anchor = GetEntityAnchor(doc, primary);
            Vec2 s = camera.WorldToScreen(anchor, width, height);
            var rect = SKRect.Create((float)s.X + 4f, (float)s.Y - 18f, glyph.Length * 7f + 8f, 15f);
            canvas.DrawRoundRect(rect, 3f, 3f, bgPaint);
            canvas.DrawText(glyph, rect.Left + 4f, rect.Bottom - 3.5f, SKTextAlign.Left, font, textPaint);
        }
    }

    private static void DrawDimensions(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        SolveResult? solveResult,
        CameraState camera,
        RenderTheme theme)
    {
        using var font = new SKFont { Size = 11.5f };
        using var linePaint = new SKPaint { Color = theme.DimensionColor.WithAlpha(190), StrokeWidth = 1f, IsAntialias = true };
        using var textPaint = new SKPaint { Color = theme.DimensionColor, IsAntialias = true };

        foreach (ConstraintDefinition c in doc.Constraints)
        {
            if (!c.IsDimensional || c.EntityIds.Count == 0) continue;

            if (c.EntityIds.Count >= 2 &&
                doc.GetPoint(c.EntityIds[0]) is { } p1 &&
                doc.GetPoint(c.EntityIds[1]) is { } p2)
            {
                Vec2 w1 = new(p1.X, p1.Y);
                Vec2 w2 = new(p2.X, p2.Y);
                Vec2 s1 = camera.WorldToScreen(w1, width, height);
                Vec2 s2 = camera.WorldToScreen(w2, width, height);
                Vec2 offsetDir = (w2 - w1).Normalized().Perpendicular();
                Vec2 off = new(c.LabelOffsetX, c.LabelOffsetY);
                if (off.LengthSquared < 1e-6) off = offsetDir * 6.0 / Math.Max(camera.ZoomPxPerMm, 0.1);
                Vec2 d1 = camera.WorldToScreen(w1 + off, width, height);
                Vec2 d2 = camera.WorldToScreen(w2 + off, width, height);
                canvas.DrawLine((float)s1.X, (float)s1.Y, (float)d1.X, (float)d1.Y, linePaint);
                canvas.DrawLine((float)s2.X, (float)s2.Y, (float)d2.X, (float)d2.Y, linePaint);
                canvas.DrawLine((float)d1.X, (float)d1.Y, (float)d2.X, (float)d2.Y, linePaint);
            }

            Vec2 midWorld = GetDimensionMidpoint(doc, c);
            Vec2 labelWorld = new(midWorld.X + c.LabelOffsetX, midWorld.Y + c.LabelOffsetY + 6.0 / Math.Max(camera.ZoomPxPerMm, 0.1));
            Vec2 sLabel = camera.WorldToScreen(labelWorld, width, height);

            string formatted = DimensionFormatter.Format(c, doc, solveResult);
            canvas.DrawText(formatted, (float)sLabel.X, (float)sLabel.Y, SKTextAlign.Center, font, textPaint);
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

    private static Vec2 GetEntityAnchor(CadDocument doc, SketchEntity entity) => entity switch
    {
        PointEntity p => new Vec2(p.X, p.Y),
        LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b =>
            Vec2.Lerp(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y), 0.5),
        CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp =>
            new Vec2(cp.X + c.Radius, cp.Y),
        ArcEntity a when doc.GetPoint(a.StartPointId) is { } sp && doc.GetPoint(a.EndPointId) is { } ep =>
            Vec2.Lerp(new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y), 0.5),
        _ => Vec2.Zero
    };

    private static Vec2 GetDimensionMidpoint(CadDocument doc, ConstraintDefinition c)
    {
        if (c.EntityIds.Count >= 2 &&
            doc.GetPoint(c.EntityIds[0]) is { } p1 &&
            doc.GetPoint(c.EntityIds[1]) is { } p2)
        {
            return Vec2.Lerp(new Vec2(p1.X, p1.Y), new Vec2(p2.X, p2.Y), 0.5);
        }
        SketchEntity? first = doc.GetEntity(c.EntityIds[0]);
        return first is not null ? GetEntityAnchor(doc, first) : Vec2.Zero;
    }
}
