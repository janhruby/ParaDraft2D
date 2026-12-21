namespace ParaDraft.Solver;

public enum SolverConstraintKind
{
    Coincident,
    Fix,
    PointOnLine,
    PointOnCircle,
    Horizontal,
    Vertical,
    Parallel,
    Perpendicular,
    Tangent,
    Concentric,
    Equal,
    Midpoint,
    Symmetric,
    Distance,
    HorizontalDistance,
    VerticalDistance,
    Angle,
    Radius,
    Diameter
}

public sealed record SolverPoint(Guid Id, double X, double Y, bool IsFixed = false);

public sealed record SolverLine(Guid Id, Guid StartPointId, Guid EndPointId);

public sealed record SolverCircle(Guid Id, Guid CenterPointId, double Radius);

public sealed record SolverArc(
    Guid Id,
    Guid CenterPointId,
    Guid StartPointId,
    Guid EndPointId,
    double Radius,
    bool IsCounterClockwise = true
);

public sealed record SolverConstraint(
    Guid Id,
    SolverConstraintKind Kind,
    IReadOnlyList<Guid> EntityIds,
    double TargetValue = 0.0,
    bool IsDriving = true,
    int? Sign = null,
    double? FixX = null,
    double? FixY = null
);

public sealed record SolverSystem(
    IReadOnlyList<SolverPoint> Points,
    IReadOnlyList<SolverLine> Lines,
    IReadOnlyList<SolverCircle> Circles,
    IReadOnlyList<SolverArc> Arcs,
    IReadOnlyList<SolverConstraint> Constraints
);
