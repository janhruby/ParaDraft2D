using ParaDraft.Solver;

namespace ParaDraft.Document;

/// <summary>
/// Translates between CadDocument entities/constraints and ParaDraft.Solver's SolverSystem.
/// </summary>
public static class DocumentSolverBridge
{
    public static SolverSystem BuildSolverSystem(CadDocument document)
    {
        var points = new List<SolverPoint>();
        var lines = new List<SolverLine>();
        var circles = new List<SolverCircle>();
        var arcs = new List<SolverArc>();

        foreach (SketchEntity entity in document.Entities)
        {
            switch (entity)
            {
                case PointEntity p:
                    points.Add(new SolverPoint(p.Id, p.X, p.Y, p.IsOrigin));
                    break;
                case LineEntity l:
                    lines.Add(new SolverLine(l.Id, l.StartPointId, l.EndPointId));
                    break;
                case CircleEntity c:
                    circles.Add(new SolverCircle(c.Id, c.CenterPointId, c.Radius));
                    break;
                case ArcEntity a:
                    arcs.Add(new SolverArc(a.Id, a.CenterPointId, a.StartPointId, a.EndPointId, a.Radius, a.IsCounterClockwise));
                    break;
            }
        }

        var constraints = new List<SolverConstraint>(document.Constraints.Count);
        foreach (ConstraintDefinition c in document.Constraints)
        {
            constraints.Add(new SolverConstraint(
                c.Id,
                MapKind(c.Kind),
                c.EntityIds,
                c.Value,
                c.IsDriving,
                c.Sign,
                c.FixX,
                c.FixY));
        }

        return new SolverSystem(points, lines, circles, arcs, constraints);
    }

    public static void ApplySolveResult(CadDocument document, SolveResult result)
    {
        foreach (SketchEntity entity in document.Entities)
        {
            switch (entity)
            {
                case PointEntity p when !p.IsOrigin && result.SolvedPoints.TryGetValue(p.Id, out var pos):
                    p.X = pos.X;
                    p.Y = pos.Y;
                    break;
                case CircleEntity c when result.SolvedRadii.TryGetValue(c.Id, out double cr):
                    c.Radius = cr;
                    break;
                case ArcEntity a when result.SolvedRadii.TryGetValue(a.Id, out double ar):
                    a.Radius = ar;
                    break;
            }
        }

        foreach (ConstraintDefinition c in document.Constraints)
        {
            if (!c.IsDriving && result.DrivenDimensionValues.TryGetValue(c.Id, out double measured))
            {
                c.Value = measured;
            }
        }
    }

    private static SolverConstraintKind MapKind(ConstraintKind kind) => kind switch
    {
        ConstraintKind.Coincident => SolverConstraintKind.Coincident,
        ConstraintKind.Fix => SolverConstraintKind.Fix,
        ConstraintKind.PointOnLine => SolverConstraintKind.PointOnLine,
        ConstraintKind.PointOnCircle => SolverConstraintKind.PointOnCircle,
        ConstraintKind.Horizontal => SolverConstraintKind.Horizontal,
        ConstraintKind.Vertical => SolverConstraintKind.Vertical,
        ConstraintKind.Parallel => SolverConstraintKind.Parallel,
        ConstraintKind.Perpendicular => SolverConstraintKind.Perpendicular,
        ConstraintKind.Tangent => SolverConstraintKind.Tangent,
        ConstraintKind.Concentric => SolverConstraintKind.Concentric,
        ConstraintKind.Equal => SolverConstraintKind.Equal,
        ConstraintKind.Midpoint => SolverConstraintKind.Midpoint,
        ConstraintKind.Symmetric => SolverConstraintKind.Symmetric,
        ConstraintKind.Distance => SolverConstraintKind.Distance,
        ConstraintKind.HorizontalDistance => SolverConstraintKind.HorizontalDistance,
        ConstraintKind.VerticalDistance => SolverConstraintKind.VerticalDistance,
        ConstraintKind.Angle => SolverConstraintKind.Angle,
        ConstraintKind.Radius => SolverConstraintKind.Radius,
        ConstraintKind.Diameter => SolverConstraintKind.Diameter,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };
}
