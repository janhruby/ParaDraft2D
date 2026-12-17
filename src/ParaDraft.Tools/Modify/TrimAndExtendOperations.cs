using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.Modify;

/// <summary>
/// Trims a Line, Arc, or Circle segment between its two closest boundary intersections (SPEC 7.5).
/// </summary>
public static class TrimOperation
{
    public static ModifyResult Trim(DocumentSession session, Guid targetEntityId, Vec2 pickPoint)
    {
        ArgumentNullException.ThrowIfNull(session);
        CadDocument doc = session.Document;
        SketchEntity? target = doc.GetEntity(targetEntityId);
        if (target is null)
        {
            return new ModifyResult(false, "Target entity not found.");
        }

        return target switch
        {
            LineEntity line => TrimLine(session, doc, line, pickPoint),
            CircleEntity circle => TrimCircle(session, doc, circle, pickPoint),
            ArcEntity arc => TrimArc(session, doc, arc, pickPoint),
            _ => new ModifyResult(false, "Only lines, circles, and arcs can be trimmed.")
        };
    }

    private static ModifyResult TrimLine(DocumentSession session, CadDocument doc, LineEntity line, Vec2 pickPoint)
    {
        if (doc.GetPoint(line.StartPointId) is not { } sPt || doc.GetPoint(line.EndPointId) is not { } ePt)
            return new ModifyResult(false, "Line endpoints missing.");

        var a = new Vec2(sPt.X, sPt.Y);
        var b = new Vec2(ePt.X, ePt.Y);
        Vec2 ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq <= Tolerances.GeoEps * Tolerances.GeoEps)
            return new ModifyResult(false, "Degenerate line.");

        var hits = CollectIntersectionsWithLine(doc, line.Id, a, b)
            .Select(h => (T: Math.Clamp((h.Point - a).Dot(ab) / lenSq, 0.0, 1.0), h.Point, h.BoundaryId))
            .Where(x => x.T > 1e-6 && x.T < 1.0 - 1e-6)
            .OrderBy(x => x.T)
            .ToList();

        if (hits.Count == 0)
            return new ModifyResult(false, "No intersection found to trim line.");

        double tPick = Math.Clamp((pickPoint - a).Dot(ab) / lenSq, 0.0, 1.0);

        // Find interval [lower, upper] enclosing tPick
        (double T, Vec2 Point, Guid BoundaryId)? lower = null;
        (double T, Vec2 Point, Guid BoundaryId)? upper = null;
        foreach (var h in hits)
        {
            if (h.T <= tPick) lower = h;
            else if (upper is null) upper = h;
        }

        session.History.BeginTransaction("Trim Line");
        var created = new List<Guid>();

        if (lower is null && upper is { } uHit)
        {
            // Trim start side [0 .. uHit.T] -> keep [uHit.T .. 1]
            var newStart = new PointEntity { LayerId = line.LayerId, X = uHit.Point.X, Y = uHit.Point.Y };
            var newLine = new LineEntity
            {
                LayerId = line.LayerId,
                StartPointId = newStart.Id,
                EndPointId = ePt.Id,
                IsConstruction = line.IsConstruction
            };
            session.History.Execute(new RemoveEntitiesCommand([line.Id]));
            session.History.Execute(new AddEntitiesCommand([newStart, newLine]));
            AttachPointOnBoundary(session, newStart.Id, uHit.BoundaryId);
            created.AddRange([newStart.Id, newLine.Id]);
        }
        else if (upper is null && lower is { } lHit)
        {
            // Trim end side [lHit.T .. 1] -> keep [0 .. lHit.T]
            var newEnd = new PointEntity { LayerId = line.LayerId, X = lHit.Point.X, Y = lHit.Point.Y };
            var newLine = new LineEntity
            {
                LayerId = line.LayerId,
                StartPointId = sPt.Id,
                EndPointId = newEnd.Id,
                IsConstruction = line.IsConstruction
            };
            session.History.Execute(new RemoveEntitiesCommand([line.Id]));
            session.History.Execute(new AddEntitiesCommand([newEnd, newLine]));
            AttachPointOnBoundary(session, newEnd.Id, lHit.BoundaryId);
            created.AddRange([newEnd.Id, newLine.Id]);
        }
        else if (lower is { } l && upper is { } u)
        {
            // Split line, removing middle [l.T .. u.T]
            var pL = new PointEntity { LayerId = line.LayerId, X = l.Point.X, Y = l.Point.Y };
            var pU = new PointEntity { LayerId = line.LayerId, X = u.Point.X, Y = u.Point.Y };
            var leftLine = new LineEntity { LayerId = line.LayerId, StartPointId = sPt.Id, EndPointId = pL.Id, IsConstruction = line.IsConstruction };
            var rightLine = new LineEntity { LayerId = line.LayerId, StartPointId = pU.Id, EndPointId = ePt.Id, IsConstruction = line.IsConstruction };

            session.History.Execute(new RemoveEntitiesCommand([line.Id]));
            session.History.Execute(new AddEntitiesCommand([pL, pU, leftLine, rightLine]));
            AttachPointOnBoundary(session, pL.Id, l.BoundaryId);
            AttachPointOnBoundary(session, pU.Id, u.BoundaryId);
            created.AddRange([pL.Id, pU.Id, leftLine.Id, rightLine.Id]);
        }

