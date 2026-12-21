using ParaDraft.Core;

namespace ParaDraft.Document;

public sealed record HatchGeometry(
    IReadOnlyList<ClosedProfileLoop> Loops,
    double NetAreaMm2,
    IReadOnlyList<(Vec2 Start, Vec2 End)> PatternLines,
    IReadOnlyList<Vec2> PatternDots
);

/// <summary>
/// Resolves closed outer/hole boundary loops and generates clipped pattern geometry for HatchRegion (SPEC 8.2).
/// </summary>
public static class HatchLoopResolver
{
    public static HatchGeometry Resolve(CadDocument document, HatchRegion hatch)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(hatch);

        var curves = new List<ProfileCurve>();
        foreach (Guid id in hatch.BoundaryEntityIds)
        {
            switch (document.GetEntity(id))
            {
                case LineEntity l when document.GetPoint(l.StartPointId) is { } a && document.GetPoint(l.EndPointId) is { } b:
                    curves.Add(new ProfileLineSegment(l.Id, new Vec2(a.X, a.Y), new Vec2(b.X, b.Y)));
                    break;
                case CircleEntity c when document.GetPoint(c.CenterPointId) is { } cp:
                    curves.Add(new ProfileFullCircle(c.Id, new Vec2(cp.X, cp.Y), c.Radius));
                    break;
                case ArcEntity a when document.GetPoint(a.CenterPointId) is { } cp &&
                                      document.GetPoint(a.StartPointId) is { } sp &&
                                      document.GetPoint(a.EndPointId) is { } ep:
                    curves.Add(new ProfileArcSegment(
                        a.Id,
                        new Vec2(cp.X, cp.Y),
                        a.Radius,
                        new Vec2(sp.X, sp.Y),
                        new Vec2(ep.X, ep.Y),
                        a.IsCounterClockwise));
                    break;
            }
        }

        IReadOnlyList<ClosedProfileLoop> loops = HalfEdgeLoopFinder.FindClosedLoops(curves);
        if (loops.Count == 0)
        {
            return new HatchGeometry([], 0.0, [], []);
        }

        double netArea = 0.0;
        BoundingBox2D totalBounds = BoundingBox2D.Empty;
        foreach (ClosedProfileLoop loop in loops)
        {
            netArea += loop.IsHole ? -loop.SignedArea : loop.SignedArea;
            totalBounds = totalBounds.Union(loop.Bounds);
        }

        var lines = new List<(Vec2 Start, Vec2 End)>();
        var dots = new List<Vec2>();

        double spacing = Math.Clamp(hatch.Scale, 0.1, 10.0) * 3.0;
        if (hatch.Pattern is HatchPattern.Ansi31 or HatchPattern.Cross)
        {
            GenerateScanLines(loops, totalBounds, UnitConverter.DegreesToRadians(hatch.AngleDeg), spacing, lines);
            if (hatch.Pattern == HatchPattern.Cross)
            {
                GenerateScanLines(loops, totalBounds, UnitConverter.DegreesToRadians(hatch.AngleDeg + 90.0), spacing, lines);
            }
        }
        else if (hatch.Pattern == HatchPattern.Dots)
        {
            GenerateDotGrid(loops, totalBounds, UnitConverter.DegreesToRadians(hatch.AngleDeg), spacing, dots);
        }

