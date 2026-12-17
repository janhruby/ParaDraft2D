namespace ParaDraft.App.Icons;

public static partial class CadIconCatalog
{
    private static void RegisterSketchAndModifyIcons(Dictionary<string, CadIconDefinition> map)
    {
        // Sketch tools (12)
        Register(
            map,
            "select",
            new IconPolyline(
                [(5.0, 2.5), (5.0, 15.0), (8.4, 11.8), (11.2, 17.5), (13.0, 16.6), (10.3, 11.0), (14.8, 11.0)],
                Closed: true,
                IconStrokeStyle.Primary,
                Fill: false,
                ThicknessScale: 1.1));

        Register(
            map,
            "point",
            new IconLine(10.0, 3.0, 10.0, 7.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(10.0, 13.0, 10.0, 17.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(3.0, 10.0, 7.0, 10.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(13.0, 10.0, 17.0, 10.0, IconStrokeStyle.Primary, 1.0),
            new IconDot(10.0, 10.0, 2.2));

        Register(
            map,
            "line",
            new IconLine(4.0, 16.0, 16.0, 4.0, IconStrokeStyle.Primary, 1.15),
            new IconDot(4.0, 16.0, 1.8),
            new IconDot(16.0, 4.0, 1.8));

        Register(
            map,
            "polyline",
            new IconPolyline([(3.0, 15.5), (7.5, 5.0), (12.5, 13.5), (17.0, 4.5)], ThicknessScale: 1.1),
            new IconDot(3.0, 15.5, 1.5),
            new IconDot(7.5, 5.0, 1.5),
            new IconDot(12.5, 13.5, 1.5),
            new IconDot(17.0, 4.5, 1.5));

        Register(
            map,
            "rect2pt",
            new IconRect(3.5, 4.5, 13.0, 11.0),
            new IconDot(3.5, 15.5, 1.7),
            new IconDot(16.5, 4.5, 1.7));

        Register(
            map,
            "rectcenter",
            new IconRect(3.5, 4.5, 13.0, 11.0),
            new IconLine(3.5, 4.5, 16.5, 15.5, IconStrokeStyle.Dashed, 0.85),
            new IconLine(3.5, 15.5, 16.5, 4.5, IconStrokeStyle.Dashed, 0.85),
            new IconDot(10.0, 10.0, 1.8));

        Register(
            map,
            "circle",
            new IconCircle(10.0, 10.0, 6.8),
            new IconLine(10.0, 10.0, 16.8, 10.0, IconStrokeStyle.Dashed, 0.9),
            new IconDot(10.0, 10.0, 1.8));

        Register(
            map,
            "circle3pt",
            new IconCircle(10.0, 10.0, 6.5),
            new IconDot(10.0, 3.5, 1.7),
            new IconDot(4.4, 13.3, 1.7),
            new IconDot(15.6, 13.3, 1.7));

        Register(
            map,
            "arc3pt",
            new IconArc(10.0, 13.0, 7.5, 200.0, 140.0, IconStrokeStyle.Primary, 1.15),
            new IconDot(3.0, 10.4, 1.65),
            new IconDot(10.0, 5.5, 1.65),
            new IconDot(17.0, 10.4, 1.65));

        Register(
            map,
            "arccse",
            new IconLine(5.0, 15.0, 5.0, 4.5, IconStrokeStyle.Dashed, 0.9),
            new IconLine(5.0, 15.0, 15.5, 15.0, IconStrokeStyle.Dashed, 0.9),
            new IconArc(5.0, 15.0, 10.5, 270.0, 90.0, IconStrokeStyle.Primary, 1.15),
            new IconDot(5.0, 15.0, 1.8));

        Register(
            map,
            "slot",
            new IconRect(2.5, 6.0, 15.0, 8.0, CornerRadius: 4.0),
            new IconLine(6.5, 10.0, 13.5, 10.0, IconStrokeStyle.Dashed, 0.85),
            new IconDot(6.5, 10.0, 1.6),
            new IconDot(13.5, 10.0, 1.6));

        Register(
            map,
            "polygon",
            new IconPolyline(CreateRegularHexagon(10.0, 10.0, 7.0), Closed: true),
            new IconDot(10.0, 10.0, 1.7));

        // Modify & pattern tools (8)
        Register(
            map,
            "trim",
            new IconLine(3.0, 14.5, 10.0, 9.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(10.0, 9.5, 17.0, 4.5, IconStrokeStyle.Dashed, 0.9),
            new IconLine(10.0, 3.0, 10.0, 17.0, IconStrokeStyle.Primary, 1.1),
            new IconLine(12.3, 6.8, 15.3, 9.8, IconStrokeStyle.Accent, 1.15),
            new IconLine(15.3, 6.8, 12.3, 9.8, IconStrokeStyle.Accent, 1.15));

        Register(
            map,
            "extend",
            new IconLine(3.0, 10.0, 9.5, 10.0, IconStrokeStyle.Primary, 1.2),
            new IconLine(9.5, 10.0, 15.2, 10.0, IconStrokeStyle.AccentDashed, 1.1),
            new IconPolyline([(12.5, 7.3), (15.4, 10.0), (12.5, 12.7)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.1),
            new IconLine(16.5, 3.5, 16.5, 16.5, IconStrokeStyle.Primary, 1.2));

        Register(
            map,
            "fillet",
            new IconLine(4.0, 16.0, 4.0, 9.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(10.5, 3.5, 16.5, 3.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(4.0, 9.5, 4.0, 3.5, IconStrokeStyle.Dashed, 0.85),
            new IconLine(4.0, 3.5, 10.5, 3.5, IconStrokeStyle.Dashed, 0.85),
            new IconArc(10.5, 10.0, 6.5, 180.0, 90.0, IconStrokeStyle.Accent, 1.3));

        Register(
            map,
            "chamfer",
            new IconLine(4.0, 16.0, 4.0, 9.0, IconStrokeStyle.Primary, 1.15),
            new IconLine(9.5, 3.5, 16.5, 3.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(4.0, 9.0, 4.0, 3.5, IconStrokeStyle.Dashed, 0.85),
            new IconLine(4.0, 3.5, 9.5, 3.5, IconStrokeStyle.Dashed, 0.85),
            new IconLine(4.0, 9.0, 9.5, 3.5, IconStrokeStyle.Accent, 1.3));

        Register(
            map,
            "offset",
            new IconPolyline([(3.5, 16.5), (3.5, 4.0), (16.0, 4.0)], ThicknessScale: 1.1),
            new IconPolyline([(8.5, 16.5), (8.5, 9.0), (16.0, 9.0)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.1),
            new IconLine(3.8, 12.8, 8.2, 12.8, IconStrokeStyle.Accent, 0.9));

        Register(
            map,
            "mirror",
            new IconLine(10.0, 2.5, 10.0, 17.5, IconStrokeStyle.Dashed, 1.0),
            new IconPolyline([(3.0, 5.5), (7.8, 10.0), (3.0, 14.5)], Closed: true),
            new IconPolyline([(17.0, 5.5), (12.2, 10.0), (17.0, 14.5)], Closed: true, IconStrokeStyle.Accent));

        Register(
            map,
            "linear_pattern",
            new IconRect(2.5, 4.5, 3.6, 5.0),
            new IconRect(8.2, 4.5, 3.6, 5.0, Style: IconStrokeStyle.Accent),
            new IconRect(13.9, 4.5, 3.6, 5.0, Style: IconStrokeStyle.Accent),
            new IconLine(3.0, 14.0, 16.5, 14.0, IconStrokeStyle.Accent, 1.1),
            new IconPolyline([(13.8, 11.7), (16.8, 14.0), (13.8, 16.3)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.1));

        Register(
            map,
            "circular_pattern",
            new IconCircle(10.0, 10.0, 5.8, IconStrokeStyle.Dashed, ThicknessScale: 0.85),
            new IconDot(10.0, 10.0, 1.4, IsAccent: false),
            new IconCircle(10.0, 4.2, 1.5, IconStrokeStyle.Primary, Fill: false),
            new IconCircle(15.5, 8.2, 1.5, IconStrokeStyle.Accent, Fill: false),
            new IconCircle(13.4, 14.7, 1.5, IconStrokeStyle.Accent, Fill: false),
            new IconCircle(6.6, 14.7, 1.5, IconStrokeStyle.Accent, Fill: false),
            new IconCircle(4.5, 8.2, 1.5, IconStrokeStyle.Accent, Fill: false));

        // Mode, history & view (5)
        Register(
            map,
            "construction",
            new IconRect(3.5, 4.5, 13.0, 11.0, Style: IconStrokeStyle.AccentDashed, ThicknessScale: 1.1),
            new IconLine(3.5, 15.5, 16.5, 4.5, IconStrokeStyle.AccentDashed, 1.0));

        Register(
            map,
            "lineweights",
            new IconLine(3.0, 5.5, 17.0, 5.5, IconStrokeStyle.Primary, 0.7),
            new IconLine(3.0, 10.0, 17.0, 10.0, IconStrokeStyle.Primary, 1.4),
            new IconLine(3.0, 14.8, 17.0, 14.8, IconStrokeStyle.Accent, 2.3));

        Register(
            map,
            "undo",
            new IconArc(10.8, 11.5, 5.5, 185.0, 225.0, IconStrokeStyle.Primary, 1.2),
            new IconPolyline([(3.2, 8.5), (5.2, 11.6), (8.3, 9.6)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.2));

        Register(
            map,
            "redo",
            new IconArc(9.2, 11.5, 5.5, 130.0, 225.0, IconStrokeStyle.Primary, 1.2),
            new IconPolyline([(11.7, 9.6), (14.8, 11.6), (16.8, 8.5)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.2));

        Register(
            map,
            "zoom_fit",
            new IconPolyline([(3.0, 7.0), (3.0, 3.0), (7.0, 3.0)], ThicknessScale: 1.1),
            new IconPolyline([(13.0, 3.0), (17.0, 3.0), (17.0, 7.0)], ThicknessScale: 1.1),
            new IconPolyline([(17.0, 13.0), (17.0, 17.0), (13.0, 17.0)], ThicknessScale: 1.1),
            new IconPolyline([(7.0, 17.0), (3.0, 17.0), (3.0, 13.0)], ThicknessScale: 1.1),
            new IconRect(6.5, 6.5, 7.0, 7.0, 0.5, IconStrokeStyle.Accent));
    }

    private static (double X, double Y)[] CreateRegularHexagon(double cx, double cy, double radius)
    {
        var pts = new (double X, double Y)[6];
        for (int i = 0; i < 6; i++)
        {
            double angleRad = (Math.PI / 3.0 * i) - (Math.PI / 6.0);
            pts[i] = (cx + (radius * Math.Cos(angleRad)), cy + (radius * Math.Sin(angleRad)));
        }

        return pts;
    }
}