        session.History.Commit();
        return new ModifyResult(true, CreatedEntityIds: created);
    }

    private static ModifyResult TrimCircle(DocumentSession session, CadDocument doc, CircleEntity circle, Vec2 pickPoint)
    {
        if (doc.GetPoint(circle.CenterPointId) is not { } cPt)
            return new ModifyResult(false, "Circle center missing.");

        var center = new Vec2(cPt.X, cPt.Y);
        var hits = CollectIntersectionsWithCircle(doc, circle.Id, center, circle.Radius)
            .Select(h => (Ang: UnitConverter.NormalizeAngleZeroToTwoPi((h.Point - center).Angle()), h.Point, h.BoundaryId))
            .OrderBy(x => x.Ang)
            .ToList();

        // Deduplicate hits at nearly identical angles
        var uniqueHits = new List<(double Ang, Vec2 Point, Guid BoundaryId)>();
        foreach (var h in hits)
        {
            if (uniqueHits.Count == 0 || Math.Abs(h.Ang - uniqueHits[^1].Ang) > 1e-5)
                uniqueHits.Add(h);
        }

        if (uniqueHits.Count < 2)
            return new ModifyResult(false, "At least two intersections are required to trim a circle.");

        double pickAng = UnitConverter.NormalizeAngleZeroToTwoPi((pickPoint - center).Angle());
        int spanIdx = 0;
        for (int i = 0; i < uniqueHits.Count; i++)
        {
            double a0 = uniqueHits[i].Ang;
            double a1 = uniqueHits[(i + 1) % uniqueHits.Count].Ang;
            if (Geometry2D.IsAngleOnArc(pickAng, a0, a1, true))
            {
                spanIdx = i;
                break;
            }
        }

        // Remove interval [spanIdx -> spanIdx+1]; surviving CCW arc runs from (spanIdx+1) -> spanIdx
        var keepStart = uniqueHits[(spanIdx + 1) % uniqueHits.Count];
        var keepEnd = uniqueHits[spanIdx];

        var sp = new PointEntity { LayerId = circle.LayerId, X = keepStart.Point.X, Y = keepStart.Point.Y };
        var ep = new PointEntity { LayerId = circle.LayerId, X = keepEnd.Point.X, Y = keepEnd.Point.Y };
        var arc = new ArcEntity
        {
            LayerId = circle.LayerId,
            CenterPointId = cPt.Id,
            StartPointId = sp.Id,
            EndPointId = ep.Id,
            Radius = circle.Radius,
            IsCounterClockwise = true,
            IsConstruction = circle.IsConstruction
        };

        session.History.BeginTransaction("Trim Circle");
        session.History.Execute(new RemoveEntitiesCommand([circle.Id]));
        session.History.Execute(new AddEntitiesCommand([sp, ep, arc]));
        AttachPointOnBoundary(session, sp.Id, keepStart.BoundaryId);
        AttachPointOnBoundary(session, ep.Id, keepEnd.BoundaryId);
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: [sp.Id, ep.Id, arc.Id]);
    }

    private static ModifyResult TrimArc(DocumentSession session, CadDocument doc, ArcEntity arc, Vec2 pickPoint)
    {
        if (doc.GetPoint(arc.CenterPointId) is not { } cPt ||
            doc.GetPoint(arc.StartPointId) is not { } sPt ||
            doc.GetPoint(arc.EndPointId) is not { } ePt)
            return new ModifyResult(false, "Arc points missing.");

        var center = new Vec2(cPt.X, cPt.Y);
        double sAng = (new Vec2(sPt.X, sPt.Y) - center).Angle();
        double eAng = (new Vec2(ePt.X, ePt.Y) - center).Angle();
        double totalSweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCounterClockwise);

        double Progress(Vec2 p)
        {
            double ang = (p - center).Angle();
            return arc.IsCounterClockwise
                ? UnitConverter.NormalizeAngleZeroToTwoPi(ang - sAng)
                : UnitConverter.NormalizeAngleZeroToTwoPi(sAng - ang);
        }

        var hits = CollectIntersectionsWithCircle(doc, arc.Id, center, arc.Radius)
            .Select(h => (Delta: Progress(h.Point), h.Point, h.BoundaryId))
            .Where(x => x.Delta > 1e-5 && x.Delta < totalSweep - 1e-5)
            .OrderBy(x => x.Delta)
            .ToList();

        if (hits.Count == 0)
            return new ModifyResult(false, "No intersection found along arc.");

        double pickDelta = Progress(pickPoint);
        (double Delta, Vec2 Point, Guid BoundaryId)? lower = null;
        (double Delta, Vec2 Point, Guid BoundaryId)? upper = null;
        foreach (var h in hits)
        {
            if (h.Delta <= pickDelta) lower = h;
            else if (upper is null) upper = h;
        }

        session.History.BeginTransaction("Trim Arc");
        var created = new List<Guid>();

        if (lower is null && upper is { } uHit)
        {
            var newS = new PointEntity { LayerId = arc.LayerId, X = uHit.Point.X, Y = uHit.Point.Y };
            var newArc = new ArcEntity
            {
                LayerId = arc.LayerId, CenterPointId = cPt.Id, StartPointId = newS.Id, EndPointId = ePt.Id,
                Radius = arc.Radius, IsCounterClockwise = arc.IsCounterClockwise, IsConstruction = arc.IsConstruction
            };
            session.History.Execute(new RemoveEntitiesCommand([arc.Id]));
            session.History.Execute(new AddEntitiesCommand([newS, newArc]));
            AttachPointOnBoundary(session, newS.Id, uHit.BoundaryId);
            created.AddRange([newS.Id, newArc.Id]);
        }
        else if (upper is null && lower is { } lHit)
        {
            var newE = new PointEntity { LayerId = arc.LayerId, X = lHit.Point.X, Y = lHit.Point.Y };
            var newArc = new ArcEntity
            {
                LayerId = arc.LayerId, CenterPointId = cPt.Id, StartPointId = sPt.Id, EndPointId = newE.Id,
                Radius = arc.Radius, IsCounterClockwise = arc.IsCounterClockwise, IsConstruction = arc.IsConstruction
            };
            session.History.Execute(new RemoveEntitiesCommand([arc.Id]));
            session.History.Execute(new AddEntitiesCommand([newE, newArc]));
            AttachPointOnBoundary(session, newE.Id, lHit.BoundaryId);
            created.AddRange([newE.Id, newArc.Id]);
        }
        else if (lower is { } l && upper is { } u)
        {
            var pL = new PointEntity { LayerId = arc.LayerId, X = l.Point.X, Y = l.Point.Y };
            var pU = new PointEntity { LayerId = arc.LayerId, X = u.Point.X, Y = u.Point.Y };
            var arc1 = new ArcEntity
            {
                LayerId = arc.LayerId, CenterPointId = cPt.Id, StartPointId = sPt.Id, EndPointId = pL.Id,
                Radius = arc.Radius, IsCounterClockwise = arc.IsCounterClockwise, IsConstruction = arc.IsConstruction
            };
            var arc2 = new ArcEntity
            {
                LayerId = arc.LayerId, CenterPointId = cPt.Id, StartPointId = pU.Id, EndPointId = ePt.Id,
                Radius = arc.Radius, IsCounterClockwise = arc.IsCounterClockwise, IsConstruction = arc.IsConstruction
            };
            session.History.Execute(new RemoveEntitiesCommand([arc.Id]));
            session.History.Execute(new AddEntitiesCommand([pL, pU, arc1, arc2]));
            AttachPointOnBoundary(session, pL.Id, l.BoundaryId);
            AttachPointOnBoundary(session, pU.Id, u.BoundaryId);
            created.AddRange([pL.Id, pU.Id, arc1.Id, arc2.Id]);
        }

        session.History.Commit();
        return new ModifyResult(true, CreatedEntityIds: created);
    }

    internal static List<(Vec2 Point, Guid BoundaryId)> CollectIntersectionsWithLine(
        CadDocument doc, Guid excludeId, Vec2 a, Vec2 b)
    {
        var hits = new List<(Vec2 Point, Guid BoundaryId)>();
        foreach (SketchEntity other in doc.Entities)
        {
            if (other.Id == excludeId) continue;
            if (doc.GetLayer(other.LayerId) is { IsVisible: false }) continue;

            if (other is LineEntity ol &&
                doc.GetPoint(ol.StartPointId) is { } oa &&
                doc.GetPoint(ol.EndPointId) is { } ob)
            {
                if (Geometry2D.IntersectSegments(a, b, new Vec2(oa.X, oa.Y), new Vec2(ob.X, ob.Y), out Vec2 hit))
                {
                    hits.Add((hit, ol.Id));
                }
            }
            else if (other is CircleEntity oc && doc.GetPoint(oc.CenterPointId) is { } ocp)
            {
                foreach (Vec2 hit in Geometry2D.IntersectSegmentCircle(a, b, new Vec2(ocp.X, ocp.Y), oc.Radius))
                {
                    hits.Add((hit, oc.Id));
                }
            }
            else if (other is ArcEntity oarc &&
                     doc.GetPoint(oarc.CenterPointId) is { } ac &&
                     doc.GetPoint(oarc.StartPointId) is { } asPt &&
                     doc.GetPoint(oarc.EndPointId) is { } aePt)
            {
                foreach (Vec2 hit in Geometry2D.IntersectSegmentArc(
                             a, b, new Vec2(ac.X, ac.Y), oarc.Radius,
                             new Vec2(asPt.X, asPt.Y), new Vec2(aePt.X, aePt.Y), oarc.IsCounterClockwise))
                {
                    hits.Add((hit, oarc.Id));
                }
            }
        }
        return hits;
    }

    internal static List<(Vec2 Point, Guid BoundaryId)> CollectIntersectionsWithCircle(
        CadDocument doc, Guid excludeId, Vec2 center, double radius)
    {
        var hits = new List<(Vec2 Point, Guid BoundaryId)>();
        foreach (SketchEntity other in doc.Entities)
        {
            if (other.Id == excludeId) continue;
            if (doc.GetLayer(other.LayerId) is { IsVisible: false }) continue;

            if (other is LineEntity ol &&
                doc.GetPoint(ol.StartPointId) is { } oa &&
                doc.GetPoint(ol.EndPointId) is { } ob)
            {
                foreach (Vec2 hit in Geometry2D.IntersectSegmentCircle(new Vec2(oa.X, oa.Y), new Vec2(ob.X, ob.Y), center, radius))
                {
                    hits.Add((hit, ol.Id));
                }
            }
            else if (other is CircleEntity oc && doc.GetPoint(oc.CenterPointId) is { } ocp)
            {
                foreach (Vec2 hit in Geometry2D.IntersectCircleCircle(center, radius, new Vec2(ocp.X, ocp.Y), oc.Radius))
                {
                    hits.Add((hit, oc.Id));
                }
            }
            else if (other is ArcEntity oarc &&
                     doc.GetPoint(oarc.CenterPointId) is { } ac &&
                     doc.GetPoint(oarc.StartPointId) is { } asPt &&
                     doc.GetPoint(oarc.EndPointId) is { } aePt)
            {
                var c2 = new Vec2(ac.X, ac.Y);
                double s2 = (new Vec2(asPt.X, asPt.Y) - c2).Angle();
                double e2 = (new Vec2(aePt.X, aePt.Y) - c2).Angle();
                foreach (Vec2 hit in Geometry2D.IntersectCircleCircle(center, radius, c2, oarc.Radius))
                {
                    if (Geometry2D.IsAngleOnArc((hit - c2).Angle(), s2, e2, oarc.IsCounterClockwise))
                    {
                        hits.Add((hit, oarc.Id));
                    }
                }
            }
        }
        return hits;
    }

    internal static void AttachPointOnBoundary(DocumentSession session, Guid pointId, Guid boundaryId)
    {
        SketchEntity? boundary = session.Document.GetEntity(boundaryId);
        if (boundary is LineEntity)
        {
            session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.PointOnLine,
                EntityIds = { pointId, boundaryId }
            }));
        }
        else if (boundary is CircleEntity or ArcEntity)
        {
            session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.PointOnCircle,
                EntityIds = { pointId, boundaryId }
            }));
        }
    }
}

