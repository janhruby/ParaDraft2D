namespace ParaDraft.Core;

public abstract record ProfileCurve(Guid SourceId);

public sealed record ProfileLineSegment(Guid SourceId, Vec2 Start, Vec2 End) : ProfileCurve(SourceId);

public sealed record ProfileArcSegment(
    Guid SourceId,
    Vec2 Center,
    double Radius,
    Vec2 Start,
    Vec2 End,
    bool IsCcw
) : ProfileCurve(SourceId);

public sealed record ProfileFullCircle(Guid SourceId, Vec2 Center, double Radius) : ProfileCurve(SourceId);

public sealed record ClosedProfileLoop(
    IReadOnlyList<ProfileCurve> Segments,
    double SignedArea,
    bool IsHole,
    int ParentLoopIndex,
    BoundingBox2D Bounds
);

/// <summary>
/// Extracts minimal closed loops and outer/hole winding parity from planar lines, arcs, and circles.
/// </summary>
public static class HalfEdgeLoopFinder
{
    private sealed class VertexNode
    {
        public int Id { get; }
        public Vec2 Position { get; set; }
        public List<HalfEdge> Outgoing { get; } = [];

        public VertexNode(int id, Vec2 position)
        {
            Id = id;
            Position = position;
        }
    }

    private sealed class HalfEdge
    {
        public int StartVertex;
        public int EndVertex;
        public HalfEdge Twin = null!;
        public ProfileCurve Curve = null!;
        public double OutgoingTangentAngle;
        public double SignedCurvature;
        public bool Visited;
        public bool Removed;
    }

    public static IReadOnlyList<ClosedProfileLoop> FindClosedLoops(IEnumerable<ProfileCurve> curves)
    {
        var rawCircles = new List<ProfileFullCircle>();
        var openCurves = new List<ProfileCurve>();

        foreach (ProfileCurve curve in curves)
        {
            switch (curve)
            {
                case ProfileFullCircle circle when circle.Radius > Tolerances.GeoEps:
                    rawCircles.Add(circle);
                    break;
                case ProfileLineSegment line when line.Start.DistanceTo(line.End) > Tolerances.MergePointEps:
                    openCurves.Add(line);
                    break;
                case ProfileArcSegment arc when arc.Radius > Tolerances.GeoEps &&
                                                Geometry2D.GetArcSweepRadians(
                                                    (arc.Start - arc.Center).Angle(),
                                                    (arc.End - arc.Center).Angle(),
                                                    arc.IsCcw) > Tolerances.AngleEps:
                    openCurves.Add(arc);
                    break;
            }
        }

        var loops = new List<ClosedProfileLoop>();

        foreach (ProfileFullCircle circle in rawCircles)
        {
            double area = Math.PI * circle.Radius * circle.Radius;
            var bounds = BoundingBox2D.FromCircle(circle.Center, circle.Radius);
            loops.Add(new ClosedProfileLoop([circle], area, false, -1, bounds));
        }

        if (openCurves.Count > 0)
        {
            var splitSegments = SplitAtIntersectionsAndTJunctions(openCurves);
            var planarFaces = ExtractPlanarFaces(splitSegments);
            loops.AddRange(planarFaces);
        }

        return ClassifyHoles(loops);
    }

