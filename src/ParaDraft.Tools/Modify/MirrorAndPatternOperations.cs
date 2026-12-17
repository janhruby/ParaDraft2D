using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

public static class MirrorOperation
{
    public static ModifyResult Mirror(
        DocumentSession session,
        IReadOnlyList<Guid> sourceEntityIds,
        Guid mirrorLineId)
    {
        ArgumentNullException.ThrowIfNull(session);
        CadDocument doc = session.Document;
        if (doc.GetEntity(mirrorLineId) is not LineEntity mirrorLine ||
            doc.GetPoint(mirrorLine.StartPointId) is not { } mA ||
            doc.GetPoint(mirrorLine.EndPointId) is not { } mB)
        {
            return new ModifyResult(false, "Invalid mirror line.");
        }

        var a = new Vec2(mA.X, mA.Y);
        var b = new Vec2(mB.X, mB.Y);
        Vec2 dir = (b - a).Normalized();
        if (dir.LengthSquared <= Tolerances.GeoEps)
            return new ModifyResult(false, "Degenerate mirror line.");

        Vec2 Reflect(Vec2 p)
        {
            Vec2 v = p - a;
            double proj = v.Dot(dir);
            Vec2 foot = a + dir * proj;
            return foot * 2.0 - p;
        }

        var group = new MirrorGroup { MirrorLineId = mirrorLineId };
        var pointMap = new Dictionary<Guid, PointEntity>();
        var created = new List<SketchEntity>();
        var newConstraints = new List<ConstraintDefinition>();

        PointEntity GetOrMirrorPoint(Guid ptId)
        {
            if (pointMap.TryGetValue(ptId, out PointEntity? existing)) return existing;
            PointEntity src = doc.GetPoint(ptId)!;
            Vec2 r = Reflect(new Vec2(src.X, src.Y));
            var mir = new PointEntity
            {
                LayerId = src.LayerId,
                X = r.X,
                Y = r.Y,
                FeatureGroupId = group.Id
            };
            pointMap[ptId] = mir;
            created.Add(mir);
            newConstraints.Add(new ConstraintDefinition
            {
                Kind = ConstraintKind.Symmetric,
                EntityIds = { src.Id, mir.Id, mirrorLineId }
            });
            return mir;
        }

        foreach (Guid id in sourceEntityIds)
        {
            SketchEntity? src = doc.GetEntity(id);
            if (src is null || src.Id == mirrorLineId) continue;
            group.SourceEntityIds.Add(src.Id);

            switch (src)
            {
                case PointEntity p:
                    GetOrMirrorPoint(p.Id);
                    break;
                case LineEntity l:
                {
                    PointEntity ms = GetOrMirrorPoint(l.StartPointId);
                    PointEntity me = GetOrMirrorPoint(l.EndPointId);
                    created.Add(new LineEntity
                    {
                        LayerId = l.LayerId, StartPointId = ms.Id, EndPointId = me.Id,
                        IsConstruction = l.IsConstruction, FeatureGroupId = group.Id
                    });
                    break;
                }
                case CircleEntity c:
                {
                    PointEntity mc = GetOrMirrorPoint(c.CenterPointId);
                    var mirCircle = new CircleEntity
                    {
                        LayerId = c.LayerId, CenterPointId = mc.Id, Radius = c.Radius,
                        IsConstruction = c.IsConstruction, FeatureGroupId = group.Id
                    };
                    created.Add(mirCircle);
                    newConstraints.Add(new ConstraintDefinition { Kind = ConstraintKind.Equal, EntityIds = { c.Id, mirCircle.Id } });
                    break;
                }
                case ArcEntity arc:
                {
                    PointEntity mc = GetOrMirrorPoint(arc.CenterPointId);
                    PointEntity ms = GetOrMirrorPoint(arc.StartPointId);
                    PointEntity me = GetOrMirrorPoint(arc.EndPointId);
                    var mirArc = new ArcEntity
                    {
                        LayerId = arc.LayerId, CenterPointId = mc.Id, StartPointId = ms.Id, EndPointId = me.Id,
                        Radius = arc.Radius, IsCounterClockwise = !arc.IsCounterClockwise,
                        IsConstruction = arc.IsConstruction, FeatureGroupId = group.Id
                    };
                    created.Add(mirArc);
                    newConstraints.Add(new ConstraintDefinition { Kind = ConstraintKind.Equal, EntityIds = { arc.Id, mirArc.Id } });
                    break;
                }
            }
        }

        if (created.Count == 0)
            return new ModifyResult(false, "Nothing mirrored.");

        group.GeneratedEntityIds.AddRange(created.Select(e => e.Id));

        session.History.BeginTransaction("Mirror Entities");
        session.History.Execute(new AddEntitiesCommand(created));
        foreach (ConstraintDefinition c in newConstraints)
        {
            session.History.Execute(new AddConstraintCommand(c));
        }
        session.History.Execute(new AddFeatureGroupCommand(group));
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: group.GeneratedEntityIds, CreatedFeatureGroupId: group.Id);
    }
}

