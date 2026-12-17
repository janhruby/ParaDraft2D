using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.IO;

/// <summary>
/// Vector PDF exporter using SkiaSharp SKDocument.CreatePdf (1 mm = 72 / 25.4 pt) (SPEC 9.4).
/// </summary>
public static class PdfExporter
{
    public const double PointsPerMm = 72.0 / 25.4;

    public static byte[] ExportBytes(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new ExportOptions();

        using var ms = new MemoryStream();
        using (SKDocument pdf = SKDocument.CreatePdf(ms))
        {
            if (options.Preset == ExportPreset.FullDrawing && document.Sheets.Count > 0)
            {
                var sheets = string.IsNullOrWhiteSpace(options.SheetName)
                    ? document.Sheets
                    : document.Sheets.Where(s => string.Equals(s.Name, options.SheetName, StringComparison.OrdinalIgnoreCase)).ToList();

                if (sheets.Count == 0)
                {
                    sheets = [document.Sheets[0]];
                }

                foreach (PaperSheet sheet in sheets)
                {
                    RenderSheetPage(pdf, document, sheet, options, solveResult);
                }
            }
            else
            {
                RenderAutoFitPage(pdf, document, options, solveResult);
            }

            pdf.Close();
        }

        return ms.ToArray();
    }

    public static void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null)
    {
        byte[] bytes = ExportBytes(document, options, solveResult);
        File.WriteAllBytes(filePath, bytes);
    }

    private static void RenderSheetPage(
        SKDocument pdf,
        CadDocument doc,
        PaperSheet sheet,
        ExportOptions options,
        SolveResult? solveResult)
    {
        float pageW = (float)(sheet.WidthMm * PointsPerMm);
        float pageH = (float)(sheet.HeightMm * PointsPerMm);
        using SKCanvas canvas = pdf.BeginPage(pageW, pageH);

        double worldToPt = PaperSheetService.GetWorldToPaperScale(sheet) * PointsPerMm;
        BoundingBox2D worldBounds = PaperSheetService.GetWorldBounds(sheet);

        float ToPtX(double wx) => (float)((wx - worldBounds.MinX) * worldToPt);
        float ToPtY(double wy) => (float)((worldBounds.MaxY - wy) * worldToPt);

        DrawPageGeometry(canvas, doc, options, solveResult, ToPtX, ToPtY, (float)worldToPt);

        // Draw sheet border, margin, and title block
        using var framePaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 0.7f, Style = SKPaintStyle.Stroke, IsAntialias = true };
        float marginPt = (float)(sheet.MarginMm * PointsPerMm);
        var marginRect = new SKRect(marginPt, marginPt, pageW - marginPt, pageH - marginPt);
        canvas.DrawRect(marginRect, framePaint);

        float tbW = (float)(90.0 * PointsPerMm);
        float tbH = (float)(28.0 * PointsPerMm);
        var tbRect = new SKRect(marginRect.Right - tbW, marginRect.Bottom - tbH, marginRect.Right, marginRect.Bottom);
        canvas.DrawRect(tbRect, framePaint);

        using var font = new SKFont { Size = 9f };
        using var textPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        canvas.DrawText($"{sheet.TitleBlock.Title}  [{PaperSheetService.GetScaleText(sheet)}]",
            tbRect.Left + 6f, tbRect.Top + 14f, SKTextAlign.Left, font, textPaint);
        canvas.DrawText($"{sheet.TitleBlock.PartNumber} Rev {sheet.TitleBlock.Revision} | {PaperSheetService.GetSheetIndexText(doc, sheet)}",
            tbRect.Left + 6f, tbRect.Top + 28f, SKTextAlign.Left, font, textPaint);

        pdf.EndPage();
    }

    private static void RenderAutoFitPage(
        SKDocument pdf,
        CadDocument doc,
        ExportOptions options,
        SolveResult? solveResult)
    {
        List<SketchEntity> entities = ExportFilter.GetExportableEntities(doc, options.Preset);
        BoundingBox2D bounds = ExportFilter.ComputeBounds(doc, entities);
        double marginMm = Math.Max(0.0, options.AutoFitMarginMm);

        double minX = bounds.MinX - marginMm;
        double maxY = bounds.MaxY + marginMm;
        double wMm = Math.Max(bounds.Width + 2.0 * marginMm, 1.0);
        double hMm = Math.Max(bounds.Height + 2.0 * marginMm, 1.0);

        float pageW = (float)(wMm * PointsPerMm);
        float pageH = (float)(hMm * PointsPerMm);
        using SKCanvas canvas = pdf.BeginPage(pageW, pageH);

        float ToPtX(double wx) => (float)((wx - minX) * PointsPerMm);
        float ToPtY(double wy) => (float)((maxY - wy) * PointsPerMm);

        DrawPageGeometry(canvas, doc, options, solveResult, ToPtX, ToPtY, (float)PointsPerMm);
        pdf.EndPage();
    }

    private static void DrawPageGeometry(
        SKCanvas canvas,
        CadDocument doc,
        ExportOptions options,
        SolveResult? solveResult,
        Func<double, float> toPtX,
        Func<double, float> toPtY,
        float scalePtPerMm)
    {
        var layersById = doc.Layers.ToDictionary(l => l.Id);
        List<SketchEntity> entities = ExportFilter.GetExportableEntities(doc, options.Preset);

        foreach (SketchEntity entity in entities)
        {
            double widthMm = layersById.TryGetValue(entity.LayerId, out Layer? layer) ? layer.LineWidthMm : 0.25;
            using var paint = new SKPaint
            {
                Color = SKColors.Black,
                StrokeWidth = Math.Max(0.35f, (float)(widthMm * PointsPerMm)),
                Style = SKPaintStyle.Stroke,
                IsAntialias = true,
                PathEffect = entity.IsConstruction ? SKPathEffect.CreateDash([4f, 3f], 0f) : null
            };

            switch (entity)
            {
                case LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b:
                    canvas.DrawLine(toPtX(a.X), toPtY(a.Y), toPtX(b.X), toPtY(b.Y), paint);
                    break;

                case CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp:
                    canvas.DrawCircle(toPtX(cp.X), toPtY(cp.Y), (float)(c.Radius * scalePtPerMm), paint);
                    break;

                case ArcEntity arc when doc.GetPoint(arc.CenterPointId) is { } cp &&
                                        doc.GetPoint(arc.StartPointId) is { } sp &&
                                        doc.GetPoint(arc.EndPointId) is { } ep:
                {
                    float cx = toPtX(cp.X);
                    float cy = toPtY(cp.Y);
                    float sr = (float)(arc.Radius * scalePtPerMm);
                    double sAng = Math.Atan2(sp.Y - cp.Y, sp.X - cp.X);
                    double eAng = Math.Atan2(ep.Y - cp.Y, ep.X - cp.X);
                    double sweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCounterClockwise);
                    float startDeg = -(float)UnitConverter.RadiansToDegrees(sAng);
                    float sweepDeg = arc.IsCounterClockwise
                        ? -(float)UnitConverter.RadiansToDegrees(sweep)
                        : (float)UnitConverter.RadiansToDegrees(sweep);

                    using var path = new SKPath();
                    path.AddArc(new SKRect(cx - sr, cy - sr, cx + sr, cy + sr), startDeg, sweepDeg);
                    canvas.DrawPath(path, paint);
                    break;
                }
            }
        }

        if (options.Preset == ExportPreset.FullDrawing)
        {
            using var annPaint = new SKPaint { Color = SKColors.DarkSlateBlue, StrokeWidth = 0.45f, IsAntialias = true };
            using var font = new SKFont { Size = 9f };
            using var textPaint = new SKPaint { Color = SKColors.DarkSlateBlue, IsAntialias = true };

            foreach (AnnotationEntity ann in doc.Annotations)
            {
                if (layersById.TryGetValue(ann.LayerId, out Layer? l) && (!l.IsVisible || !l.IsPrintable)) continue;

                if (ann is HatchRegion hatch)
                {
                    HatchGeometry geom = HatchLoopResolver.Resolve(doc, hatch);
                    foreach (var (s, e) in geom.PatternLines)
                    {
                        canvas.DrawLine(toPtX(s.X), toPtY(s.Y), toPtX(e.X), toPtY(e.Y), annPaint);
                    }
                }
                else if (ann is TextNote note)
                {
                    using var noteFont = new SKFont { Size = (float)(note.FontSizeMm * scalePtPerMm) };
                    canvas.DrawText(note.Text, toPtX(note.X), toPtY(note.Y), SKTextAlign.Left, noteFont, textPaint);
                }
            }

            foreach (ConstraintDefinition c in doc.Constraints)
            {
                if (!c.IsDimensional || c.EntityIds.Count == 0) continue;
                string label = DimensionFormatter.Format(c, doc, solveResult);
                Vec2 anchor = c.EntityIds.Count >= 2 && doc.GetPoint(c.EntityIds[0]) is { } p1 && doc.GetPoint(c.EntityIds[1]) is { } p2
                    ? Vec2.Lerp(new Vec2(p1.X, p1.Y), new Vec2(p2.X, p2.Y), 0.5)
                    : Vec2.Zero;
                canvas.DrawText(label, toPtX(anchor.X), toPtY(anchor.Y) - 4f, SKTextAlign.Center, font, textPaint);
            }
        }
    }
}