    private static List<ProfileCurve> SplitAtIntersectionsAndTJunctions(List<ProfileCurve> curves)
    {
        var splitPoints = new List<List<Vec2>>(curves.Count);
        for (int i = 0; i < curves.Count; i++)
        {
            splitPoints.Add([]);
        }

        for (int i = 0; i < curves.Count; i++)
        {
            for (int j = i + 1; j < curves.Count; j++)
            {
                var hits = IntersectCurves(curves[i], curves[j]);
                foreach (Vec2 p in hits)
                {
                    AddPointIfInterior(curves[i], p, splitPoints[i]);
                    AddPointIfInterior(curves[j], p, splitPoints[j]);
                }

                // Also check endpoints of curve j lying strictly inside curve i (T-junctions)
                var (jStart, jEnd) = GetEndpoints(curves[j]);
                AddPointIfInterior(curves[i], jStart, splitPoints[i]);
                AddPointIfInterior(curves[i], jEnd, splitPoints[i]);

                var (iStart, iEnd) = GetEndpoints(curves[i]);
                AddPointIfInterior(curves[j], iStart, splitPoints[j]);
                AddPointIfInterior(curves[j], iEnd, splitPoints[j]);
            }
        }

        var result = new List<ProfileCurve>(curves.Count);
        for (int i = 0; i < curves.Count; i++)
        {
            ProfileCurve curve = curves[i];
            List<Vec2> pts = splitPoints[i];
            if (pts.Count == 0)
            {
                result.Add(curve);
                continue;
            }

            if (curve is ProfileLineSegment line)
            {
                Vec2 d = line.End - line.Start;
                double lenSq = d.LengthSquared;
                var ts = pts
                    .Select(p => Math.Clamp((p - line.Start).Dot(d) / lenSq, 0.0, 1.0))
                    .Where(t => t > 0.0 && t < 1.0)
                    .OrderBy(t => t)
                    .ToList();

                var distinct = DeduplicateMonotonic(ts, Tolerances.MergePointEps / Math.Sqrt(lenSq));
                Vec2 prev = line.Start;
                foreach (double t in distinct)
                {
                    Vec2 next = line.Start + d * t;
                    if (prev.DistanceTo(next) > Tolerances.MergePointEps)
                    {
                        result.Add(new ProfileLineSegment(line.SourceId, prev, next));
                        prev = next;
                    }
                }
                if (prev.DistanceTo(line.End) > Tolerances.MergePointEps)
                {
                    result.Add(new ProfileLineSegment(line.SourceId, prev, line.End));
                }
            }
            else if (curve is ProfileArcSegment arc)
            {
                double startAngle = (arc.Start - arc.Center).Angle();
                double endAngle = (arc.End - arc.Center).Angle();
                double totalSweep = Geometry2D.GetArcSweepRadians(startAngle, endAngle, arc.IsCcw);
                double angleEps = Tolerances.MergePointEps / Math.Max(arc.Radius, Tolerances.GeoEps);

                var deltas = pts
                    .Select(p =>
                    {
                        double ang = (p - arc.Center).Angle();
                        return arc.IsCcw
                            ? UnitConverter.NormalizeAngleZeroToTwoPi(ang - startAngle)
                            : UnitConverter.NormalizeAngleZeroToTwoPi(startAngle - ang);
                    })
                    .Where(delta => delta > angleEps && delta < totalSweep - angleEps)
                    .OrderBy(delta => delta)
                    .ToList();

                var distinct = DeduplicateMonotonic(deltas, angleEps);
                Vec2 prev = arc.Start;
                foreach (double delta in distinct)
                {
                    double ang = arc.IsCcw ? startAngle + delta : startAngle - delta;
                    Vec2 next = arc.Center + Vec2.FromPolar(arc.Radius, ang);
                    if (prev.DistanceTo(next) > Tolerances.MergePointEps)
                    {
                        result.Add(new ProfileArcSegment(arc.SourceId, arc.Center, arc.Radius, prev, next, arc.IsCcw));
                        prev = next;
                    }
                }
                if (prev.DistanceTo(arc.End) > Tolerances.MergePointEps)
                {
                    result.Add(new ProfileArcSegment(arc.SourceId, arc.Center, arc.Radius, prev, arc.End, arc.IsCcw));
                }
            }
        }

        return result;
    }

    private static List<double> DeduplicateMonotonic(List<double> sorted, double eps)
    {
        var output = new List<double>();
        foreach (double val in sorted)
        {
            if (output.Count == 0 || val - output[^1] > eps)
            {
                output.Add(val);
            }
        }
        return output;
    }

    private static (Vec2 Start, Vec2 End) GetEndpoints(ProfileCurve curve) => curve switch
    {
        ProfileLineSegment line => (line.Start, line.End),
        ProfileArcSegment arc => (arc.Start, arc.End),
        _ => (Vec2.Zero, Vec2.Zero)
    };

    private static void AddPointIfInterior(ProfileCurve curve, Vec2 p, List<Vec2> splitList)
    {
        if (curve is ProfileLineSegment line)
        {
            if (p.DistanceTo(line.Start) <= Tolerances.MergePointEps ||
                p.DistanceTo(line.End) <= Tolerances.MergePointEps)
            {
                return;
            }
            if (Geometry2D.DistancePointToSegment(p, line.Start, line.End) <= Tolerances.MergePointEps)
            {
                splitList.Add(p);
            }
        }
        else if (curve is ProfileArcSegment arc)
        {
            if (p.DistanceTo(arc.Start) <= Tolerances.MergePointEps ||
                p.DistanceTo(arc.End) <= Tolerances.MergePointEps)
            {
                return;
            }
            if (Geometry2D.DistancePointToArc(p, arc.Center, arc.Radius, arc.Start, arc.End, arc.IsCcw) <= Tolerances.MergePointEps)
            {
                splitList.Add(p);
            }
        }
    }

