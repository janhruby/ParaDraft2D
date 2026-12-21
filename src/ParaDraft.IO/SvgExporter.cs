using System.Globalization;
using System.Security;
using System.Text;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;

namespace ParaDraft.IO;

/// <summary>
/// Custom deterministic SVG 1.1 writer preserving exact physical mm dimensions and true arcs (SPEC 9.3).
/// </summary>
public static class SvgExporter
{
    public static string Export(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new ExportOptions();

        List<SketchEntity> entities = ExportFilter.GetExportableEntities(document, options.Preset);
        BoundingBox2D bounds = ExportFilter.ComputeBounds(document, entities);
        double margin = options.Preset == ExportPreset.FullDrawing ? Math.Max(0.0, options.AutoFitMarginMm) : 0.0;
        double minX = bounds.MinX - margin;
        double maxY = bounds.MaxY + margin;
        double widthMm = Math.Max(bounds.Width + 2.0 * margin, 1.0);
        double heightMm = Math.Max(bounds.Height + 2.0 * margin, 1.0);

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine(FormattableString.Invariant(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Fmt(widthMm)}mm\" height=\"{Fmt(heightMm)}mm\" viewBox=\"0 0 {Fmt(widthMm)} {Fmt(heightMm)}\">"));

        double ToSvgX(double wx) => wx - minX;
        double ToSvgY(double wy) => maxY - wy;

        var layersById = document.Layers.ToDictionary(l => l.Id);
        foreach (Layer layer in document.Layers)
        {
            if (options.Preset == ExportPreset.CamOnly && (!layer.IsVisible || !layer.IsCamExportable)) continue;
            if (options.Preset == ExportPreset.FullDrawing && (!layer.IsVisible || !layer.IsPrintable)) continue;

            var layerEntities = entities.Where(e => e.LayerId == layer.Id).ToList();
            if (layerEntities.Count == 0 && options.Preset == ExportPreset.CamOnly) continue;

            string stroke = options.Preset == ExportPreset.CamOnly ? "#000000" : layer.ColorHex;
            double strokeWidth = options.SvgHairlineMode ? 0.01 : Math.Max(0.05, layer.LineWidthMm);
            sb.AppendLine(FormattableString.Invariant(
                $"  <g id=\"layer-{EscapeXml(layer.Name)}\" stroke=\"{EscapeXml(stroke)}\" stroke-width=\"{Fmt(strokeWidth)}\" fill=\"none\">"));

            foreach (SketchEntity entity in layerEntities)
            {
                switch (entity)
                {
                    case LineEntity l when document.GetPoint(l.StartPointId) is { } a && document.GetPoint(l.EndPointId) is { } b:
                        sb.AppendLine(FormattableString.Invariant(
                            $"    <line x1=\"{Fmt(ToSvgX(a.X))}\" y1=\"{Fmt(ToSvgY(a.Y))}\" x2=\"{Fmt(ToSvgX(b.X))}\" y2=\"{Fmt(ToSvgY(b.Y))}\"/>"));
                        break;

                    case CircleEntity c when document.GetPoint(c.CenterPointId) is { } cp:
                        sb.AppendLine(FormattableString.Invariant(
                            $"    <circle cx=\"{Fmt(ToSvgX(cp.X))}\" cy=\"{Fmt(ToSvgY(cp.Y))}\" r=\"{Fmt(c.Radius)}\"/>"));
                        break;

                    case ArcEntity arc when document.GetPoint(arc.CenterPointId) is { } cp &&
                                            document.GetPoint(arc.StartPointId) is { } sp &&
                                            document.GetPoint(arc.EndPointId) is { } ep:
                    {
                        double sAng = Math.Atan2(sp.Y - cp.Y, sp.X - cp.X);
                        double eAng = Math.Atan2(ep.Y - cp.Y, ep.X - cp.X);
                        double sweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCounterClockwise);
                        int largeArc = sweep > Math.PI ? 1 : 0;
                        int sweepFlag = arc.IsCounterClockwise ? 0 : 1;

                        sb.AppendLine(FormattableString.Invariant(
                            $"    <path d=\"M {Fmt(ToSvgX(sp.X))} {Fmt(ToSvgY(sp.Y))} A {Fmt(arc.Radius)} {Fmt(arc.Radius)} 0 {largeArc} {sweepFlag} {Fmt(ToSvgX(ep.X))} {Fmt(ToSvgY(ep.Y))}\"/>"));
                        break;
                    }
                }
            }

            sb.AppendLine("  </g>");
        }

        if (options.Preset == ExportPreset.FullDrawing)
        {
            sb.AppendLine("  <g id=\"annotations\" fill=\"#0F172A\" stroke=\"#0F172A\" stroke-width=\"0.18\">");
            foreach (AnnotationEntity ann in document.Annotations)
            {
                if (layersById.TryGetValue(ann.LayerId, out Layer? layer) && (!layer.IsVisible || !layer.IsPrintable))
                    continue;

                if (ann is TextNote note)
                {
                    sb.AppendLine(FormattableString.Invariant(
                        $"    <text x=\"{Fmt(ToSvgX(note.X))}\" y=\"{Fmt(ToSvgY(note.Y))}\" font-size=\"{Fmt(note.FontSizeMm)}\" stroke=\"none\">{EscapeXml(note.Text)}</text>"));
                }
                else if (ann is HatchRegion hatch)
                {
                    HatchGeometry geom = HatchLoopResolver.Resolve(document, hatch);
                    foreach (var (s, e) in geom.PatternLines)
                    {
                        sb.AppendLine(FormattableString.Invariant(
                            $"    <line x1=\"{Fmt(ToSvgX(s.X))}\" y1=\"{Fmt(ToSvgY(s.Y))}\" x2=\"{Fmt(ToSvgX(e.X))}\" y2=\"{Fmt(ToSvgY(e.Y))}\"/>"));
                    }
                }
            }

            foreach (ConstraintDefinition c in document.Constraints)
            {
                if (!c.IsDimensional || c.EntityIds.Count == 0) continue;
                string label = DimensionFormatter.Format(c, document, solveResult);
                Vec2 anchor = GetDimAnchor(document, c);
                sb.AppendLine(FormattableString.Invariant(
                    $"    <text x=\"{Fmt(ToSvgX(anchor.X))}\" y=\"{Fmt(ToSvgY(anchor.Y))}\" font-size=\"3.5\" stroke=\"none\">{EscapeXml(label)}</text>"));
            }
            sb.AppendLine("  </g>");
        }

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    public static void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null)
    {
        string svg = Export(document, options, solveResult);
        File.WriteAllText(filePath, svg, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static Vec2 GetDimAnchor(CadDocument doc, ConstraintDefinition c)
    {
        if (c.EntityIds.Count >= 2 && doc.GetPoint(c.EntityIds[0]) is { } p1 && doc.GetPoint(c.EntityIds[1]) is { } p2)
            return Vec2.Lerp(new Vec2(p1.X, p1.Y), new Vec2(p2.X, p2.Y), 0.5);
        if (doc.GetEntity(c.EntityIds[0]) is CircleEntity ci && doc.GetPoint(ci.CenterPointId) is { } cp)
            return new Vec2(cp.X, cp.Y + ci.Radius);
        return Vec2.Zero;
    }

    private static string Fmt(double value) =>
        (Math.Abs(value) < 1e-12 ? 0.0 : value).ToString("0.######", CultureInfo.InvariantCulture);

    private static string EscapeXml(string s) => SecurityElement.Escape(s) ?? string.Empty;
}
