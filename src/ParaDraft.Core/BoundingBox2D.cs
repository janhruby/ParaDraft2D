namespace ParaDraft.Core;

/// <summary>
/// Axis-aligned 2D bounding box in canonical millimeters.
/// </summary>
public readonly record struct BoundingBox2D(double MinX, double MinY, double MaxX, double MaxY)
{
    public static BoundingBox2D Empty => new(
        double.PositiveInfinity,
        double.PositiveInfinity,
        double.NegativeInfinity,
        double.NegativeInfinity
    );

    public bool IsEmpty => MinX > MaxX || MinY > MaxY;
    public double Width => IsEmpty ? 0.0 : MaxX - MinX;
    public double Height => IsEmpty ? 0.0 : MaxY - MinY;
    public Vec2 Center => new((MinX + MaxX) * 0.5, (MinY + MaxY) * 0.5);

    public static BoundingBox2D FromPoint(Vec2 p) => new(p.X, p.Y, p.X, p.Y);

    public static BoundingBox2D FromPoints(Vec2 a, Vec2 b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    public static BoundingBox2D FromCircle(Vec2 center, double radius)
    {
        double r = Math.Abs(radius);
        return new(center.X - r, center.Y - r, center.X + r, center.Y + r);
    }

    public static BoundingBox2D FromArc(Vec2 center, double radius, Vec2 start, Vec2 end, bool isCcw)
    {
        var box = FromPoints(start, end);
        double startAngle = (start - center).Angle();
        double endAngle = (end - center).Angle();
        double r = Math.Abs(radius);

        if (Geometry2D.IsAngleOnArc(0.0, startAngle, endAngle, isCcw))
            box = box.ExpandToInclude(new Vec2(center.X + r, center.Y));
        if (Geometry2D.IsAngleOnArc(Math.PI * 0.5, startAngle, endAngle, isCcw))
            box = box.ExpandToInclude(new Vec2(center.X, center.Y + r));
        if (Geometry2D.IsAngleOnArc(Math.PI, startAngle, endAngle, isCcw))
            box = box.ExpandToInclude(new Vec2(center.X - r, center.Y));
        if (Geometry2D.IsAngleOnArc(-Math.PI * 0.5, startAngle, endAngle, isCcw))
            box = box.ExpandToInclude(new Vec2(center.X, center.Y - r));

        return box;
    }

    public BoundingBox2D Expand(double margin) =>
        IsEmpty ? this : new(MinX - margin, MinY - margin, MaxX + margin, MaxY + margin);

    public BoundingBox2D ExpandToInclude(Vec2 p) => IsEmpty
        ? FromPoint(p)
        : new(Math.Min(MinX, p.X), Math.Min(MinY, p.Y), Math.Max(MaxX, p.X), Math.Max(MaxY, p.Y));

    public BoundingBox2D Union(BoundingBox2D other)
    {
        if (IsEmpty) return other;
        if (other.IsEmpty) return this;
        return new(
            Math.Min(MinX, other.MinX),
            Math.Min(MinY, other.MinY),
            Math.Max(MaxX, other.MaxX),
            Math.Max(MaxY, other.MaxY)
        );
    }

    public bool Intersects(BoundingBox2D other) =>
        !IsEmpty && !other.IsEmpty &&
        MinX <= other.MaxX && MaxX >= other.MinX &&
        MinY <= other.MaxY && MaxY >= other.MinY;

    public bool Contains(Vec2 p) =>
        !IsEmpty && p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;

    public bool Contains(BoundingBox2D other) =>
        !IsEmpty && !other.IsEmpty &&
        other.MinX >= MinX && other.MaxX <= MaxX &&
        other.MinY >= MinY && other.MaxY <= MaxY;
}
