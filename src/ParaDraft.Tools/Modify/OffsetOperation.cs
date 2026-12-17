using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

/// <summary>
/// Offsets a single curve or connected line chain with miter intersections and parametric OffsetGroup tracking (SPEC 7.5).
/// </summary>
public static class OffsetOperation
{
    public static ModifyResult Offset(
        DocumentSession session,
        IReadOnlyList<Guid> sourceEntityIds,
        string distanceExpression,
        int sideSign = 1)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (sourceEntityIds.Count == 0)
            return new ModifyResult(false, "No entities selected for offset.");

        CadDocument doc = session.Document;
        double d = EvaluateLength(session, distanceExpression);
        if (d <= Tolerances.GeoEps)
            return new ModifyResult(false, "Offset distance must be positive.");

        int sign = sideSign >= 0 ? 1 : -1;
        double signedOffset = sign * d;

        var sourceEntities = sourceEntityIds
            .Select(doc.GetEntity)
            .Where(e => e is LineEntity or CircleEntity or ArcEntity)
            .ToList();
        if (sourceEntities.Count == 0)
            return new ModifyResult(false, "No offsettable curves found.");

        var group = new OffsetGroup
        {
            OffsetDistanceExpr = distanceExpression,
            SideSign = sign
        };
        group.SourceEntityIds.AddRange(sourceEntities.Select(e => e!.Id));

        var createdEntities = new List<SketchEntity>();

        if (sourceEntities.All(e => e is LineEntity))
        {
            var lines = sourceEntities.Cast<LineEntity>().ToList();
            BuildOffsetLineChain(doc, lines, signedOffset, group.Id, createdEntities);
        }
        else
        {
            foreach (SketchEntity? e in sourceEntities)
            {
                if (e is LineEntity l && doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b)
                {
                    var va = new Vec2(a.X, a.Y);
                    var vb = new Vec2(b.X, b.Y);
                    Vec2 n = (vb - va).Normalized().Perpendicular() * signedOffset;
                    var p0 = new PointEntity { LayerId = l.LayerId, X = va.X + n.X, Y = va.Y + n.Y, FeatureGroupId = group.Id };
                    var p1 = new PointEntity { LayerId = l.LayerId, X = vb.X + n.X, Y = vb.Y + n.Y, FeatureGroupId = group.Id };
                    var nl = new LineEntity { LayerId = l.LayerId, StartPointId = p0.Id, EndPointId = p1.Id, IsConstruction = l.IsConstruction, FeatureGroupId = group.Id };
                    createdEntities.AddRange([p0, p1, nl]);
                }
                else if (e is CircleEntity c && doc.GetPoint(c.CenterPointId) is { } cp)
                {
                    double newR = c.Radius + signedOffset;
                    if (newR <= Tolerances.GeoEps) continue;
                    var ncp = new PointEntity { LayerId = c.LayerId, X = cp.X, Y = cp.Y, FeatureGroupId = group.Id };
                    var nc = new CircleEntity { LayerId = c.LayerId, CenterPointId = ncp.Id, Radius = newR, IsConstruction = c.IsConstruction, FeatureGroupId = group.Id };
                    createdEntities.AddRange([ncp, nc]);
                }
                else if (e is ArcEntity arc &&
                         doc.GetPoint(arc.CenterPointId) is { } ac &&
                         doc.GetPoint(arc.StartPointId) is { } asp &&
                         doc.GetPoint(arc.EndPointId) is { } aep)
                {
                    double newR = arc.Radius + signedOffset;
                    if (newR <= Tolerances.GeoEps) continue;
                    var cVec = new Vec2(ac.X, ac.Y);
                    double sAng = (new Vec2(asp.X, asp.Y) - cVec).Angle();
                    double eAng = (new Vec2(aep.X, aep.Y) - cVec).Angle();
                    Vec2 ns = cVec + Vec2.FromPolar(newR, sAng);
                    Vec2 ne = cVec + Vec2.FromPolar(newR, eAng);

                    var ncp = new PointEntity { LayerId = arc.LayerId, X = cVec.X, Y = cVec.Y, FeatureGroupId = group.Id };
                    var nsp = new PointEntity { LayerId = arc.LayerId, X = ns.X, Y = ns.Y, FeatureGroupId = group.Id };
                    var nep = new PointEntity { LayerId = arc.LayerId, X = ne.X, Y = ne.Y, FeatureGroupId = group.Id };
                    var na = new ArcEntity
                    {
                        LayerId = arc.LayerId,
                        CenterPointId = ncp.Id,
                        StartPointId = nsp.Id,
                        EndPointId = nep.Id,
                        Radius = newR,
                        IsCounterClockwise = arc.IsCounterClockwise,
                        IsConstruction = arc.IsConstruction,
                        FeatureGroupId = group.Id
                    };
                    createdEntities.AddRange([ncp, nsp, nep, na]);
                }
            }
        }

