namespace ParaDraft.Core;

/// <summary>
/// Fundamental 2D Euclidean primitives, projections, arc helpers, and exact intersections.
/// </summary>
public static class Geometry2D
{
    /// <summary>
    /// Returns the unsigned sweep angle in [0, 2*pi) from startAngle to endAngle in the specified winding.
    /// </summary>
    public static double GetArcSweepRadians(double startAngle, double endAngle, bool isCcw)
    {
        double sweep = isCcw
            ? UnitConverter.NormalizeAngleZeroToTwoPi(endAngle - startAngle)
            : UnitConverter.NormalizeAngleZeroToTwoPi(startAngle - endAngle);
        return sweep;
    }

    public static bool IsAngleOnArc(
        double angle,
        double startAngle,
        double endAngle,
        bool isCcw,
        double eps = Tolerances.AngleEps)
    {
        double sweep = GetArcSweepRadians(startAngle, endAngle, isCcw);
        double delta = isCcw
            ? UnitConverter.NormalizeAngleZeroToTwoPi(angle - startAngle)
            : UnitConverter.NormalizeAngleZeroToTwoPi(startAngle - angle);
        return delta <= sweep + eps || (2.0 * Math.PI - delta) <= eps;
    }

    public static Vec2 ClosestPointOnLine(Vec2 point, Vec2 lineA, Vec2 lineB, out double parameterT)
    {
        Vec2 ab = lineB - lineA;
        double lenSq = ab.LengthSquared;
        if (lenSq <= Tolerances.GeoEps * Tolerances.GeoEps)
        {
            parameterT = 0.0;
            return lineA;
        }
        parameterT = (point - lineA).Dot(ab) / lenSq;
        return lineA + ab * parameterT;
    }

    public static Vec2 ClosestPointOnSegment(Vec2 point, Vec2 segA, Vec2 segB, out double clampedT)
    {
        Vec2 ab = segB - segA;
        double lenSq = ab.LengthSquared;
        if (lenSq <= Tolerances.GeoEps * Tolerances.GeoEps)
        {
            clampedT = 0.0;
            return segA;
        }
        double t = (point - segA).Dot(ab) / lenSq;
        clampedT = Math.Clamp(t, 0.0, 1.0);
        return segA + ab * clampedT;
    }

    public static double DistancePointToSegment(Vec2 point, Vec2 segA, Vec2 segB) =>
        point.DistanceTo(ClosestPointOnSegment(point, segA, segB, out _));

    public static double SignedDistancePointToLine(Vec2 point, Vec2 lineA, Vec2 lineB)
    {
        Vec2 ab = lineB - lineA;
        double len = ab.Length;
        if (len <= Tolerances.GeoEps)
        {
            return point.DistanceTo(lineA);
        }
        return ab.Cross(point - lineA) / len;
    }

    public static Vec2 ClosestPointOnCircle(Vec2 point, Vec2 center, double radius)
    {
        Vec2 d = point - center;
        double len = d.Length;
        if (len <= Tolerances.GeoEps)
        {
            return new Vec2(center.X + radius, center.Y);
        }
        return center + d * (radius / len);
    }

    public static double DistancePointToCircle(Vec2 point, Vec2 center, double radius) =>
        Math.Abs(point.DistanceTo(center) - radius);

    public static Vec2 ClosestPointOnArc(
        Vec2 point,
        Vec2 center,
        double radius,
        Vec2 start,
        Vec2 end,
        bool isCcw)
    {
        double startAngle = (start - center).Angle();
        double endAngle = (end - center).Angle();
        Vec2 d = point - center;
        if (d.LengthSquared > Tolerances.GeoEps * Tolerances.GeoEps)
        {
            double angle = d.Angle();
            if (IsAngleOnArc(angle, startAngle, endAngle, isCcw))
            {
                return center + Vec2.FromPolar(radius, angle);
            }
        }
        return point.DistanceSquaredTo(start) <= point.DistanceSquaredTo(end) ? start : end;
    }

    public static double DistancePointToArc(
        Vec2 point,
        Vec2 center,
        double radius,
        Vec2 start,
        Vec2 end,
        bool isCcw) =>
        point.DistanceTo(ClosestPointOnArc(point, center, radius, start, end, isCcw));

    public static bool IntersectLines(Vec2 a1, Vec2 a2, Vec2 b1, Vec2 b2, out Vec2 intersection)
    {
        Vec2 da = a2 - a1;
        Vec2 db = b2 - b1;
        double denom = da.Cross(db);
        if (Math.Abs(denom) <= Tolerances.GeoEps * Math.Max(1.0, da.Length * db.Length))
        {
            intersection = default;
            return false;
        }
        double t = (b1 - a1).Cross(db) / denom;
        intersection = a1 + da * t;
        return true;
    }

    public static bool IntersectSegments(
        Vec2 a1,
        Vec2 a2,
        Vec2 b1,
        Vec2 b2,
        out Vec2 intersection,
        double eps = Tolerances.MergePointEps)
    {
        Vec2 da = a2 - a1;
        Vec2 db = b2 - b1;
        double lenA = da.Length;
        double lenB = db.Length;
        if (lenA <= Tolerances.GeoEps || lenB <= Tolerances.GeoEps)
        {
            intersection = default;
            return false;
        }
        double denom = da.Cross(db);
        if (Math.Abs(denom) <= Tolerances.AngleEps * lenA * lenB)
        {
            intersection = default;
            return false;
        }

        Vec2 diff = b1 - a1;
        double t = diff.Cross(db) / denom;
        double u = diff.Cross(da) / denom;
        double tolT = eps / lenA;
        double tolU = eps / lenB;
        if (t >= -tolT && t <= 1.0 + tolT && u >= -tolU && u <= 1.0 + tolU)
        {
            t = Math.Clamp(t, 0.0, 1.0);
            intersection = a1 + da * t;
            return true;
        }

        intersection = default;
        return false;
    }

