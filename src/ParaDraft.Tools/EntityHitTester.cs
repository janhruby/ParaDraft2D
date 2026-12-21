using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools;

internal static class EntityHitTester
{
    public static Guid? HitTestAll(Vec2 worldPos, ToolContext ctx)
    {
        double hitRadius = ctx.Camera.ScreenLengthToWorld(Tolerances.HitRadiusPx);
        Guid? bestPoint = null;
        double bestPointDist = hitRadius;
        Guid? bestCurve = null;
        double bestCurveDist = hitRadius;

        foreach (SketchEntity entity in ctx.Document.Entities)
        {
            if (ctx.Document.GetLayer(entity.LayerId) is { IsVisible: false }) continue;
            if (entity is PointEntity pt)
            {
                double d = worldPos.DistanceTo(new Vec2(pt.X, pt.Y));
                if (d <= bestPointDist)
                {
                    bestPointDist = d;
                    bestPoint = pt.Id;
                }
            }
            else
            {
                double d = DistanceToCurve(ctx.Document, entity, worldPos);
                if (d <= bestCurveDist)
                {
                    bestCurveDist = d;
                    bestCurve = entity.Id;
                }
            }
        }

        return bestPoint ?? bestCurve;
    }

    public static Guid? HitTestCurve(Vec2 worldPos, ToolContext ctx, Func<SketchEntity, bool>? predicate = null)
    {
        double hitRadius = ctx.Camera.ScreenLengthToWorld(Tolerances.HitRadiusPx);
        Guid? bestCurve = null;
        double bestCurveDist = hitRadius;

        foreach (SketchEntity entity in ctx.Document.Entities)
        {
            if (entity is PointEntity) continue;
            if (ctx.Document.GetLayer(entity.LayerId) is { IsVisible: false }) continue;
            if (predicate is not null && !predicate(entity)) continue;

            double d = DistanceToCurve(ctx.Document, entity, worldPos);
            if (d <= bestCurveDist)
            {
                bestCurveDist = d;
                bestCurve = entity.Id;
            }
        }

        return bestCurve;
    }

    public static double DistanceToCurve(CadDocument doc, SketchEntity entity, Vec2 p) => entity switch
    {
        LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b =>
            Geometry2D.DistancePointToSegment(p, new Vec2(a.X, a.Y), new Vec2(b.X, b.Y)),
        CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp =>
            Geometry2D.DistancePointToCircle(p, new Vec2(cp.X, cp.Y), c.Radius),
        ArcEntity a when doc.GetPoint(a.CenterPointId) is { } cp &&
                         doc.GetPoint(a.StartPointId) is { } sp &&
                         doc.GetPoint(a.EndPointId) is { } ep =>
            Geometry2D.DistancePointToArc(p, new Vec2(cp.X, cp.Y), a.Radius, new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y), a.IsCounterClockwise),
        _ => double.MaxValue
    };
}