    private static IReadOnlyList<Vec2> IntersectCurves(ProfileCurve a, ProfileCurve b) => (a, b) switch
    {
        (ProfileLineSegment l1, ProfileLineSegment l2) =>
            Geometry2D.IntersectSegments(l1.Start, l1.End, l2.Start, l2.End, out var hit) ? [hit] : [],
        (ProfileLineSegment l, ProfileArcSegment arc) =>
            Geometry2D.IntersectSegmentArc(l.Start, l.End, arc.Center, arc.Radius, arc.Start, arc.End, arc.IsCcw),
        (ProfileArcSegment arc, ProfileLineSegment l) =>
            Geometry2D.IntersectSegmentArc(l.Start, l.End, arc.Center, arc.Radius, arc.Start, arc.End, arc.IsCcw),
        (ProfileArcSegment a1, ProfileArcSegment a2) =>
            Geometry2D.IntersectArcArc(a1.Center, a1.Radius, a1.Start, a1.End, a1.IsCcw, a2.Center, a2.Radius, a2.Start, a2.End, a2.IsCcw),
        _ => []
    };

    private static List<ClosedProfileLoop> ExtractPlanarFaces(List<ProfileCurve> segments)
    {
        var vertices = new List<VertexNode>();

        int GetOrCreateVertex(Vec2 pos)
        {
            for (int i = 0; i < vertices.Count; i++)
            {
                if (vertices[i].Position.DistanceTo(pos) <= Tolerances.MergePointEps)
                {
                    return i;
                }
            }
            int id = vertices.Count;
            vertices.Add(new VertexNode(id, pos));
            return id;
        }

        var allHalfEdges = new List<HalfEdge>(segments.Count * 2);
        var seenEdges = new HashSet<(int A, int B, bool IsArc, int ArcDir)>();

        foreach (ProfileCurve seg in segments)
        {
            var (startPos, endPos) = GetEndpoints(seg);
            int u = GetOrCreateVertex(startPos);
            int v = GetOrCreateVertex(endPos);
            if (u == v)
            {
                continue;
            }

            // Avoid duplicate identical straight edges between same vertices
            if (seg is ProfileLineSegment)
            {
                int minV = Math.Min(u, v);
                int maxV = Math.Max(u, v);
                if (!seenEdges.Add((minV, maxV, false, 0)))
                {
                    continue;
                }
            }

            Vec2 snappedStart = vertices[u].Position;
            Vec2 snappedEnd = vertices[v].Position;

            ProfileCurve forwardCurve;
            ProfileCurve backwardCurve;
            double fwdAngle, bwdAngle, fwdCurv, bwdCurv;

            if (seg is ProfileArcSegment arc)
            {
                forwardCurve = new ProfileArcSegment(arc.SourceId, arc.Center, arc.Radius, snappedStart, snappedEnd, arc.IsCcw);
                backwardCurve = new ProfileArcSegment(arc.SourceId, arc.Center, arc.Radius, snappedEnd, snappedStart, !arc.IsCcw);

                double startRadAngle = (snappedStart - arc.Center).Angle();
                double endRadAngle = (snappedEnd - arc.Center).Angle();

                fwdAngle = UnitConverter.NormalizeAngleZeroToTwoPi(
                    startRadAngle + (arc.IsCcw ? Math.PI * 0.5 : -Math.PI * 0.5));
                bwdAngle = UnitConverter.NormalizeAngleZeroToTwoPi(
                    endRadAngle + (!arc.IsCcw ? Math.PI * 0.5 : -Math.PI * 0.5));

                fwdCurv = arc.IsCcw ? 1.0 / arc.Radius : -1.0 / arc.Radius;
                bwdCurv = -fwdCurv;
            }
            else
            {
                forwardCurve = new ProfileLineSegment(seg.SourceId, snappedStart, snappedEnd);
                backwardCurve = new ProfileLineSegment(seg.SourceId, snappedEnd, snappedStart);
                fwdAngle = UnitConverter.NormalizeAngleZeroToTwoPi((snappedEnd - snappedStart).Angle());
                bwdAngle = UnitConverter.NormalizeAngleZeroToTwoPi((snappedStart - snappedEnd).Angle());
                fwdCurv = 0.0;
                bwdCurv = 0.0;
            }

            var eFwd = new HalfEdge
            {
                StartVertex = u,
                EndVertex = v,
                Curve = forwardCurve,
                OutgoingTangentAngle = fwdAngle,
                SignedCurvature = fwdCurv
            };
            var eBwd = new HalfEdge
            {
                StartVertex = v,
                EndVertex = u,
                Curve = backwardCurve,
                OutgoingTangentAngle = bwdAngle,
                SignedCurvature = bwdCurv
            };
            eFwd.Twin = eBwd;
            eBwd.Twin = eFwd;

            vertices[u].Outgoing.Add(eFwd);
            vertices[v].Outgoing.Add(eBwd);
            allHalfEdges.Add(eFwd);
            allHalfEdges.Add(eBwd);
        }

        // Iteratively prune degree-1 dangling edges
        bool pruned;
        do
        {
            pruned = false;
            foreach (VertexNode v in vertices)
            {
                int activeCount = 0;
                HalfEdge? sole = null;
                foreach (HalfEdge e in v.Outgoing)
                {
                    if (!e.Removed)
                    {
                        activeCount++;
                        sole = e;
                    }
                }
                if (activeCount == 1 && sole is not null)
                {
                    sole.Removed = true;
                    sole.Twin.Removed = true;
                    pruned = true;
                }
            }
        }
        while (pruned);

        // Remove pruned edges and sort remaining outgoing edges CCW by tangent angle, then signed curvature
        foreach (VertexNode v in vertices)
        {
            v.Outgoing.RemoveAll(e => e.Removed);
            v.Outgoing.Sort((a, b) =>
            {
                int cmp = a.OutgoingTangentAngle.CompareTo(b.OutgoingTangentAngle);
                return cmp != 0 ? cmp : a.SignedCurvature.CompareTo(b.SignedCurvature);
            });
        }

        var faces = new List<ClosedProfileLoop>();

        foreach (HalfEdge startEdge in allHalfEdges)
        {
            if (startEdge.Removed || startEdge.Visited)
            {
                continue;
            }

            var cycle = new List<HalfEdge>();
            HalfEdge curr = startEdge;
            bool valid = true;

            while (!curr.Visited)
            {
                curr.Visited = true;
                cycle.Add(curr);

                var outgoing = vertices[curr.EndVertex].Outgoing;
                if (outgoing.Count == 0)
                {
                    valid = false;
                    break;
                }

                int twinIdx = outgoing.IndexOf(curr.Twin);
                if (twinIdx < 0)
                {
                    valid = false;
                    break;
                }

                int nextIdx = (twinIdx - 1 + outgoing.Count) % outgoing.Count;
                curr = outgoing[nextIdx];

                if (cycle.Count > allHalfEdges.Count)
                {
                    valid = false;
                    break;
                }
            }

            if (!valid || !ReferenceEquals(curr, startEdge) || cycle.Count < 2)
            {
                continue;
            }

            double signedArea = ComputeSignedArea(cycle);
            if (signedArea > Tolerances.GeoEps)
            {
                var curves = new List<ProfileCurve>(cycle.Count);
                var bounds = BoundingBox2D.Empty;
                foreach (HalfEdge edge in cycle)
                {
                    curves.Add(edge.Curve);
                    bounds = bounds.Union(GetCurveBounds(edge.Curve));
                }

                faces.Add(new ClosedProfileLoop(curves, signedArea, false, -1, bounds));
            }
        }

        return faces;
    }