    public static IReadOnlyList<Vec2> IntersectLineCircle(Vec2 a, Vec2 b, Vec2 center, double radius)
    {
        Vec2 d = b - a;
        double lenSq = d.LengthSquared;
        if (lenSq <= Tolerances.GeoEps * Tolerances.GeoEps || radius <= Tolerances.GeoEps)
        {
            return [];
        }

        Vec2 f = a - center;
        double bCoef = 2.0 * f.Dot(d);
        double cCoef = f.LengthSquared - radius * radius;
        double disc = bCoef * bCoef - 4.0 * lenSq * cCoef;
        double scaleTol = Tolerances.GeoEps * lenSq * Math.Max(1.0, radius);

        if (disc < -scaleTol)
        {
            return [];
        }

        if (disc <= scaleTol)
        {
            double t = -bCoef / (2.0 * lenSq);
            return [a + d * t];
        }

        double sqrtDisc = Math.Sqrt(disc);
        double t1 = (-bCoef - sqrtDisc) / (2.0 * lenSq);
        double t2 = (-bCoef + sqrtDisc) / (2.0 * lenSq);
        return [a + d * t1, a + d * t2];
    }

    public static IReadOnlyList<Vec2> IntersectSegmentCircle(
        Vec2 a,
        Vec2 b,
        Vec2 center,
        double radius,
        double eps = Tolerances.MergePointEps)
    {
        double len = a.DistanceTo(b);
        if (len <= Tolerances.GeoEps)
        {
            return [];
        }

        double tolT = eps / len;
        Vec2 d = b - a;
        double lenSq = d.LengthSquared;
        var raw = IntersectLineCircle(a, b, center, radius);
        if (raw.Count == 0)
        {
            return raw;
        }

        var hits = new List<Vec2>(raw.Count);
        foreach (Vec2 p in raw)
        {
            double t = (p - a).Dot(d) / lenSq;
            if (t >= -tolT && t <= 1.0 + tolT)
            {
                hits.Add(a + d * Math.Clamp(t, 0.0, 1.0));
            }
        }
        return hits;
    }

    public static IReadOnlyList<Vec2> IntersectSegmentArc(
        Vec2 a,
        Vec2 b,
        Vec2 center,
        double radius,
        Vec2 arcStart,
        Vec2 arcEnd,
        bool isCcw,
        double eps = Tolerances.MergePointEps)
    {
        var circleHits = IntersectSegmentCircle(a, b, center, radius, eps);
        if (circleHits.Count == 0)
        {
            return circleHits;
        }

        double startAngle = (arcStart - center).Angle();
        double endAngle = (arcEnd - center).Angle();
        double angleTol = Math.Max(Tolerances.AngleEps, eps / Math.Max(radius, Tolerances.GeoEps));

        var result = new List<Vec2>(circleHits.Count);
        foreach (Vec2 p in circleHits)
        {
            double angle = (p - center).Angle();
            if (IsAngleOnArc(angle, startAngle, endAngle, isCcw, angleTol))
            {
                result.Add(p);
            }
        }
        return result;
    }

    public static IReadOnlyList<Vec2> IntersectCircleCircle(
        Vec2 c1,
        double r1,
        Vec2 c2,
        double r2,
        double eps = Tolerances.MergePointEps)
    {
        Vec2 diff = c2 - c1;
        double d = diff.Length;
        if (d <= Tolerances.GeoEps)
        {
            return []; // Concentric or coincident centers
        }

        if (d > r1 + r2 + eps || d < Math.Abs(r1 - r2) - eps)
        {
            return [];
        }

        double a = (r1 * r1 - r2 * r2 + d * d) / (2.0 * d);
        double hSq = r1 * r1 - a * a;
        Vec2 dir = diff / d;
        Vec2 p0 = c1 + dir * a;

        if (hSq <= eps * Math.Max(r1, r2))
        {
            return [p0];
        }

        double h = Math.Sqrt(Math.Max(0.0, hSq));
        Vec2 perp = dir.Perpendicular() * h;
        return [p0 + perp, p0 - perp];
    }

    public static IReadOnlyList<Vec2> IntersectArcArc(
        Vec2 c1,
        double r1,
        Vec2 s1,
        Vec2 e1,
        bool ccw1,
        Vec2 c2,
        double r2,
        Vec2 s2,
        Vec2 e2,
        bool ccw2,
        double eps = Tolerances.MergePointEps)
    {
        var circleHits = IntersectCircleCircle(c1, r1, c2, r2, eps);
        if (circleHits.Count == 0)
        {
            return circleHits;
        }

        double s1Ang = (s1 - c1).Angle();
        double e1Ang = (e1 - c1).Angle();
        double s2Ang = (s2 - c2).Angle();
        double e2Ang = (e2 - c2).Angle();
        double tol1 = Math.Max(Tolerances.AngleEps, eps / Math.Max(r1, Tolerances.GeoEps));
        double tol2 = Math.Max(Tolerances.AngleEps, eps / Math.Max(r2, Tolerances.GeoEps));

        var result = new List<Vec2>(circleHits.Count);
        foreach (Vec2 p in circleHits)
        {
            if (IsAngleOnArc((p - c1).Angle(), s1Ang, e1Ang, ccw1, tol1) &&
                IsAngleOnArc((p - c2).Angle(), s2Ang, e2Ang, ccw2, tol2))
            {
                result.Add(p);
            }
        }
        return result;
    }
}