/// <summary>
/// Extends an open endpoint of a Line or Arc to the nearest intersecting boundary curve (SPEC 7.5).
/// </summary>
public static class ExtendOperation
{
    public static ModifyResult Extend(DocumentSession session, Guid targetEntityId, Vec2 nearEndpointWorld)
    {
        ArgumentNullException.ThrowIfNull(session);
        CadDocument doc = session.Document;
        SketchEntity? target = doc.GetEntity(targetEntityId);

        if (target is LineEntity line)
        {
            if (doc.GetPoint(line.StartPointId) is not { } sPt || doc.GetPoint(line.EndPointId) is not { } ePt)
                return new ModifyResult(false, "Line endpoints missing.");

            var a = new Vec2(sPt.X, sPt.Y);
            var b = new Vec2(ePt.X, ePt.Y);
            bool extendEnd = nearEndpointWorld.DistanceTo(b) <= nearEndpointWorld.DistanceTo(a);
            Vec2 anchor = extendEnd ? a : b;
            Vec2 moving = extendEnd ? b : a;
            Guid movingId = extendEnd ? ePt.Id : sPt.Id;
            Vec2 dir = moving - anchor;
            double len = dir.Length;
            if (len <= Tolerances.GeoEps) return new ModifyResult(false, "Degenerate line.");

            double bestT = double.MaxValue;
            Vec2 bestHit = default;
            Guid? bestBoundary = null;

            foreach (SketchEntity other in doc.Entities)
            {
                if (other.Id == line.Id) continue;
                if (doc.GetLayer(other.LayerId) is { IsVisible: false }) continue;

                if (other is LineEntity ol && doc.GetPoint(ol.StartPointId) is { } oa && doc.GetPoint(ol.EndPointId) is { } ob)
                {
                    var o1 = new Vec2(oa.X, oa.Y);
                    var o2 = new Vec2(ob.X, ob.Y);
                    if (Geometry2D.IntersectLines(anchor, moving, o1, o2, out Vec2 hit))
                    {
                        double t = (hit - anchor).Dot(dir) / (len * len);
                        double u = Geometry2D.ClosestPointOnSegment(hit, o1, o2, out _).DistanceTo(hit);
                        if (t > 1.0 + 1e-6 && u <= Tolerances.MergePointEps && t < bestT)
                        {
                            bestT = t;
                            bestHit = hit;
                            bestBoundary = ol.Id;
                        }
                    }
                }
                else if (other is CircleEntity oc && doc.GetPoint(oc.CenterPointId) is { } ocp)
                {
                    foreach (Vec2 hit in Geometry2D.IntersectLineCircle(anchor, moving, new Vec2(ocp.X, ocp.Y), oc.Radius))
                    {
                        double t = (hit - anchor).Dot(dir) / (len * len);
                        if (t > 1.0 + 1e-6 && t < bestT)
                        {
                            bestT = t;
                            bestHit = hit;
                            bestBoundary = oc.Id;
                        }
                    }
                }
            }

            if (bestBoundary is null)
                return new ModifyResult(false, "No boundary found along extension ray.");

            session.History.BeginTransaction("Extend Line");
            session.History.Execute(new MovePointsCommand(new Dictionary<Guid, (double, double, double, double)>
            {
                [movingId] = (moving.X, moving.Y, bestHit.X, bestHit.Y)
            }));
            TrimOperation.AttachPointOnBoundary(session, movingId, bestBoundary.Value);
            session.History.Commit();
            return new ModifyResult(true);
        }

        return new ModifyResult(false, "Only open lines are currently supported by Extend.");
    }
}
