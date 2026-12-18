using System.Collections.Concurrent;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.Rendering;

/// <summary>
/// Hardware-accelerated / headless SkiaSharp 2D CAD viewport renderer.
/// </summary>
public static partial class SkiaViewportRenderer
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
                DrawConstraintBadges(canvas, width, height, document, camera, theme, options);
            }

            DrawDimensions(canvas, width, height, document, solveResult, camera, theme, options);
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
        const double targetMinPx = 35.0;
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

            double mWorld = sheet.MarginMm * paperToWorld;
            Vec2 m0 = camera.WorldToScreen(new Vec2(sheet.OriginX + mWorld, sheet.OriginY + hWorld - mWorld), width, height);
            Vec2 m1 = camera.WorldToScreen(new Vec2(sheet.OriginX + wWorld - mWorld, sheet.OriginY + mWorld), width, height);
            var marginRect = new SKRect((float)m0.X, (float)m0.Y, (float)m1.X, (float)m1.Y);
            if (marginRect.Width <= 10 || marginRect.Height <= 10) continue;

            using var marginPaint = new SKPaint
            {
                Color = theme.SheetBorder.WithAlpha(180),
                StrokeWidth = 1f,
                Style = SKPaintStyle.Stroke
            };
            canvas.DrawRect(marginRect, marginPaint);

            float tbW = Math.Min(marginRect.Width * 0.48f, (float)(110.0 * paperToWorld * camera.ZoomPxPerMm));
            float tbH = Math.Min(marginRect.Height * 0.28f, (float)(38.0 * paperToWorld * camera.ZoomPxPerMm));
            if (tbW <= 30f || tbH <= 16f) continue;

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
            string key = $"{img.Id}:{img.EmbeddedBase64.Length}:{img.EmbeddedBase64.GetHashCode(StringComparison.Ordinal)}";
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
