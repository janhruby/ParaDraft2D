namespace ParaDraft.Document;

public abstract class SketchEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LayerId { get; set; }
    public bool IsConstruction { get; set; }
    public Guid? FeatureGroupId { get; set; }
}

public sealed class PointEntity : SketchEntity
{
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsOrigin { get; init; }
}

public sealed class LineEntity : SketchEntity
{
    public Guid StartPointId { get; set; }
    public Guid EndPointId { get; set; }
}

public sealed class CircleEntity : SketchEntity
{
    public Guid CenterPointId { get; set; }
    public double Radius { get; set; }
}

public sealed class ArcEntity : SketchEntity
{
    public Guid CenterPointId { get; set; }
    public Guid StartPointId { get; set; }
    public Guid EndPointId { get; set; }
    public double Radius { get; set; }
    public bool IsCounterClockwise { get; set; } = true;
}
