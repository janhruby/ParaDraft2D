using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

/// <summary>
/// Parametrically regenerates derived FeatureGroups whenever source geometry or parameters change.
/// </summary>
public sealed class FeatureGroupRegenerator : IFeatureGroupRegenerator
{
    public void Regenerate(CadDocument document, IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        foreach (FeatureGroup group in document.FeatureGroups)
        {
            switch (group)
            {
                case OffsetGroup offset:
                    RegenerateOffset(document, offset, resolvedVariables);
                    break;
                case LinearPatternGroup linear:
                    RegenerateLinearPattern(document, linear, resolvedVariables);
                    break;
                case CircularPatternGroup circular:
                    RegenerateCircularPattern(document, circular, resolvedVariables);
                    break;
            }
        }
    }

    private static void RegenerateOffset(
        CadDocument doc,
        OffsetGroup group,
        IReadOnlyDictionary<string, ExpressionValue> vars)
    {
        double dist;
        try
        {
            var ctx = new ExpressionEvaluationContext(doc.DefaultUnit, ExpressionUnitKind.Length, vars);
            dist = ExpressionEvaluator.Evaluate(group.OffsetDistanceExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        double signedOffset = (group.SideSign >= 0 ? 1 : -1) * dist;
        var sources = group.SourceEntityIds.Select(doc.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();
        var generated = group.GeneratedEntityIds.Select(doc.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();

        if (sources.All(s => s is LineEntity) && generated.OfType<LineEntity>().ToList() is { Count: > 0 } genLines)
        {
            var temp = new List<SketchEntity>();
            OffsetOperation.BuildOffsetLineChain(doc, sources.Cast<LineEntity>().ToList(), signedOffset, group.Id, temp);
            var tempLines = temp.OfType<LineEntity>().ToList();
            if (tempLines.Count == genLines.Count)
            {
                var tempPts = temp.OfType<PointEntity>().ToDictionary(p => p.Id);
                for (int i = 0; i < genLines.Count; i++)
                {
                    PointEntity srcStart = tempPts[tempLines[i].StartPointId];
                    PointEntity srcEnd = tempPts[tempLines[i].EndPointId];
                    if (doc.GetPoint(genLines[i].StartPointId) is { } gs)
                    {
                        gs.X = srcStart.X;
                        gs.Y = srcStart.Y;
                    }
                    if (doc.GetPoint(genLines[i].EndPointId) is { } ge)
                    {
                        ge.X = srcEnd.X;
                        ge.Y = srcEnd.Y;
                    }
                }
            }
            return;
        }

        if (sources.Count == 1 && sources[0] is CircleEntity srcC &&
            generated.OfType<CircleEntity>().FirstOrDefault() is { } genC &&
            doc.GetPoint(srcC.CenterPointId) is { } scPt &&
            doc.GetPoint(genC.CenterPointId) is { } gcPt)
        {
            gcPt.X = scPt.X;
            gcPt.Y = scPt.Y;
            double newR = srcC.Radius + signedOffset;
            if (newR > Tolerances.GeoEps)
            {
                genC.Radius = newR;
            }
        }
    }

    private static void RegenerateLinearPattern(
        CadDocument doc,
        LinearPatternGroup group,
        IReadOnlyDictionary<string, ExpressionValue> vars)
    {
        double spacing;
        try
        {
            var ctx = new ExpressionEvaluationContext(doc.DefaultUnit, ExpressionUnitKind.Length, vars);
            spacing = ExpressionEvaluator.Evaluate(group.SpacingExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        Vec2 dir = new Vec2(group.DirectionX, group.DirectionY).Normalized();
        if (dir.LengthSquared <= Tolerances.GeoEps) return;

        var srcPoints = CollectOrderedUniquePoints(doc, group.SourceEntityIds);
        var genPoints = group.GeneratedEntityIds
            .Select(doc.GetEntity)
            .OfType<PointEntity>()
            .ToList();

        if (srcPoints.Count == 0 || genPoints.Count != srcPoints.Count * (group.Count - 1)) return;

        int idx = 0;
        for (int inst = 1; inst < group.Count; inst++)
        {
            Vec2 delta = dir * (inst * spacing);
            foreach (PointEntity sp in srcPoints)
            {
                PointEntity gp = genPoints[idx++];
                gp.X = sp.X + delta.X;
                gp.Y = sp.Y + delta.Y;
            }
        }

        SyncRadii(doc, group.SourceEntityIds, group.GeneratedEntityIds, group.Count - 1);
    }

    private static void RegenerateCircularPattern(
        CadDocument doc,
        CircularPatternGroup group,
        IReadOnlyDictionary<string, ExpressionValue> vars)
    {
        PointEntity? centerPt = doc.GetPoint(group.CenterPointId);
        if (centerPt is null) return;

        double totalRad;
        try
        {
            var ctx = new ExpressionEvaluationContext(doc.DefaultUnit, ExpressionUnitKind.Angle, vars);
            totalRad = ExpressionEvaluator.Evaluate(group.TotalAngleExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        double stepRad = CircularPatternOperation.ComputeStepAngle(totalRad, group.Count, group.EqualSpacing);
        var center = new Vec2(centerPt.X, centerPt.Y);

        var srcPoints = CollectOrderedUniquePoints(doc, group.SourceEntityIds);
        var genPoints = group.GeneratedEntityIds
            .Select(doc.GetEntity)
            .OfType<PointEntity>()
            .ToList();

        if (srcPoints.Count == 0 || genPoints.Count != srcPoints.Count * (group.Count - 1)) return;

        int idx = 0;
        for (int inst = 1; inst < group.Count; inst++)
        {
            double ang = inst * stepRad;
            double cos = Math.Cos(ang);
            double sin = Math.Sin(ang);
            foreach (PointEntity sp in srcPoints)
            {
                Vec2 rel = new Vec2(sp.X, sp.Y) - center;
                PointEntity gp = genPoints[idx++];
                gp.X = center.X + rel.X * cos - rel.Y * sin;
                gp.Y = center.Y + rel.X * sin + rel.Y * cos;
            }
        }

        SyncRadii(doc, group.SourceEntityIds, group.GeneratedEntityIds, group.Count - 1);
    }

    private static List<PointEntity> CollectOrderedUniquePoints(CadDocument doc, List<Guid> entityIds)
    {
        var seen = new HashSet<Guid>();
        var pts = new List<PointEntity>();

        void AddPt(Guid id)
        {
            if (seen.Add(id) && doc.GetPoint(id) is { } pt)
            {
                pts.Add(pt);
            }
        }

        foreach (Guid id in entityIds)
        {
            switch (doc.GetEntity(id))
            {
                case PointEntity p:
                    AddPt(p.Id);
                    break;
                case LineEntity l:
                    AddPt(l.StartPointId);
                    AddPt(l.EndPointId);
                    break;
                case CircleEntity c:
                    AddPt(c.CenterPointId);
                    break;
                case ArcEntity a:
                    AddPt(a.CenterPointId);
                    AddPt(a.StartPointId);
                    AddPt(a.EndPointId);
                    break;
            }
        }
        return pts;
    }

    private static void SyncRadii(CadDocument doc, List<Guid> sourceIds, List<Guid> genIds, int instances)
    {
        var srcCircles = sourceIds.Select(doc.GetEntity).OfType<CircleEntity>().ToList();
        var genCircles = genIds.Select(doc.GetEntity).OfType<CircleEntity>().ToList();
        if (srcCircles.Count > 0 && genCircles.Count == srcCircles.Count * instances)
        {
            int idx = 0;
            for (int inst = 0; inst < instances; inst++)
            {
                foreach (CircleEntity sc in srcCircles)
                {
                    genCircles[idx++].Radius = sc.Radius;
                }
            }
        }
    }
}
