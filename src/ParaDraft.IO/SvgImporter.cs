using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.IO;

/// <summary>
/// Imports SVG vector primitives (&lt;line&gt;, &lt;circle&gt;, &lt;rect&gt;, &lt;polyline&gt;, &lt;polygon&gt;, &lt;path&gt;) to mm CadDocument (SPEC 9.5).
/// </summary>
public static class SvgImporter
{
    private static readonly Regex PathTokenRegex = new(
        @"[MmLlHhVvAaCcQqZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?",
        RegexOptions.Compiled);

    public static CadDocument ImportFromFile(string filePath) =>
        Import(File.ReadAllText(filePath), Path.GetFileNameWithoutExtension(filePath));

    public static CadDocument Import(string svgXml, string name = "Imported SVG")
    {
        XDocument xdoc = XDocument.Parse(svgXml);
        XElement root = xdoc.Root ?? throw new FormatException("Empty SVG document.");

        double docWidthMm = ParseLengthToMm(root.Attribute("width")?.Value, 100.0);
        double docHeightMm = ParseLengthToMm(root.Attribute("height")?.Value, 100.0);
        var (vbX, vbY, vbW, vbH) = ParseViewBox(root.Attribute("viewBox")?.Value, docWidthMm, docHeightMm);
        double scaleX = docWidthMm / vbW;
        double scaleY = docHeightMm / vbH;

        Vec2 ToWorld(double sx, double sy) =>
            new((sx - vbX) * scaleX, (vbY + vbH - sy) * scaleY);

        var doc = CadDocument.CreateDefault(name);
        Guid layerId = doc.Layers[0].Id;

        PointEntity AddPt(Vec2 w)
        {
            var pt = new PointEntity { LayerId = layerId, X = w.X, Y = w.Y };
            doc.Entities.Add(pt);
            return pt;
        }

        void AddLineWorld(Vec2 a, Vec2 b)
        {
            if (a.DistanceTo(b) <= Tolerances.GeoEps) return;
            PointEntity p0 = AddPt(a);
            PointEntity p1 = AddPt(b);
            doc.Entities.Add(new LineEntity { LayerId = layerId, StartPointId = p0.Id, EndPointId = p1.Id });
        }

        foreach (XElement el in root.Descendants())
        {
            switch (el.Name.LocalName)
            {
                case "line":
                {
                    double x1 = ParseDouble(el.Attribute("x1")?.Value);
                    double y1 = ParseDouble(el.Attribute("y1")?.Value);
                    double x2 = ParseDouble(el.Attribute("x2")?.Value);
                    double y2 = ParseDouble(el.Attribute("y2")?.Value);
                    AddLineWorld(ToWorld(x1, y1), ToWorld(x2, y2));
                    break;
                }

                case "circle":
                {
                    double cx = ParseDouble(el.Attribute("cx")?.Value);
                    double cy = ParseDouble(el.Attribute("cy")?.Value);
                    double r = ParseDouble(el.Attribute("r")?.Value) * scaleX;
                    if (r > Tolerances.GeoEps)
                    {
                        PointEntity cp = AddPt(ToWorld(cx, cy));
                        doc.Entities.Add(new CircleEntity { LayerId = layerId, CenterPointId = cp.Id, Radius = r });
                    }
                    break;
                }

                case "rect":
                {
                    double x = ParseDouble(el.Attribute("x")?.Value);
                    double y = ParseDouble(el.Attribute("y")?.Value);
                    double w = ParseDouble(el.Attribute("width")?.Value);
                    double h = ParseDouble(el.Attribute("height")?.Value);
                    Vec2 w0 = ToWorld(x, y);
                    Vec2 w1 = ToWorld(x + w, y);
                    Vec2 w2 = ToWorld(x + w, y + h);
                    Vec2 w3 = ToWorld(x, y + h);
                    AddLineWorld(w0, w1);
                    AddLineWorld(w1, w2);
                    AddLineWorld(w2, w3);
                    AddLineWorld(w3, w0);
                    break;
                }

                case "polyline":
                case "polygon":
                {
                    List<Vec2> pts = ParsePointList(el.Attribute("points")?.Value);
                    for (int i = 0; i < pts.Count - 1; i++)
                    {
                        AddLineWorld(ToWorld(pts[i].X, pts[i].Y), ToWorld(pts[i + 1].X, pts[i + 1].Y));
                    }
                    if (el.Name.LocalName == "polygon" && pts.Count >= 3)
                    {
                        AddLineWorld(ToWorld(pts[^1].X, pts[^1].Y), ToWorld(pts[0].X, pts[0].Y));
                    }
                    break;
                }

                case "path":
                {
                    string? d = el.Attribute("d")?.Value;
                    if (!string.IsNullOrWhiteSpace(d))
                    {
                        ParsePath(d, scaleX, ToWorld, AddPt, AddLineWorld, arc => doc.Entities.Add(arc), layerId);
                    }
                    break;
                }
            }
        }

        return doc;
    }

