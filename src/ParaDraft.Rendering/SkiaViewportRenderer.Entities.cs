using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.Rendering;

public static partial class SkiaViewportRenderer
{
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
                continue;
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

        if (!options.ShowPoints || options.IsCamView) return;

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
}
