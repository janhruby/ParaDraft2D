namespace ParaDraft.Document;

public enum TextAlignment
{
    Left,
    Center,
    Right
}

public enum HatchPattern
{
    Solid,
    Ansi31,
    Cross,
    Dots
}

public abstract class AnnotationEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LayerId { get; set; }
}

public sealed class TextNote : AnnotationEntity
{
    public double X { get; set; }
    public double Y { get; set; }
    public string Text { get; set; } = string.Empty;
    public double FontSizeMm { get; set; } = 3.5;
    public double RotationDeg { get; set; }
    public TextAlignment Alignment { get; set; } = TextAlignment.Left;
    public bool HasBorder { get; set; }
}

public sealed class LeaderCallout : AnnotationEntity
{
    public List<(double X, double Y)> Points { get; init; } = [];
    public Guid? TargetEntityId { get; set; }
    public string Text { get; set; } = string.Empty;
    public double FontSizeMm { get; set; } = 3.5;
    public bool UseDotTerminator { get; set; }
}

public sealed class CenterMark : AnnotationEntity
{
    public Guid TargetCurveId { get; set; }
    public double GapMm { get; set; } = 1.0;
    public double ExtensionMm { get; set; } = 2.5;
    public bool ShowExtensionLines { get; set; } = true;
}

public sealed class CenterLine : AnnotationEntity
{
    public Guid FirstEntityId { get; set; }
    public Guid SecondEntityId { get; set; }
    public double ExtensionMm { get; set; } = 2.5;
}

public sealed class HatchRegion : AnnotationEntity
{
    public List<Guid> BoundaryEntityIds { get; init; } = [];
    public HatchPattern Pattern { get; set; } = HatchPattern.Ansi31;
    public double Scale { get; set; } = 1.0;
    public double AngleDeg { get; set; } = 45.0;
    public string ColorHex { get; set; } = "#94A3B8";
    public double Opacity { get; set; } = 0.4;
}
