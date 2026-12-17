namespace ParaDraft.App.Icons;

public static partial class CadIconCatalog
{
    private static void RegisterConstraintAndAnnotationIcons(Dictionary<string, CadIconDefinition> map)
    {
        // Geometric constraints (13)
        Register(
            map,
            "Coincident",
            new IconLine(3.5, 15.5, 10.0, 9.0, IconStrokeStyle.Primary, 1.1),
            new IconLine(10.0, 9.0, 16.5, 14.5, IconStrokeStyle.Primary, 1.1),
            new IconCircle(10.0, 9.0, 3.6, IconStrokeStyle.Accent, ThicknessScale: 1.0),
            new IconDot(10.0, 9.0, 1.8));

        Register(
            map,
            "Fix",
            new IconLine(3.5, 14.0, 16.5, 14.0, IconStrokeStyle.Primary, 1.2),
            new IconLine(5.5, 14.0, 3.8, 17.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(9.5, 14.0, 7.8, 17.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(13.5, 14.0, 11.8, 17.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(16.5, 14.0, 14.8, 17.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(10.0, 7.5, 10.0, 14.0, IconStrokeStyle.Accent, 1.1),
            new IconDot(10.0, 6.2, 2.3));

        Register(
            map,
            "PointOnLine",
            new IconLine(3.0, 15.5, 17.0, 4.5, IconStrokeStyle.Primary, 1.2),
            new IconCircle(10.0, 10.0, 3.6, IconStrokeStyle.Accent, ThicknessScale: 0.9),
            new IconDot(10.0, 10.0, 1.9));

        Register(
            map,
            "PointOnCircle",
            new IconArc(6.5, 13.5, 10.5, 270.0, 90.0, IconStrokeStyle.Primary, 1.2),
            new IconCircle(13.9, 6.1, 3.2, IconStrokeStyle.Accent, ThicknessScale: 0.9),
            new IconDot(13.9, 6.1, 1.9));

        Register(
            map,
            "Horizontal",
            new IconLine(3.0, 10.0, 17.0, 10.0, IconStrokeStyle.Accent, 1.4),
            new IconLine(3.0, 7.5, 3.0, 12.5, IconStrokeStyle.Primary, 1.0),
            new IconLine(17.0, 7.5, 17.0, 12.5, IconStrokeStyle.Primary, 1.0));

        Register(
            map,
            "Vertical",
            new IconLine(10.0, 3.0, 10.0, 17.0, IconStrokeStyle.Accent, 1.4),
            new IconLine(7.5, 3.0, 12.5, 3.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(7.5, 17.0, 12.5, 17.0, IconStrokeStyle.Primary, 1.0));

        Register(
            map,
            "Parallel",
            new IconLine(4.0, 16.0, 11.0, 4.0, IconStrokeStyle.Accent, 1.3),
            new IconLine(9.0, 16.0, 16.0, 4.0, IconStrokeStyle.Accent, 1.3));

        Register(
            map,
            "Perpendicular",
            new IconLine(3.5, 15.5, 16.5, 15.5, IconStrokeStyle.Primary, 1.25),
            new IconLine(10.0, 4.0, 10.0, 15.5, IconStrokeStyle.Primary, 1.25),
            new IconPolyline([(10.0, 11.2), (14.3, 11.2), (14.3, 15.5)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.05));

        Register(
            map,
            "Tangent",
            new IconCircle(8.0, 11.5, 5.2, IconStrokeStyle.Primary, ThicknessScale: 1.15),
            new IconLine(7.5, 3.5, 17.0, 13.0, IconStrokeStyle.Primary, 1.15),
            new IconDot(11.7, 7.7, 1.9));

        Register(
            map,
            "Concentric",
            new IconCircle(10.0, 10.0, 6.8, IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconCircle(10.0, 10.0, 3.7, IconStrokeStyle.Accent, ThicknessScale: 1.1),
            new IconDot(10.0, 10.0, 1.5));

        Register(
            map,
            "Equal",
            new IconLine(4.0, 7.4, 16.0, 7.4, IconStrokeStyle.Accent, 1.5),
            new IconLine(4.0, 12.6, 16.0, 12.6, IconStrokeStyle.Accent, 1.5));

        Register(
            map,
            "Midpoint",
            new IconLine(3.0, 13.5, 17.0, 6.5, IconStrokeStyle.Primary, 1.2),
            new IconLine(8.2, 6.8, 11.8, 13.2, IconStrokeStyle.Accent, 0.9),
            new IconDot(10.0, 10.0, 2.0));

        Register(
            map,
            "Symmetric",
            new IconLine(10.0, 2.5, 10.0, 17.5, IconStrokeStyle.Dashed, 1.0),
            new IconPolyline([(6.0, 6.5), (3.5, 10.0), (6.0, 13.5)], Style: IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconPolyline([(14.0, 6.5), (16.5, 10.0), (14.0, 13.5)], Style: IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconDot(5.5, 10.0, 1.7),
            new IconDot(14.5, 10.0, 1.7));

        // Dimensions (7)
        Register(
            map,
            "dimension",
            new IconLine(4.0, 15.5, 13.0, 6.5, IconStrokeStyle.Primary, 1.25),
            new IconLine(4.0, 15.5, 7.0, 18.5, IconStrokeStyle.Dashed, 0.8),
            new IconLine(13.0, 6.5, 16.0, 9.5, IconStrokeStyle.Dashed, 0.8),
            new IconLine(7.2, 16.5, 15.6, 8.1, IconStrokeStyle.Accent, 1.1),
            new IconDot(7.2, 16.5, 1.4),
            new IconDot(15.6, 8.1, 1.4));

        Register(
            map,
            "Distance",
            new IconLine(4.0, 4.0, 4.0, 11.5, IconStrokeStyle.Primary, 0.9),
            new IconLine(16.0, 4.0, 16.0, 11.5, IconStrokeStyle.Primary, 0.9),
            new IconLine(4.0, 8.0, 16.0, 8.0, IconStrokeStyle.Accent, 1.15),
            new IconPolyline([(6.6, 5.8), (4.0, 8.0), (6.6, 10.2)], Style: IconStrokeStyle.Accent),
            new IconPolyline([(13.4, 5.8), (16.0, 8.0), (13.4, 10.2)], Style: IconStrokeStyle.Accent),
            new IconDot(4.0, 15.0, 1.5),
            new IconDot(16.0, 15.0, 1.5));

        Register(
            map,
            "HorizontalDistance",
            new IconLine(4.0, 4.0, 4.0, 16.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(16.0, 4.0, 16.0, 16.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(4.0, 10.0, 16.0, 10.0, IconStrokeStyle.Accent, 1.15),
            new IconPolyline([(6.8, 7.6), (4.0, 10.0), (6.8, 12.4)], Style: IconStrokeStyle.Accent),
            new IconPolyline([(13.2, 7.6), (16.0, 10.0), (13.2, 12.4)], Style: IconStrokeStyle.Accent));

        Register(
            map,
            "VerticalDistance",
            new IconLine(4.0, 4.0, 16.0, 4.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(4.0, 16.0, 16.0, 16.0, IconStrokeStyle.Primary, 1.0),
            new IconLine(10.0, 4.0, 10.0, 16.0, IconStrokeStyle.Accent, 1.15),
            new IconPolyline([(7.6, 6.8), (10.0, 4.0), (12.4, 6.8)], Style: IconStrokeStyle.Accent),
            new IconPolyline([(7.6, 13.2), (10.0, 16.0), (12.4, 13.2)], Style: IconStrokeStyle.Accent));

        Register(
            map,
            "Angle",
            new IconLine(3.5, 15.5, 16.5, 15.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(3.5, 15.5, 14.5, 4.5, IconStrokeStyle.Primary, 1.15),
            new IconArc(3.5, 15.5, 8.5, 315.0, 45.0, IconStrokeStyle.Accent, 1.25),
            new IconDot(3.5, 15.5, 1.4, IsAccent: false));

        Register(
            map,
            "Radius",
            new IconCircle(9.0, 11.0, 6.2, IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconLine(9.0, 11.0, 14.5, 6.8, IconStrokeStyle.Accent, 1.15),
            new IconPolyline([(11.6, 6.5), (14.7, 6.7), (14.0, 9.7)], Style: IconStrokeStyle.Accent),
            new IconDot(9.0, 11.0, 1.7));

        Register(
            map,
            "Diameter",
            new IconCircle(10.0, 10.0, 6.5, IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconLine(5.4, 14.6, 14.6, 5.4, IconStrokeStyle.Accent, 1.15),
            new IconPolyline([(5.5, 11.8), (5.3, 14.7), (8.2, 14.5)], Style: IconStrokeStyle.Accent),
            new IconPolyline([(11.8, 5.5), (14.7, 5.3), (14.5, 8.2)], Style: IconStrokeStyle.Accent));

        // Annotations, sheets & image calibration (7)
        Register(
            map,
            "textnote",
            new IconRect(2.5, 3.0, 15.0, 14.0, 1.5),
            new IconPolyline([(6.5, 14.0), (10.0, 5.8), (13.5, 14.0)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.15),
            new IconLine(7.6, 11.3, 12.4, 11.3, IconStrokeStyle.Accent, 1.1));

        Register(
            map,
            "leader",
            new IconPolyline([(11.5, 11.5), (10.0, 15.5), (13.8, 13.8)], Style: IconStrokeStyle.Primary),
            new IconPolyline([(3.5, 15.5), (10.0, 15.5)], Style: IconStrokeStyle.Primary, ThicknessScale: 0.9),
            new IconPolyline([(10.0, 15.5), (13.0, 7.0), (17.5, 7.0)], Style: IconStrokeStyle.Primary, ThicknessScale: 1.1),
            new IconLine(13.5, 4.5, 17.5, 4.5, IconStrokeStyle.Accent, 1.2),
            new IconDot(10.0, 15.5, 1.4));

        Register(
            map,
            "center_mark",
            new IconCircle(10.0, 10.0, 5.5, IconStrokeStyle.Primary),
            new IconLine(10.0, 2.5, 10.0, 17.5, IconStrokeStyle.Accent, 1.05),
            new IconLine(2.5, 10.0, 17.5, 10.0, IconStrokeStyle.Accent, 1.05));

        Register(
            map,
            "center_line",
            new IconLine(5.0, 4.0, 5.0, 16.0, IconStrokeStyle.Primary, 1.1),
            new IconLine(15.0, 4.0, 15.0, 16.0, IconStrokeStyle.Primary, 1.1),
            new IconLine(10.0, 2.5, 10.0, 6.2, IconStrokeStyle.Accent, 1.1),
            new IconLine(10.0, 8.2, 10.0, 11.8, IconStrokeStyle.Accent, 1.1),
            new IconLine(10.0, 13.8, 10.0, 17.5, IconStrokeStyle.Accent, 1.1));

        Register(
            map,
            "hatch",
            new IconRect(3.5, 3.5, 13.0, 13.0),
            new IconLine(3.5, 8.5, 8.5, 3.5, IconStrokeStyle.Accent, 0.95),
            new IconLine(3.5, 13.5, 13.5, 3.5, IconStrokeStyle.Accent, 0.95),
            new IconLine(6.5, 16.5, 16.5, 6.5, IconStrokeStyle.Accent, 0.95),
            new IconLine(11.5, 16.5, 16.5, 11.5, IconStrokeStyle.Accent, 0.95));

        Register(
            map,
            "add_sheet",
            new IconRect(2.5, 3.5, 15.0, 13.0, 1.0),
            new IconRect(10.5, 12.0, 7.0, 4.5, Style: IconStrokeStyle.Primary, ThicknessScale: 0.85),
            new IconLine(7.0, 6.0, 7.0, 11.0, IconStrokeStyle.Accent, 1.25),
            new IconLine(4.5, 8.5, 9.5, 8.5, IconStrokeStyle.Accent, 1.25));

        Register(
            map,
            "calibrate_image",
            new IconLine(3.0, 12.5, 17.0, 12.5, IconStrokeStyle.Primary, 1.15),
            new IconLine(4.0, 9.5, 4.0, 15.5, IconStrokeStyle.Primary, 1.0),
            new IconLine(8.0, 10.8, 8.0, 14.2, IconStrokeStyle.Primary, 0.9),
            new IconLine(12.0, 10.8, 12.0, 14.2, IconStrokeStyle.Primary, 0.9),
            new IconLine(16.0, 9.5, 16.0, 15.5, IconStrokeStyle.Primary, 1.0),
            new IconDot(4.0, 6.5, 1.7),
            new IconDot(16.0, 6.5, 1.7),
            new IconLine(4.0, 6.5, 16.0, 6.5, IconStrokeStyle.AccentDashed, 1.0));
    }
}