        if (createdEntities.Count == 0)
            return new ModifyResult(false, "Offset collapsed all entities.");

        group.GeneratedEntityIds.AddRange(createdEntities.Select(e => e.Id));

        session.History.BeginTransaction("Offset Entities");
        session.History.Execute(new AddEntitiesCommand(createdEntities));
        session.History.Execute(new AddFeatureGroupCommand(group));
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: group.GeneratedEntityIds, CreatedFeatureGroupId: group.Id);
    }

    internal static void BuildOffsetLineChain(
        CadDocument doc,
        List<LineEntity> lines,
        double signedOffset,
        Guid groupId,
        List<SketchEntity> createdEntities)
    {
        var segs = new List<(LineEntity Line, Vec2 A, Vec2 B)>();
        foreach (LineEntity l in lines)
        {
            if (doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b)
            {
                Vec2 va = new(a.X, a.Y);
                Vec2 vb = new(b.X, b.Y);
                Vec2 n = (vb - va).Normalized().Perpendicular() * signedOffset;
                segs.Add((l, va + n, vb + n));
            }
        }
        if (segs.Count == 0) return;

        bool isClosed = segs.Count >= 3 &&
                        lines[^1].EndPointId == lines[0].StartPointId ||
                        (doc.GetPoint(lines[^1].EndPointId) is { } endP &&
                         doc.GetPoint(lines[0].StartPointId) is { } startP &&
                         new Vec2(endP.X, endP.Y).DistanceTo(new Vec2(startP.X, startP.Y)) <= Tolerances.MergePointEps);

        var vertices = new Vec2[segs.Count + 1];
        for (int i = 0; i < segs.Count; i++)
        {
            if (i == 0)
            {
                vertices[0] = isClosed && Geometry2D.IntersectLines(segs[^1].A, segs[^1].B, segs[0].A, segs[0].B, out Vec2 miter0)
                    ? miter0
                    : segs[0].A;
            }
            if (i + 1 < segs.Count)
            {
                vertices[i + 1] = Geometry2D.IntersectLines(segs[i].A, segs[i].B, segs[i + 1].A, segs[i + 1].B, out Vec2 miter)
                    ? miter
                    : segs[i].B;
            }
            else
            {
                vertices[segs.Count] = isClosed ? vertices[0] : segs[^1].B;
            }
        }

        var ptEntities = new List<PointEntity>(isClosed ? segs.Count : segs.Count + 1);
        int uniquePts = isClosed ? segs.Count : segs.Count + 1;
        for (int i = 0; i < uniquePts; i++)
        {
            var pt = new PointEntity
            {
                LayerId = segs[Math.Min(i, segs.Count - 1)].Line.LayerId,
                X = vertices[i].X,
                Y = vertices[i].Y,
                FeatureGroupId = groupId
            };
            ptEntities.Add(pt);
            createdEntities.Add(pt);
        }

        for (int i = 0; i < segs.Count; i++)
        {
            PointEntity sPt = ptEntities[i];
            PointEntity ePt = isClosed && i == segs.Count - 1 ? ptEntities[0] : ptEntities[i + 1];
            createdEntities.Add(new LineEntity
            {
                LayerId = segs[i].Line.LayerId,
                StartPointId = sPt.Id,
                EndPointId = ePt.Id,
                IsConstruction = segs[i].Line.IsConstruction,
                FeatureGroupId = groupId
            });
        }
    }

    internal static double EvaluateLength(DocumentSession session, string expr)
    {
        var ctx = new ExpressionEvaluationContext(session.Document.DefaultUnit, ExpressionUnitKind.Length, session.ResolvedVariables);
        return ExpressionEvaluator.Evaluate(expr, ctx).CanonicalValue;
    }
}
