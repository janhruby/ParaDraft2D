namespace ParaDraft.Solver;

public enum SolveStatus
{
    Converged,
    UnderConstrained,
    FullyConstrained,
    OverConstrainedRedundant,
    Conflicting,
    Diverged
}

public enum EntityConstraintState
{
    UnderConstrained,
    FullyConstrained,
    OverConstrained,
    Conflicting
}

public sealed record DragTarget(Guid PointId, double TargetX, double TargetY, double Weight = 1e-3);

public sealed record SolveOptions(
    int MaxIterations = 100,
    double ResidualTol = 1e-10,
    double StepTol = 1e-12,
    bool ComputeDiagnostics = true,
    DragTarget? DragTarget = null
);

public sealed record SolveResult(
    SolveStatus Status,
    int DegreesOfFreedom,
    int Iterations,
    double MaxResidual,
    IReadOnlyDictionary<Guid, (double X, double Y)> SolvedPoints,
    IReadOnlyDictionary<Guid, double> SolvedRadii,
    IReadOnlyDictionary<Guid, EntityConstraintState> EntityStates,
    IReadOnlyList<Guid> RedundantConstraintIds,
    IReadOnlyList<Guid> ConflictingConstraintIds,
    IReadOnlyDictionary<Guid, double> DrivenDimensionValues
);

public interface IConstraintSolver
{
    SolveResult Solve(SolverSystem system, SolveOptions options);
}
