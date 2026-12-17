using System.Collections.Concurrent;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.Rendering;

/// <summary>
/// Hardware-accelerated / headless SkiaSharp 2D CAD viewport renderer.
/// </summary>
public static class SkiaViewportRenderer
{
    private static readonly ConcurrentDictionary<string, SKImage?> ImageCache = new(StringComparer.Ordinal);
    public static void Render(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument document,
        SolveResult? solveResult,
        CameraState camera,
        RenderOptions options,
        Action<IRenderOverlay>? drawToolOverlay = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);

        RenderTheme theme = options.Theme;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        canvas.Save();
        canvas.ClipRect(SKRect.Create(0, 0, width, height));
        using (var bgPaint = new SKPaint { Color = theme.CanvasBackground, Style = SKPaintStyle.Fill })
        {
            canvas.DrawRect(0, 0, width, height, bgPaint);
        }

        if (options.ShowGrid)
        {
            DrawAdaptiveGrid(canvas, width, height, camera, document.Grid, theme);
        }

        var layersById = document.Layers.ToDictionary(l => l.Id);
        if (!options.IsCamView)
        {
            DrawOriginAxes(canvas, width, height, camera, theme);
            DrawPaperSheets(canvas, width, height, document, camera, theme);
            DrawReferenceImages(canvas, width, height, document, camera, layersById);
            DrawHatchRegions(canvas, width, height, document, camera, theme);
        }
        DrawEntities(canvas, width, height, document, solveResult, camera, options, layersById);

        if (!options.IsCamView)
        {
            if (options.ShowConstraintBadges)
            {
                DrawConstraintBadges(canvas, width, height, document, camera, theme, layersById);
            }

            DrawDimensions(canvas, width, height, document, solveResult, camera, theme);
            DrawNonConstraintAnnotations(canvas, width, height, document, camera, theme, layersById);
        }

        if (drawToolOverlay is not null)
        {
            var overlay = new SkiaRenderOverlay(canvas, camera, width, height, theme);
            drawToolOverlay(overlay);
        }

