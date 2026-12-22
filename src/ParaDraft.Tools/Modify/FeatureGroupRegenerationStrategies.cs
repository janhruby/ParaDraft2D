using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

public sealed class OffsetGroupRegenerationStrategy : FeatureGroupRegenerationStrategy<OffsetGroup>
{
    protected override void RegenerateCore(
        CadDocument document,
        OffsetGroup group,
        IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        double dist;
        try
        {
            var ctx = new ExpressionEvaluationContext(document.DefaultUnit, ExpressionUnitKind.Length, resolvedVariables);
            dist = ExpressionEvaluator.Evaluate(group.OffsetDistanceExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        double signedOffset = (group.SideSign >= 0 ? 1 : -1) * dist;
        var sources = group.SourceEntityIds.Select(document.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();
        var generated = group.GeneratedEntityIds.Select(document.GetEntity).Where(e => e is not null).Cast<SketchEntity>().ToList();

        if (sources.All(s => s is LineEntity) && generated.OfType<LineEntity>().ToList() is { Count: > 0 } genLines)
        {
            var temp = new List<SketchEntity>();
            OffsetOperation.BuildOffsetLineChain(document, sources.Cast<LineEntity>().ToList(), signedOffset, group.Id, temp);
            var tempLines = temp.OfType<LineEntity>().ToList();
            if (tempLines.Count == genLines.Count)
            {
                var tempPts = temp.OfType<PointEntity>().ToDictionary(p => p.Id);
                for (int i = 0; i < genLines.Count; i++)
                {
                    PointEntity srcStart = tempPts[tempLines[i].StartPointId];
                    PointEntity srcEnd = tempPts[tempLines[i].EndPointId];
                    if (document.GetPoint(genLines[i].StartPointId) is { } gs)
                    {
                        gs.X = srcStart.X;
                        gs.Y = srcStart.Y;
                    }
                    if (document.GetPoint(genLines[i].EndPointId) is { } ge)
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
            document.GetPoint(srcC.CenterPointId) is { } scPt &&
            document.GetPoint(genC.CenterPointId) is { } gcPt)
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
}

public sealed class LinearPatternRegenerationStrategy : FeatureGroupRegenerationStrategy<LinearPatternGroup>
{
    protected override void RegenerateCore(
        CadDocument document,
        LinearPatternGroup group,
        IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        double spacing;
        try
        {
            var ctx = new ExpressionEvaluationContext(document.DefaultUnit, ExpressionUnitKind.Length, resolvedVariables);
            spacing = ExpressionEvaluator.Evaluate(group.SpacingExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        Vec2 dir = new Vec2(group.DirectionX, group.DirectionY).Normalized();
        if (dir.LengthSquared <= Tolerances.GeoEps) return;

        var srcPoints = FeatureGroupGeometryHelper.CollectOrderedUniquePoints(document, group.SourceEntityIds);
        var genPoints = group.GeneratedEntityIds
            .Select(document.GetEntity)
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

        FeatureGroupGeometryHelper.SyncRadii(document, group.SourceEntityIds, group.GeneratedEntityIds, group.Count - 1);
    }
}

public sealed class CircularPatternRegenerationStrategy : FeatureGroupRegenerationStrategy<CircularPatternGroup>
{
    protected override void RegenerateCore(
        CadDocument document,
        CircularPatternGroup group,
        IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        PointEntity? centerPt = document.GetPoint(group.CenterPointId);
        if (centerPt is null) return;

        double totalRad;
        try
        {
            var ctx = new ExpressionEvaluationContext(document.DefaultUnit, ExpressionUnitKind.Angle, resolvedVariables);
            totalRad = ExpressionEvaluator.Evaluate(group.TotalAngleExpr, ctx).CanonicalValue;
        }
        catch
        {
            return;
        }

        double stepRad = CircularPatternOperation.ComputeStepAngle(totalRad, group.Count, group.EqualSpacing);
        var center = new Vec2(centerPt.X, centerPt.Y);

        var srcPoints = FeatureGroupGeometryHelper.CollectOrderedUniquePoints(document, group.SourceEntityIds);
        var genPoints = group.GeneratedEntityIds
            .Select(document.GetEntity)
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

        FeatureGroupGeometryHelper.SyncRadii(document, group.SourceEntityIds, group.GeneratedEntityIds, group.Count - 1);
    }
}
