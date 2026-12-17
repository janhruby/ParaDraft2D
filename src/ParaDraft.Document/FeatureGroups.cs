namespace ParaDraft.Document;

public abstract class FeatureGroup
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public List<Guid> SourceEntityIds { get; init; } = [];
    public List<Guid> GeneratedEntityIds { get; init; } = [];
}

public sealed class MirrorGroup : FeatureGroup
{
    public Guid MirrorLineId { get; set; }
}

public sealed class LinearPatternGroup : FeatureGroup
{
    public double DirectionX { get; set; } = 1.0;
    public double DirectionY { get; set; } = 0.0;
    public int Count { get; set; } = 2;
    public string SpacingExpr { get; set; } = "10 mm";
}

public sealed class CircularPatternGroup : FeatureGroup
{
    public Guid CenterPointId { get; set; }
    public int Count { get; set; } = 4;
    public string TotalAngleExpr { get; set; } = "360 deg";
    public bool EqualSpacing { get; set; } = true;
}

public sealed class OffsetGroup : FeatureGroup
{
    public string OffsetDistanceExpr { get; set; } = "5 mm";
    public int SideSign { get; set; } = 1;
}