    private static double ComputeSignedArea(List<HalfEdge> cycle)
    {
        double area2 = 0.0;
        double arcCorrection = 0.0;

        foreach (HalfEdge edge in cycle)
        {
            var (p0, p1) = GetEndpoints(edge.Curve);
            area2 += p0.Cross(p1);

            if (edge.Curve is ProfileArcSegment arc)
            {
                double startAng = (arc.Start - arc.Center).Angle();
                double endAng = (arc.End - arc.Center).Angle();
                double sweep = Geometry2D.GetArcSweepRadians(startAng, endAng, arc.IsCcw);
                double signedSweep = arc.IsCcw ? sweep : -sweep;
                arcCorrection += 0.5 * arc.Radius * arc.Radius * (signedSweep - Math.Sin(signedSweep));
            }
        }

        return 0.5 * area2 + arcCorrection;
    }

    private static BoundingBox2D GetCurveBounds(ProfileCurve curve) => curve switch
    {
        ProfileLineSegment l => BoundingBox2D.FromPoints(l.Start, l.End),
        ProfileArcSegment a => BoundingBox2D.FromArc(a.Center, a.Radius, a.Start, a.End, a.IsCcw),
        ProfileFullCircle c => BoundingBox2D.FromCircle(c.Center, c.Radius),
        _ => BoundingBox2D.Empty
    };