public static class LinearPatternOperation
{
    public static ModifyResult Create(
        DocumentSession session,
        IReadOnlyList<Guid> sourceEntityIds,
        double directionX,
        double directionY,
        int count,
        string spacingExpression)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (count < 2)
            return new ModifyResult(false, "Linear pattern count must be >= 2.");

        Vec2 dir = new Vec2(directionX, directionY).Normalized();
        if (dir.LengthSquared <= Tolerances.GeoEps)
            return new ModifyResult(false, "Invalid pattern direction.");

        CadDocument doc = session.Document;
        double spacing = OffsetOperation.EvaluateLength(session, spacingExpression);

        var group = new LinearPatternGroup
        {
            DirectionX = dir.X,
            DirectionY = dir.Y,
            Count = count,
            SpacingExpr = spacingExpression
        };
        var sources = sourceEntityIds.Select(doc.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();
        if (sources.Count == 0) return new ModifyResult(false, "No valid source entities.");
        group.SourceEntityIds.AddRange(sources.Select(s => s.Id));

        var created = new List<SketchEntity>();
        for (int instance = 1; instance < count; instance++)
        {
            Vec2 delta = dir * (instance * spacing);
            CloneTransformed(doc, sources, group.Id, p => p + delta, flipArcWinding: false, created);
        }

        group.GeneratedEntityIds.AddRange(created.Select(e => e.Id));
        session.History.BeginTransaction("Linear Pattern");
        session.History.Execute(new AddEntitiesCommand(created));
        session.History.Execute(new AddFeatureGroupCommand(group));
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: group.GeneratedEntityIds, CreatedFeatureGroupId: group.Id);
    }

    internal static void CloneTransformed(
        CadDocument doc,
        List<SketchEntity> sources,
        Guid groupId,
        Func<Vec2, Vec2> transform,
        bool flipArcWinding,
        List<SketchEntity> created)
    {
        var ptMap = new Dictionary<Guid, PointEntity>();

        PointEntity GetOrClonePt(Guid ptId)
        {
            if (ptMap.TryGetValue(ptId, out PointEntity? existing)) return existing;
            PointEntity src = doc.GetPoint(ptId)!;
            Vec2 t = transform(new Vec2(src.X, src.Y));
            var clone = new PointEntity
            {
                LayerId = src.LayerId,
                X = t.X,
                Y = t.Y,
                FeatureGroupId = groupId
            };
            ptMap[ptId] = clone;
            created.Add(clone);
            return clone;
        }

        foreach (SketchEntity src in sources)
        {
            switch (src)
            {
                case PointEntity p:
                    GetOrClonePt(p.Id);
                    break;
                case LineEntity l:
                {
                    PointEntity s = GetOrClonePt(l.StartPointId);
                    PointEntity e = GetOrClonePt(l.EndPointId);
                    created.Add(new LineEntity
                    {
                        LayerId = l.LayerId, StartPointId = s.Id, EndPointId = e.Id,
                        IsConstruction = l.IsConstruction, FeatureGroupId = groupId
                    });
                    break;
                }
                case CircleEntity c:
                {
                    PointEntity cp = GetOrClonePt(c.CenterPointId);
                    created.Add(new CircleEntity
                    {
                        LayerId = c.LayerId, CenterPointId = cp.Id, Radius = c.Radius,
                        IsConstruction = c.IsConstruction, FeatureGroupId = groupId
                    });
                    break;
                }
                case ArcEntity a:
                {
                    PointEntity cp = GetOrClonePt(a.CenterPointId);
                    PointEntity sp = GetOrClonePt(a.StartPointId);
                    PointEntity ep = GetOrClonePt(a.EndPointId);
                    created.Add(new ArcEntity
                    {
                        LayerId = a.LayerId, CenterPointId = cp.Id, StartPointId = sp.Id, EndPointId = ep.Id,
                        Radius = a.Radius, IsCounterClockwise = flipArcWinding ? !a.IsCounterClockwise : a.IsCounterClockwise,
                        IsConstruction = a.IsConstruction, FeatureGroupId = groupId
                    });
                    break;
                }
            }
        }
    }
}

