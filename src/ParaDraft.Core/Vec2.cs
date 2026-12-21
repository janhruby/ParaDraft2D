namespace ParaDraft.Core;

/// <summary>
/// Immutable 2D vector or point in canonical millimeters (+X right, +Y up).
/// </summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 Zero => new(0.0, 0.0);
    public static Vec2 UnitX => new(1.0, 0.0);
    public static Vec2 UnitY => new(0.0, 1.0);

    public double LengthSquared => X * X + Y * Y;
    public double Length => Math.Sqrt(LengthSquared);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 v) => new(-v.X, -v.Y);
    public static Vec2 operator *(Vec2 v, double s) => new(v.X * s, v.Y * s);
    public static Vec2 operator *(double s, Vec2 v) => new(v.X * s, v.Y * s);
    public static Vec2 operator /(Vec2 v, double s) => new(v.X / s, v.Y / s);

    public double Dot(Vec2 other) => X * other.X + Y * other.Y;

    public double Cross(Vec2 other) => X * other.Y - Y * other.X;

    public double DistanceSquaredTo(Vec2 other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return dx * dx + dy * dy;
    }

    public double DistanceTo(Vec2 other) => Math.Sqrt(DistanceSquaredTo(other));

    /// <summary>
    /// Returns the vector rotated +90 degrees counter-clockwise.
    /// </summary>
    public Vec2 Perpendicular() => new(-Y, X);

    public Vec2 Normalized()
    {
        double len = Length;
        return len > Tolerances.GeoEps ? new Vec2(X / len, Y / len) : Zero;
    }

    public double Angle() => Math.Atan2(Y, X);

    public static Vec2 FromPolar(double radius, double angleRadians) =>
        new(radius * Math.Cos(angleRadians), radius * Math.Sin(angleRadians));

    public static Vec2 Lerp(Vec2 a, Vec2 b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    public bool AlmostEquals(Vec2 other, double eps = Tolerances.GeoEps) =>
        Math.Abs(X - other.X) <= eps && Math.Abs(Y - other.Y) <= eps;
}