    private static IReadOnlyList<ClosedProfileLoop> ClassifyHoles(List<ClosedProfileLoop> loops)
    {
        if (loops.Count <= 1)
        {
            return loops;
        }

        // Order descending by area so outer containers appear before inner loops
        var sorted = loops.OrderByDescending(l => l.SignedArea).ToList();
        var samplePoints = sorted.Select(GetInteriorSamplePoint).ToArray();
        var parents = new int[sorted.Count];
        var depth = new int[sorted.Count];

        for (int i = 0; i < sorted.Count; i++)
        {
            parents[i] = -1;
            Vec2 pt = samplePoints[i];
            for (int j = i - 1; j >= 0; j--)
            {
                if (sorted[j].Bounds.Contains(pt) && IsPointInsideLoop(pt, sorted[j]))
                {
                    parents[i] = j;
                    depth[i] = depth[j] + 1;
                    break;
                }
            }
        }

        var result = new List<ClosedProfileLoop>(sorted.Count);
        for (int i = 0; i < sorted.Count; i++)
        {
            bool isHole = (depth[i] % 2) == 1;
            result.Add(sorted[i] with { IsHole = isHole, ParentLoopIndex = parents[i] });
        }

        return result;
    }

    private static Vec2 GetInteriorSamplePoint(ClosedProfileLoop loop)
    {
        ProfileCurve first = loop.Segments[0];
        if (first is ProfileFullCircle circle)
        {
            return circle.Center;
        }
        if (first is ProfileLineSegment line)
        {
            Vec2 mid = Vec2.Lerp(line.Start, line.End, 0.5);
            Vec2 dir = (line.End - line.Start).Normalized();
            Vec2 inward = dir.Perpendicular(); // Left of CCW edge
            double nudge = Math.Min(1e-3, line.Start.DistanceTo(line.End) * 0.05);
            return mid + inward * nudge;
        }
        if (first is ProfileArcSegment arc)
        {
            double sAng = (arc.Start - arc.Center).Angle();
            double eAng = (arc.End - arc.Center).Angle();
            double sweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCcw);
            double midAng = arc.IsCcw ? sAng + sweep * 0.5 : sAng - sweep * 0.5;
            Vec2 onArc = arc.Center + Vec2.FromPolar(arc.Radius, midAng);
            Vec2 radialOut = Vec2.FromPolar(1.0, midAng);
            Vec2 inward = arc.IsCcw ? -radialOut : radialOut;
            double nudge = Math.Min(1e-3, arc.Radius * 0.05);
            return onArc + inward * nudge;
        }
        return loop.Bounds.Center;
    }

    private static bool IsPointInsideLoop(Vec2 p, ClosedProfileLoop loop)
    {
        if (loop.Segments.Count == 1 && loop.Segments[0] is ProfileFullCircle circle)
        {
            return p.DistanceSquaredTo(circle.Center) < circle.Radius * circle.Radius;
        }

        // Flatten arcs densely within CurveChordTolMm (capped cleanly) and use even-odd ray casting
        var poly = new List<Vec2>();
        foreach (ProfileCurve seg in loop.Segments)
        {
            if (seg is ProfileLineSegment line)
            {
                poly.Add(line.Start);
            }
            else if (seg is ProfileArcSegment arc)
            {
                double sAng = (arc.Start - arc.Center).Angle();
                double eAng = (arc.End - arc.Center).Angle();
                double sweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCcw);
                int steps = Math.Clamp((int)Math.Ceiling(sweep / 0.1), 4, 64);
                for (int k = 0; k < steps; k++)
                {
                    double t = (double)k / steps;
                    double ang = arc.IsCcw ? sAng + sweep * t : sAng - sweep * t;
                    poly.Add(arc.Center + Vec2.FromPolar(arc.Radius, ang));
                }
            }
        }

        bool inside = false;
        int n = poly.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vec2 vi = poly[i];
            Vec2 vj = poly[j];
            if ((vi.Y > p.Y) != (vj.Y > p.Y) &&
                p.X < (vj.X - vi.X) * (p.Y - vi.Y) / (vj.Y - vi.Y) + vi.X)
            {
                inside = !inside;
            }
        }
        return inside;
    }
}