public static class CircularPatternOperation
{
    public static ModifyResult Create(
        DocumentSession session,
        IReadOnlyList<Guid> sourceEntityIds,
        Guid centerPointId,
        int count,
        string totalAngleExpression = "360 deg",
        bool equalSpacing = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (count < 2)
            return new ModifyResult(false, "Circular pattern count must be >= 2.");

        CadDocument doc = session.Document;
        PointEntity? centerPt = doc.GetPoint(centerPointId);
        if (centerPt is null)
            return new ModifyResult(false, "Center point not found.");

        double totalRad = EvaluateAngle(session, totalAngleExpression);
        double stepRad = ComputeStepAngle(totalRad, count, equalSpacing);

        var group = new CircularPatternGroup
        {
            CenterPointId = centerPointId,
            Count = count,
            TotalAngleExpr = totalAngleExpression,
            EqualSpacing = equalSpacing
        };
        var sources = sourceEntityIds.Select(doc.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();
        if (sources.Count == 0) return new ModifyResult(false, "No valid source entities.");
        group.SourceEntityIds.AddRange(sources.Select(s => s.Id));

        var center = new Vec2(centerPt.X, centerPt.Y);
        var created = new List<SketchEntity>();
        for (int i = 1; i < count; i++)
        {
            double ang = i * stepRad;
            double cos = Math.Cos(ang);
            double sin = Math.Sin(ang);
            LinearPatternOperation.CloneTransformed(doc, sources, group.Id, p =>
            {
                Vec2 rel = p - center;
                return new Vec2(center.X + rel.X * cos - rel.Y * sin, center.Y + rel.X * sin + rel.Y * cos);
            }, flipArcWinding: false, created);
        }

        group.GeneratedEntityIds.AddRange(created.Select(e => e.Id));
        session.History.BeginTransaction("Circular Pattern");
        session.History.Execute(new AddEntitiesCommand(created));
        session.History.Execute(new AddFeatureGroupCommand(group));
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: group.GeneratedEntityIds, CreatedFeatureGroupId: group.Id);
    }

    internal static double ComputeStepAngle(double totalRad, int count, bool equalSpacing)
    {
        if (!equalSpacing) return totalRad;
        bool isFullCircle = Math.Abs(Math.Abs(totalRad) - 2.0 * Math.PI) < 1e-6;
        return isFullCircle ? totalRad / count : totalRad / Math.Max(1, count - 1);
    }

    internal static double EvaluateAngle(DocumentSession session, string expr)
    {
        var ctx = new ExpressionEvaluationContext(session.Document.DefaultUnit, ExpressionUnitKind.Angle, session.ResolvedVariables);
        return ExpressionEvaluator.Evaluate(expr, ctx).CanonicalValue;
    }
}