        canvas.Restore();
    }

    private static void DrawAdaptiveGrid(
        SKCanvas canvas,
        float width,
        float height,
        CameraState camera,
        GridSettings grid,
        RenderTheme theme)
    {
        double baseStep = Math.Max(grid.MajorStepMm, 1e-3);
        double targetMinPx = 35.0;
        double majorMm = baseStep;
        while (majorMm * camera.ZoomPxPerMm < targetMinPx)
        {
            majorMm *= 2.0;
            if (majorMm * camera.ZoomPxPerMm < targetMinPx)
            {
                majorMm *= 2.5;
            }
            if (majorMm * camera.ZoomPxPerMm < targetMinPx)
            {
                majorMm *= 2.0;
            }
        }
        while (majorMm * camera.ZoomPxPerMm > 180.0 && majorMm > 0.1)
        {
            majorMm *= 0.5;
        }

        int subDivs = Math.Max(1, grid.Subdivisions);
        double minorMm = majorMm / subDivs;
        bool drawMinor = minorMm * camera.ZoomPxPerMm >= 8.0;

        Vec2 topLeft = camera.ScreenToWorld(new Vec2(0, 0), width, height);
        Vec2 bottomRight = camera.ScreenToWorld(new Vec2(width, height), width, height);
        double minX = Math.Min(topLeft.X, bottomRight.X);
        double maxX = Math.Max(topLeft.X, bottomRight.X);
        double minY = Math.Min(topLeft.Y, bottomRight.Y);
        double maxY = Math.Max(topLeft.Y, bottomRight.Y);

        if (drawMinor)
        {
            using var minorPaint = new SKPaint
            {
                Color = theme.GridMinor,
                StrokeWidth = 1f,
                IsAntialias = false
            };
            DrawGridLines(canvas, width, height, camera, minX, maxX, minY, maxY, minorMm, minorPaint);
        }

        using var majorPaint = new SKPaint
        {
            Color = theme.GridMajor,
            StrokeWidth = 1f,
            IsAntialias = false
        };
        DrawGridLines(canvas, width, height, camera, minX, maxX, minY, maxY, majorMm, majorPaint);
    }

    private static void DrawGridLines(
        SKCanvas canvas,
        float width,
        float height,
        CameraState camera,
        double minX,
        double maxX,
        double minY,
        double maxY,
        double stepMm,
        SKPaint paint)
    {
        double startX = Math.Floor(minX / stepMm) * stepMm;
        for (double wx = startX; wx <= maxX; wx += stepMm)
        {
            float sx = (float)camera.WorldToScreen(new Vec2(wx, 0), width, height).X;
            canvas.DrawLine(sx, 0, sx, height, paint);
        }

        double startY = Math.Floor(minY / stepMm) * stepMm;
        for (double wy = startY; wy <= maxY; wy += stepMm)
        {
            float sy = (float)camera.WorldToScreen(new Vec2(0, wy), width, height).Y;
            canvas.DrawLine(0, sy, width, sy, paint);
        }
    }

    private static void DrawOriginAxes(
        SKCanvas canvas,
        float width,
        float height,
        CameraState camera,
        RenderTheme theme)
    {
        Vec2 origin = camera.WorldToScreen(Vec2.Zero, width, height);
        float ox = (float)origin.X;
        float oy = (float)origin.Y;

        using var xPaint = new SKPaint { Color = theme.OriginAxisX, StrokeWidth = 1.2f };
        using var yPaint = new SKPaint { Color = theme.OriginAxisY, StrokeWidth = 1.2f };

        if (oy >= 0 && oy <= height)
        {
            canvas.DrawLine(0, oy, width, oy, xPaint);
        }
        if (ox >= 0 && ox <= width)
        {
            canvas.DrawLine(ox, 0, ox, height, yPaint);
        }
    }

    private static void DrawPaperSheets(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        RenderTheme theme)
    {
        foreach (PaperSheet sheet in doc.Sheets)
        {
            double paperToWorld = 1.0 / PaperSheetService.GetWorldToPaperScale(sheet);
            double wWorld = sheet.WidthMm * paperToWorld;
            double hWorld = sheet.HeightMm * paperToWorld;

            Vec2 p0 = camera.WorldToScreen(new Vec2(sheet.OriginX, sheet.OriginY + hWorld), width, height);
            Vec2 p1 = camera.WorldToScreen(new Vec2(sheet.OriginX + wWorld, sheet.OriginY), width, height);
            var rect = new SKRect((float)p0.X, (float)p0.Y, (float)p1.X, (float)p1.Y);

            using var bgPaint = new SKPaint { Color = theme.SheetPaper.WithAlpha(80), Style = SKPaintStyle.Fill };
            canvas.DrawRect(rect, bgPaint);

            using var borderPaint = new SKPaint
            {
                Color = theme.SheetBorder,
                StrokeWidth = 1.5f,
                Style = SKPaintStyle.Stroke
            };
            canvas.DrawRect(rect, borderPaint);

            // Inner margin box
            double mWorld = sheet.MarginMm * paperToWorld;
            Vec2 m0 = camera.WorldToScreen(new Vec2(sheet.OriginX + mWorld, sheet.OriginY + hWorld - mWorld), width, height);
            Vec2 m1 = camera.WorldToScreen(new Vec2(sheet.OriginX + wWorld - mWorld, sheet.OriginY + mWorld), width, height);
            var marginRect = new SKRect((float)m0.X, (float)m0.Y, (float)m1.X, (float)m1.Y);
            if (marginRect.Width > 10 && marginRect.Height > 10)
            {
                using var marginPaint = new SKPaint
                {
                    Color = theme.SheetBorder.WithAlpha(180),
                    StrokeWidth = 1f,
                    Style = SKPaintStyle.Stroke
                };
                canvas.DrawRect(marginRect, marginPaint);

                // TitleBlock bottom-right with all engineering fields
                float tbW = Math.Min(marginRect.Width * 0.48f, (float)(110.0 * paperToWorld * camera.ZoomPxPerMm));
                float tbH = Math.Min(marginRect.Height * 0.28f, (float)(38.0 * paperToWorld * camera.ZoomPxPerMm));
                if (tbW > 30f && tbH > 16f)
                {
                    var tbRect = new SKRect(marginRect.Right - tbW, marginRect.Bottom - tbH, marginRect.Right, marginRect.Bottom);
                    canvas.DrawRect(tbRect, marginPaint);
                    canvas.DrawLine(tbRect.Left, tbRect.Top + tbH * 0.45f, tbRect.Right, tbRect.Top + tbH * 0.45f, marginPaint);
                    canvas.DrawLine(tbRect.Left + tbW * 0.55f, tbRect.Top + tbH * 0.45f, tbRect.Left + tbW * 0.55f, tbRect.Bottom, marginPaint);

                    float fontSize = Math.Clamp(tbH * 0.22f, 7.5f, 12f);
                    using var font = new SKFont { Size = fontSize };
                    using var textPaint = new SKPaint { Color = theme.TextColor, IsAntialias = true };

                    string scaleText = PaperSheetService.GetScaleText(sheet);
                    string sheetIdx = PaperSheetService.GetSheetIndexText(doc, sheet);
                    canvas.DrawText(sheet.TitleBlock.Title, tbRect.Left + 5f, tbRect.Top + fontSize + 3f, SKTextAlign.Left, font, textPaint);

                    string meta1 = $"PN: {sheet.TitleBlock.PartNumber}  Rev: {sheet.TitleBlock.Revision}";
                    string meta2 = $"Scale {scaleText} | {sheetIdx} | {sheet.TitleBlock.Units}";
                    canvas.DrawText(meta1, tbRect.Left + 5f, tbRect.Top + tbH * 0.45f + fontSize + 2f, SKTextAlign.Left, font, textPaint);
                    canvas.DrawText(meta2, tbRect.Left + 5f, tbRect.Bottom - 4f, SKTextAlign.Left, font, textPaint);
                }
            }
        }
    }

    private static void DrawHatchRegions(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        RenderTheme theme)
    {
        foreach (HatchRegion hatch in doc.Annotations.OfType<HatchRegion>())
        {
            HatchGeometry geom = HatchLoopResolver.Resolve(doc, hatch);
            if (geom.Loops.Count == 0) continue;

            SKColor baseColor = SKColor.TryParse(hatch.ColorHex, out SKColor parsed)
                ? parsed
                : theme.FullyConstrained;
            byte alpha = (byte)Math.Clamp((int)(hatch.Opacity * 255), 25, 235);

            if (hatch.Pattern == HatchPattern.Solid)
            {
                using var path = BuildLoopsSkPath(geom.Loops, width, height, camera);
                using var fillPaint = new SKPaint
                {
                    Color = baseColor.WithAlpha(alpha),
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };
                canvas.DrawPath(path, fillPaint);
            }
            else if (hatch.Pattern is HatchPattern.Ansi31 or HatchPattern.Cross)
            {
                using var linePaint = new SKPaint
                {
                    Color = baseColor.WithAlpha(Math.Max(alpha, (byte)150)),
                    StrokeWidth = 1f,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                foreach (var (s, e) in geom.PatternLines)
                {
                    Vec2 ss = camera.WorldToScreen(s, width, height);
                    Vec2 se = camera.WorldToScreen(e, width, height);
                    canvas.DrawLine((float)ss.X, (float)ss.Y, (float)se.X, (float)se.Y, linePaint);
                }
            }
            else if (hatch.Pattern == HatchPattern.Dots)
            {
                using var dotPaint = new SKPaint
                {
                    Color = baseColor.WithAlpha(Math.Max(alpha, (byte)160)),
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };
                foreach (Vec2 dot in geom.PatternDots)
                {
                    Vec2 sd = camera.WorldToScreen(dot, width, height);
                    canvas.DrawCircle((float)sd.X, (float)sd.Y, 1.4f, dotPaint);
                }
            }
        }
    }

    private static SKPath BuildLoopsSkPath(
        IReadOnlyList<ClosedProfileLoop> loops,
        float width,
        float height,
        CameraState camera)
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        foreach (ClosedProfileLoop loop in loops)
        {
            if (loop.Segments.Count == 1 && loop.Segments[0] is ProfileFullCircle circle)
            {
                Vec2 sc = camera.WorldToScreen(circle.Center, width, height);
                float sr = (float)(circle.Radius * camera.ZoomPxPerMm);
                path.AddCircle((float)sc.X, (float)sc.Y, sr);
                continue;
            }

            bool started = false;
            foreach (ProfileCurve seg in loop.Segments)
            {
                if (seg is ProfileLineSegment line)
                {
                    Vec2 ss = camera.WorldToScreen(line.Start, width, height);
                    Vec2 se = camera.WorldToScreen(line.End, width, height);
                    if (!started)
                    {
                        path.MoveTo((float)ss.X, (float)ss.Y);
                        started = true;
                    }
                    path.LineTo((float)se.X, (float)se.Y);
                }
                else if (seg is ProfileArcSegment arc)
                {
                    Vec2 ss = camera.WorldToScreen(arc.Start, width, height);
                    if (!started)
                    {
                        path.MoveTo((float)ss.X, (float)ss.Y);
                        started = true;
                    }
                    Vec2 sc = camera.WorldToScreen(arc.Center, width, height);
                    float sr = (float)(arc.Radius * camera.ZoomPxPerMm);
                    double sAng = (arc.Start - arc.Center).Angle();
                    double eAng = (arc.End - arc.Center).Angle();
                    double sweepW = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCcw);
                    float sDeg = -(float)UnitConverter.RadiansToDegrees(sAng);
                    float sweepDeg = arc.IsCcw ? -(float)UnitConverter.RadiansToDegrees(sweepW) : (float)UnitConverter.RadiansToDegrees(sweepW);
                    path.ArcTo(new SKRect((float)sc.X - sr, (float)sc.Y - sr, (float)sc.X + sr, (float)sc.Y + sr), sDeg, sweepDeg, false);
                }
            }
            if (started)
            {
                path.Close();
            }
        }
        return path;
    }

    private static void DrawEntities(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        SolveResult? solveResult,
        CameraState camera,
        RenderOptions options,
        Dictionary<Guid, Layer> layersById)
    {
        RenderTheme theme = options.Theme;
        using var dashEffect = SKPathEffect.CreateDash([6f, 4f], 0f);

        foreach (SketchEntity entity in doc.Entities)
        {
            if (layersById.TryGetValue(entity.LayerId, out Layer? layer))
            {
                if (!layer.IsVisible) continue;
                if (options.IsCamView && (!layer.IsCamExportable || entity.IsConstruction)) continue;
            }
            else if (options.IsCamView && entity.IsConstruction)
            {
                continue;
            }

            if (entity is PointEntity)
            {
                continue; // Drawn on top after curves
            }

            bool isSelected = options.SelectedEntityIds.Contains(entity.Id);
            bool isHovered = options.HoveredEntityId == entity.Id;
            bool isHighlighted = options.HighlightedEntityIds.Contains(entity.Id);

            SKColor color = ResolveEntityColor(entity, solveResult, theme, isSelected, isHovered, isHighlighted);
            float strokePx = options.PrintLineweights && layer is not null
                ? Math.Max(1.0f, (float)(layer.LineWidthMm * camera.ZoomPxPerMm))
                : 1.6f;

            if (isSelected)
            {
                using var glowPaint = new SKPaint
                {
                    Color = theme.Selected.WithAlpha(75),
                    StrokeWidth = strokePx + 4f,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                DrawCurve(canvas, width, height, doc, camera, entity, glowPaint);
            }

            using var paint = new SKPaint
            {
                Color = color,
                StrokeWidth = strokePx,
                Style = SKPaintStyle.Stroke,
                IsAntialias = true,
                PathEffect = entity.IsConstruction ? dashEffect : null
            };
            DrawCurve(canvas, width, height, doc, camera, entity, paint);
        }

        if (options.ShowPoints && !options.IsCamView)
        {
            foreach (PointEntity pt in doc.Entities.OfType<PointEntity>())
            {
                if (layersById.TryGetValue(pt.LayerId, out Layer? layer) && !layer.IsVisible)
                {
                    continue;
                }

                bool isSelected = options.SelectedEntityIds.Contains(pt.Id);
                bool isHovered = options.HoveredEntityId == pt.Id;
                bool isHighlighted = options.HighlightedEntityIds.Contains(pt.Id);

                SKColor color = pt.IsOrigin
                    ? theme.FullyConstrained
                    : ResolveEntityColor(pt, solveResult, theme, isSelected, isHovered, isHighlighted);

                Vec2 s = camera.WorldToScreen(new Vec2(pt.X, pt.Y), width, height);
                using var paint = new SKPaint
                {
                    Color = color,
                    Style = SKPaintStyle.Fill,
                    IsAntialias = true
                };
                float r = pt.IsOrigin ? 4.0f : (isSelected || isHovered ? 4.2f : 2.8f);
                canvas.DrawCircle((float)s.X, (float)s.Y, r, paint);
            }
        }
    }

    private static void DrawCurve(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        SketchEntity entity,
        SKPaint paint)
    {
        switch (entity)
        {
            case LineEntity l:
            {
                PointEntity? a = doc.GetPoint(l.StartPointId);
                PointEntity? b = doc.GetPoint(l.EndPointId);
                if (a is null || b is null) return;
                Vec2 sa = camera.WorldToScreen(new Vec2(a.X, a.Y), width, height);
                Vec2 sb = camera.WorldToScreen(new Vec2(b.X, b.Y), width, height);
                canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, paint);
                break;
            }

            case CircleEntity c:
            {
                PointEntity? center = doc.GetPoint(c.CenterPointId);
                if (center is null) return;
                Vec2 sc = camera.WorldToScreen(new Vec2(center.X, center.Y), width, height);
                float sr = (float)(c.Radius * camera.ZoomPxPerMm);
                if (sr > 0.1f)
                {
                    canvas.DrawCircle((float)sc.X, (float)sc.Y, sr, paint);
                }
                break;
            }

            case ArcEntity a:
            {
                PointEntity? center = doc.GetPoint(a.CenterPointId);
                PointEntity? start = doc.GetPoint(a.StartPointId);
                PointEntity? end = doc.GetPoint(a.EndPointId);
                if (center is null || start is null || end is null) return;

                var cVec = new Vec2(center.X, center.Y);
                var sVec = new Vec2(start.X, start.Y);
                var eVec = new Vec2(end.X, end.Y);
                Vec2 sc = camera.WorldToScreen(cVec, width, height);
                float sr = (float)(a.Radius * camera.ZoomPxPerMm);
                if (sr <= 0.1f) return;

                double startAng = (sVec - cVec).Angle();
                double endAng = (eVec - cVec).Angle();
                double sweepWorld = Geometry2D.GetArcSweepRadians(startAng, endAng, a.IsCounterClockwise);
                if (sweepWorld <= Tolerances.AngleEps) return;

                float startDegScreen = -(float)UnitConverter.RadiansToDegrees(startAng);
                float sweepDegScreen = a.IsCounterClockwise
                    ? -(float)UnitConverter.RadiansToDegrees(sweepWorld)
                    : (float)UnitConverter.RadiansToDegrees(sweepWorld);

                var oval = new SKRect((float)sc.X - sr, (float)sc.Y - sr, (float)sc.X + sr, (float)sc.Y + sr);
                using var path = new SKPath();
                path.AddArc(oval, startDegScreen, sweepDegScreen);
                canvas.DrawPath(path, paint);
                break;
            }
        }
    }

    private static SKColor ResolveEntityColor(
        SketchEntity entity,
        SolveResult? solveResult,
        RenderTheme theme,
        bool isSelected,
        bool isHovered,
        bool isHighlighted)
    {
        if (isSelected) return theme.Selected;
        if (isHighlighted) return theme.Highlighted;
        if (isHovered) return theme.Hovered;
        if (entity.IsConstruction) return theme.Construction;

        if (solveResult is not null &&
            solveResult.EntityStates.TryGetValue(entity.Id, out EntityConstraintState state))
        {
            return state switch
            {
                EntityConstraintState.Conflicting => theme.Conflicting,
                EntityConstraintState.OverConstrained => theme.OverConstrained,
                EntityConstraintState.FullyConstrained => theme.FullyConstrained,
                _ => theme.UnderConstrained
            };
        }

        return theme.UnderConstrained;
    }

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
                        canvas.DrawRect(box, paint);
                    }
                    canvas.Restore();
                    break;
                }

                case LeaderCallout leader when leader.Points.Count >= 2:
                {
                    for (int i = 0; i < leader.Points.Count - 1; i++)
                    {
                        Vec2 sa = camera.WorldToScreen(new Vec2(leader.Points[i].X, leader.Points[i].Y), width, height);
                        Vec2 sb = camera.WorldToScreen(new Vec2(leader.Points[i + 1].X, leader.Points[i + 1].Y), width, height);
                        canvas.DrawLine((float)sa.X, (float)sa.Y, (float)sb.X, (float)sb.Y, paint);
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
                        canvas.DrawLine((float)pHead.X, (float)pHead.Y, (float)w1.X, (float)w1.Y, paint);
                        canvas.DrawLine((float)pHead.X, (float)pHead.Y, (float)w2.X, (float)w2.Y, paint);
                    }

                    Vec2 tail = camera.WorldToScreen(new Vec2(leader.Points[^1].X, leader.Points[^1].Y), width, height);
                    float pxSize = Math.Max(9f, (float)(leader.FontSizeMm * camera.ZoomPxPerMm));
                    using var font = new SKFont { Size = pxSize };
                    string[] lines = leader.Text.Replace("\r\n", "\n").Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        canvas.DrawText(lines[i], (float)tail.X + 4f, (float)tail.Y - 4f + i * pxSize * 1.2f, SKTextAlign.Left, font, fillPaint);
                    }
                    break;
                }

                case CenterMark cm:
                {
                    SketchEntity? target = doc.GetEntity(cm.TargetCurveId);
                    (PointEntity? center, double radius) = target switch
                    {
                        CircleEntity c => (doc.GetPoint(c.CenterPointId), c.Radius),
                        ArcEntity a => (doc.GetPoint(a.CenterPointId), a.Radius),
                        _ => (null, 0.0)
                    };
                    if (center is null) continue;
                    Vec2 sc = camera.WorldToScreen(new Vec2(center.X, center.Y), width, height);
                    float crossPx = 5f;
                    canvas.DrawLine((float)sc.X - crossPx, (float)sc.Y, (float)sc.X + crossPx, (float)sc.Y, centerPaint);
                    canvas.DrawLine((float)sc.X, (float)sc.Y - crossPx, (float)sc.X, (float)sc.Y + crossPx, centerPaint);

                    if (cm.ShowExtensionLines && radius > Tolerances.GeoEps)
                    {
                        float gapPx = (float)(cm.GapMm * camera.ZoomPxPerMm);
                        float extPx = (float)((radius + cm.ExtensionMm) * camera.ZoomPxPerMm);
                        if (extPx > crossPx + gapPx)
                        {
                            float inner = crossPx + gapPx;
                            canvas.DrawLine((float)sc.X + inner, (float)sc.Y, (float)sc.X + extPx, (float)sc.Y, centerPaint);
                            canvas.DrawLine((float)sc.X - inner, (float)sc.Y, (float)sc.X - extPx, (float)sc.Y, centerPaint);
                            canvas.DrawLine((float)sc.X, (float)sc.Y + inner, (float)sc.X, (float)sc.Y + extPx, centerPaint);
                            canvas.DrawLine((float)sc.X, (float)sc.Y - inner, (float)sc.X, (float)sc.Y - extPx, centerPaint);
                        }
                    }
                    break;
                }

                case CenterLine cl:
                {
                    if (doc.GetEntity(cl.FirstEntityId) is LineEntity l1 &&
                        doc.GetEntity(cl.SecondEntityId) is LineEntity l2 &&
                        doc.GetPoint(l1.StartPointId) is { } a1 && doc.GetPoint(l1.EndPointId) is { } b1 &&
                        doc.GetPoint(l2.StartPointId) is { } a2 && doc.GetPoint(l2.EndPointId) is { } b2)
                    {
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
                    break;
                }
            }
        }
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

    private static void DrawReferenceImages(
        SKCanvas canvas,
        float width,
        float height,
        CadDocument doc,
        CameraState camera,
        Dictionary<Guid, Layer> layersById)
    {
        foreach (ReferenceImage img in doc.ReferenceImages)
        {
            if (layersById.TryGetValue(img.LayerId, out Layer? layer) && !layer.IsVisible)
            {
                continue;
            }

            SKImage? skImg = GetCachedImage(img);
            if (skImg is null) continue;

            Vec2 topLeft = camera.WorldToScreen(new Vec2(img.OriginX, img.OriginY + img.HeightMm), width, height);
            Vec2 bottomRight = camera.WorldToScreen(new Vec2(img.OriginX + img.WidthMm, img.OriginY), width, height);
            var dest = new SKRect((float)topLeft.X, (float)topLeft.Y, (float)bottomRight.X, (float)bottomRight.Y);

            canvas.Save();
            if (Math.Abs(img.RotationDeg) > 1e-6)
            {
                canvas.RotateDegrees(-(float)img.RotationDeg, dest.MidX, dest.MidY);
            }

            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(255, 255, 255, (byte)Math.Clamp(img.Opacity * 255.0, 0, 255))
            };
            canvas.DrawImage(skImg, dest, paint);
            canvas.Restore();
        }
    }

    private static SKImage? GetCachedImage(ReferenceImage img)
    {
        if (!string.IsNullOrEmpty(img.EmbeddedBase64))
        {
            string key = $"{img.Id}:{img.EmbeddedBase64.Length}:{img.EmbeddedBase64.GetHashCode()}";
            return ImageCache.GetOrAdd(key, _ =>
            {
                try
                {
                    byte[] bytes = Convert.FromBase64String(img.EmbeddedBase64);
                    return SKImage.FromEncodedData(bytes);
                }
                catch
                {
                    return null;
                }
            });
        }

        if (!string.IsNullOrEmpty(img.FilePath) && File.Exists(img.FilePath))
        {
            return ImageCache.GetOrAdd($"file:{img.Id}:{img.FilePath}", _ =>
            {
                try
                {
                    return SKImage.FromEncodedData(img.FilePath);
                }
                catch
                {
                    return null;
                }
            });
        }

        return null;
    }
}