        return new HatchGeometry(loops, netArea, lines, dots);
    }

    private static void GenerateScanLines(
        IReadOnlyList<ClosedProfileLoop> loops,
        BoundingBox2D bounds,
        double angleRad,
        double spacing,
        List<(Vec2 Start, Vec2 End)> output)
    {
        Vec2 dir = Vec2.FromPolar(1.0, angleRad);
        Vec2 normal = dir.Perpendicular();
        Vec2 center = bounds.Center;
        double diag = Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height) * 0.6 + spacing;

        for (double offset = -diag; offset <= diag; offset += spacing)
        {
            Vec2 lineOrigin = center + normal * offset;
            Vec2 pA = lineOrigin - dir * diag;
            Vec2 pB = lineOrigin + dir * diag;

            var hits = new List<double>();
            foreach (ClosedProfileLoop loop in loops)
            {
                CollectLineLoopIntersections(pA, pB, dir, lineOrigin, loop, hits);
            }

            if (hits.Count < 2) continue;
            hits.Sort();

            for (int i = 0; i + 1 < hits.Count; i += 2)
            {
                double t0 = hits[i];
                double t1 = hits[i + 1];
                if (t1 - t0 > 1e-4)
                {
                    output.Add((lineOrigin + dir * t0, lineOrigin + dir * t1));
                }
            }
        }
    }

    private static void GenerateDotGrid(
        IReadOnlyList<ClosedProfileLoop> loops,
        BoundingBox2D bounds,
        double angleRad,
        double spacing,
        List<Vec2> output)
    {
        Vec2 dir = Vec2.FromPolar(1.0, angleRad);
        Vec2 normal = dir.Perpendicular();
        Vec2 center = bounds.Center;
        double diag = Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height) * 0.6 + spacing;

        for (double offset = -diag; offset <= diag; offset += spacing)
        {
            Vec2 lineOrigin = center + normal * offset;
            Vec2 pA = lineOrigin - dir * diag;
            Vec2 pB = lineOrigin + dir * diag;

            var hits = new List<double>();
            foreach (ClosedProfileLoop loop in loops)
            {
                CollectLineLoopIntersections(pA, pB, dir, lineOrigin, loop, hits);
            }

            if (hits.Count < 2) continue;
            hits.Sort();

            for (int i = 0; i + 1 < hits.Count; i += 2)
            {
                double tStart = Math.Ceiling(hits[i] / spacing) * spacing;
                for (double t = tStart; t <= hits[i + 1] - 1e-4; t += spacing)
                {
                    output.Add(lineOrigin + dir * t);
                }
            }
        }
    }

    private static void CollectLineLoopIntersections(
        Vec2 pA,
        Vec2 pB,
        Vec2 dir,
        Vec2 origin,
        ClosedProfileLoop loop,
        List<double> tValues)
    {
        foreach (ProfileCurve seg in loop.Segments)
        {
            switch (seg)
            {
                case ProfileLineSegment l:
                {
                    // Half-open Y/parameter rule on endpoints avoids double-counting vertices
                    Vec2 da = l.Start - origin;
                    Vec2 db = l.End - origin;
                    double nA = dir.Cross(da);
                    double nB = dir.Cross(db);
                    if ((nA > 0) != (nB > 0))
                    {
                        if (Geometry2D.IntersectLines(pA, pB, l.Start, l.End, out Vec2 hit))
                        {
                            tValues.Add((hit - origin).Dot(dir));
                        }
                    }
                    break;
                }

                case ProfileFullCircle c:
                {
                    IReadOnlyList<Vec2> hits = Geometry2D.IntersectLineCircle(pA, pB, c.Center, c.Radius);
                    if (hits.Count == 2)
                    {
                        tValues.Add((hits[0] - origin).Dot(dir));
                        tValues.Add((hits[1] - origin).Dot(dir));
                    }
                    break;
                }

                case ProfileArcSegment a:
                {
                    double sAng = (a.Start - a.Center).Angle();
                    double eAng = (a.End - a.Center).Angle();
                    foreach (Vec2 hit in Geometry2D.IntersectLineCircle(pA, pB, a.Center, a.Radius))
                    {
                        double ang = (hit - a.Center).Angle();
                        if (Geometry2D.IsAngleOnArc(ang, sAng, eAng, a.IsCcw, 1e-6))
                        {
                            tValues.Add((hit - origin).Dot(dir));
                        }
                    }
                    break;
                }
            }
        }
    }
}
