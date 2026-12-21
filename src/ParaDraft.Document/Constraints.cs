using ParaDraft.Core;

namespace ParaDraft.Document;

public enum ConstraintKind
{
    Coincident,
    Fix,
    PointOnLine,
    PointOnCircle,
    Horizontal,
    Vertical,
    Parallel,
    Perpendicular,
    Tangent,
    Concentric,
    Equal,
    Midpoint,
    Symmetric,
    Distance,
    HorizontalDistance,
    VerticalDistance,
    Angle,
    Radius,
    Diameter
}

public enum ToleranceMode
{
    None,
    Symmetric,
    Deviation,
    Limits
}

public sealed class DimensionFormatSettings
{
    public DisplayUnit? DisplayUnitOverride { get; set; }
    public int DecimalPlaces { get; set; } = 2;
    public bool SuppressTrailingZeros { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public ToleranceMode ToleranceMode { get; set; } = ToleranceMode.None;
    public double UpperToleranceMm { get; set; }
    public double LowerToleranceMm { get; set; }
    public bool ShowExpressionName { get; set; }
}

public sealed class ConstraintDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public ConstraintKind Kind { get; set; }
    public List<Guid> EntityIds { get; init; } = [];
    public string? Expression { get; set; }
    public double Value { get; set; }
    public bool IsDriving { get; set; } = true;
    public int? Sign { get; set; }
    public double? FixX { get; set; }
    public double? FixY { get; set; }
    public double LabelOffsetX { get; set; }
    public double LabelOffsetY { get; set; }
    public DimensionFormatSettings Format { get; set; } = new();

    public bool IsDimensional => Kind is
        ConstraintKind.Distance or
        ConstraintKind.HorizontalDistance or
        ConstraintKind.VerticalDistance or
        ConstraintKind.Angle or
        ConstraintKind.Radius or
        ConstraintKind.Diameter;
}
