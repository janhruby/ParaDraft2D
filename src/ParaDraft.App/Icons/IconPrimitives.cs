namespace ParaDraft.App.Icons;

public enum IconStrokeStyle
{
    Primary,
    Accent,
    Dashed,
    AccentDashed
}

public abstract record IconPrimitive;

public sealed record IconLine(
    double X1,
    double Y1,
    double X2,
    double Y2,
    IconStrokeStyle Style = IconStrokeStyle.Primary,
    double ThicknessScale = 1.0) : IconPrimitive;

public sealed record IconPolyline(
    IReadOnlyList<(double X, double Y)> Points,
    bool Closed = false,
    IconStrokeStyle Style = IconStrokeStyle.Primary,
    bool Fill = false,
    double ThicknessScale = 1.0) : IconPrimitive;

public sealed record IconCircle(
    double Cx,
    double Cy,
    double Radius,
    IconStrokeStyle Style = IconStrokeStyle.Primary,
    bool Fill = false,
    double ThicknessScale = 1.0) : IconPrimitive;

public sealed record IconArc(
    double Cx,
    double Cy,
    double Radius,
    double StartDeg,
    double SweepDeg,
    IconStrokeStyle Style = IconStrokeStyle.Primary,
    double ThicknessScale = 1.0) : IconPrimitive;

public sealed record IconRect(
    double X,
    double Y,
    double Width,
    double Height,
    double CornerRadius = 0.0,
    IconStrokeStyle Style = IconStrokeStyle.Primary,
    bool Fill = false,
    double ThicknessScale = 1.0) : IconPrimitive;

public sealed record IconDot(
    double Cx,
    double Cy,
    double Radius = 1.6,
    bool IsAccent = true) : IconPrimitive;

public sealed record CadIconDefinition(string Key, IReadOnlyList<IconPrimitive> Primitives);