    private static void ParsePath(
        string d,
        double scale,
        Func<double, double, Vec2> toWorld,
        Func<Vec2, PointEntity> addPt,
        Action<Vec2, Vec2> addLine,
        Action<ArcEntity> addArc,
        Guid layerId)
    {
        var tokens = PathTokenRegex.Matches(d).Select(m => m.Value).ToList();
        int idx = 0;
        char cmd = 'M';
        Vec2 curr = Vec2.Zero;
        Vec2 startSubpath = Vec2.Zero;

        double NextNum() => double.Parse(tokens[idx++], CultureInfo.InvariantCulture);

        while (idx < tokens.Count)
        {
            if (tokens[idx].Length == 1 && char.IsLetter(tokens[idx][0]))
            {
                cmd = tokens[idx++][0];
                if (cmd is 'Z' or 'z')
                {
                    addLine(toWorld(curr.X, curr.Y), toWorld(startSubpath.X, startSubpath.Y));
                    curr = startSubpath;
                    continue;
                }
            }

            switch (cmd)
            {
                case 'M':
                    curr = new Vec2(NextNum(), NextNum());
                    startSubpath = curr;
                    cmd = 'L';
                    break;
                case 'm':
                    curr = new Vec2(curr.X + NextNum(), curr.Y + NextNum());
                    startSubpath = curr;
                    cmd = 'l';
                    break;
                case 'L':
                {
                    var next = new Vec2(NextNum(), NextNum());
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'l':
                {
                    var next = new Vec2(curr.X + NextNum(), curr.Y + NextNum());
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'H':
                {
                    var next = new Vec2(NextNum(), curr.Y);
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'h':
                {
                    var next = new Vec2(curr.X + NextNum(), curr.Y);
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'V':
                {
                    var next = new Vec2(curr.X, NextNum());
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'v':
                {
                    var next = new Vec2(curr.X, curr.Y + NextNum());
                    addLine(toWorld(curr.X, curr.Y), toWorld(next.X, next.Y));
                    curr = next;
                    break;
                }
                case 'A':
                case 'a':
                {
                    double rx = NextNum() * scale;
                    double ry = NextNum() * scale;
                    _ = NextNum(); // xAxisRotation
                    int largeArc = (int)NextNum();
                    int sweepFlag = (int)NextNum();
                    double ex = NextNum();
                    double ey = NextNum();
                    Vec2 endSvg = cmd == 'a' ? new Vec2(curr.X + ex, curr.Y + ey) : new Vec2(ex, ey);

                    Vec2 wStart = toWorld(curr.X, curr.Y);
                    Vec2 wEnd = toWorld(endSvg.X, endSvg.Y);
                    double r = 0.5 * (rx + ry);

                    if (TryRecoverArcCenter(wStart, wEnd, r, largeArc != 0, sweepFlag == 0, out Vec2 center))
                    {
                        PointEntity cp = addPt(center);
                        PointEntity sp = addPt(wStart);
                        PointEntity ep = addPt(wEnd);
                        addArc(new ArcEntity
                        {
                            LayerId = layerId,
                            CenterPointId = cp.Id,
                            StartPointId = sp.Id,
                            EndPointId = ep.Id,
                            Radius = r,
                            IsCounterClockwise = sweepFlag == 0
                        });
                    }
                    else
                    {
                        addLine(wStart, wEnd);
                    }
                    curr = endSvg;
                    break;
                }
                case 'C':
                case 'c':
                {
                    double x1 = NextNum(), y1 = NextNum();
                    double x2 = NextNum(), y2 = NextNum();
                    double x3 = NextNum(), y3 = NextNum();
                    if (cmd == 'c') { x1 += curr.X; y1 += curr.Y; x2 += curr.X; y2 += curr.Y; x3 += curr.X; y3 += curr.Y; }
                    FlattenCubic(toWorld(curr.X, curr.Y), toWorld(x1, y1), toWorld(x2, y2), toWorld(x3, y3), addLine);
                    curr = new Vec2(x3, y3);
                    break;
                }
                case 'Q':
                case 'q':
                {
                    double x1 = NextNum(), y1 = NextNum();
                    double x2 = NextNum(), y2 = NextNum();
                    if (cmd == 'q') { x1 += curr.X; y1 += curr.Y; x2 += curr.X; y2 += curr.Y; }
                    Vec2 p0 = toWorld(curr.X, curr.Y);
                    Vec2 p1 = toWorld(x1, y1);
                    Vec2 p2 = toWorld(x2, y2);
                    FlattenCubic(p0, Vec2.Lerp(p0, p1, 2.0 / 3.0), Vec2.Lerp(p2, p1, 2.0 / 3.0), p2, addLine);
                    curr = new Vec2(x2, y2);
                    break;
                }
                default:
                    idx++;
                    break;
            }
        }
    }

    private static bool TryRecoverArcCenter(Vec2 start, Vec2 end, double r, bool largeArc, bool isCcw, out Vec2 center)
    {
        Vec2 chord = end - start;
        double d = chord.Length;
        if (d <= Tolerances.GeoEps || d > 2.0 * r + 1e-4)
        {
            center = default;
            return false;
        }
        double h = Math.Sqrt(Math.Max(0.0, r * r - 0.25 * d * d));
        Vec2 mid = Vec2.Lerp(start, end, 0.5);
        Vec2 left = chord.Normalized().Perpendicular();
        // CCW & !largeArc -> center is to the LEFT; CCW & largeArc -> center is to the RIGHT
        bool pickLeft = isCcw ^ largeArc;
        center = pickLeft ? mid + left * h : mid - left * h;
        return true;
    }

    private static void FlattenCubic(Vec2 p0, Vec2 p1, Vec2 p2, Vec2 p3, Action<Vec2, Vec2> addLine)
    {
        const int steps = 16;
        Vec2 prev = p0;
        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            double u = 1.0 - t;
            Vec2 next = (u * u * u) * p0 + (3 * u * u * t) * p1 + (3 * u * t * t) * p2 + (t * t * t) * p3;
            addLine(prev, next);
            prev = next;
        }
    }

    private static List<Vec2> ParsePointList(string? raw)
    {
        var pts = new List<Vec2>();
        if (string.IsNullOrWhiteSpace(raw)) return pts;
        string[] parts = raw.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < parts.Length; i += 2)
        {
            pts.Add(new Vec2(
                double.Parse(parts[i], CultureInfo.InvariantCulture),
                double.Parse(parts[i + 1], CultureInfo.InvariantCulture)));
        }
        return pts;
    }

    private static double ParseDouble(string? s) =>
        string.IsNullOrWhiteSpace(s) ? 0.0 : double.Parse(s, CultureInfo.InvariantCulture);

    private static double ParseLengthToMm(string? raw, double fallbackMm)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallbackMm;
        raw = raw.Trim();
        if (raw.EndsWith("mm", StringComparison.Ordinal)) return double.Parse(raw[..^2], CultureInfo.InvariantCulture);
        if (raw.EndsWith("cm", StringComparison.Ordinal)) return double.Parse(raw[..^2], CultureInfo.InvariantCulture) * 10.0;
        if (raw.EndsWith("in", StringComparison.Ordinal)) return double.Parse(raw[..^2], CultureInfo.InvariantCulture) * 25.4;
        if (raw.EndsWith("pt", StringComparison.Ordinal)) return double.Parse(raw[..^2], CultureInfo.InvariantCulture) * (25.4 / 72.0);
        if (raw.EndsWith("px", StringComparison.Ordinal)) return double.Parse(raw[..^2], CultureInfo.InvariantCulture) * (25.4 / 96.0);
        if (double.TryParse(raw, CultureInfo.InvariantCulture, out double px)) return px * (25.4 / 96.0);
        return fallbackMm;
    }

    private static (double MinX, double MinY, double Width, double Height) ParseViewBox(string? raw, double defW, double defH)
    {
        if (string.IsNullOrWhiteSpace(raw)) return (0, 0, defW, defH);
        string[] parts = raw.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 4)
        {
            return (
                double.Parse(parts[0], CultureInfo.InvariantCulture),
                double.Parse(parts[1], CultureInfo.InvariantCulture),
                double.Parse(parts[2], CultureInfo.InvariantCulture),
                double.Parse(parts[3], CultureInfo.InvariantCulture));
        }
        return (0, 0, defW, defH);
    }
}
