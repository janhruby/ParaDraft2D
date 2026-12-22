namespace ParaDraft.Solver;

/// <summary>
/// Pure C# 5-stage 2D geometric &amp; dimensional constraint solver.
/// </summary>
public sealed class ConstraintSolver : IConstraintSolver
{
    public SolveResult Solve(SolverSystem system, SolveOptions options)
    {
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(options);

        var compiled = ConstraintSystemCompiler.Compile(system);

        // Evaluate 0-variable equations (all operands fixed)
        var zeroVarConflicting = new HashSet<Guid>();
        var zeroVarRedundant = new HashSet<Guid>(compiled.CollapsedRedundantIds);
        double maxGlobalResidual = 0.0;
        var zeroVarBuf = new double[4];

        foreach (ResidualEquation eq in compiled.ZeroVarEquations)
        {
            eq.Evaluate(compiled.GlobalX, zeroVarBuf, null, 0, v => v);
            double res = 0.0;
            for (int r = 0; r < eq.RowCount; r++)
            {
                res = Math.Max(res, Math.Abs(zeroVarBuf[r]));
            }
            maxGlobalResidual = Math.Max(maxGlobalResidual, res);
            if (eq.ConstraintId is { } cid)
            {
                if (res > options.ResidualTol)
                {
                    zeroVarConflicting.Add(cid);
                }
                else
                {
                    zeroVarRedundant.Add(cid);
                }
            }
        }

        // Partition free variables and equations into connected components
        int varCount = compiled.GlobalX.Length;
        var compUf = new UnionFind(Math.Max(1, varCount));
        var eqVarSets = new List<HashSet<int>>(compiled.VariableEquations.Count);

        foreach (ResidualEquation eq in compiled.VariableEquations)
        {
            var vars = new HashSet<int>();
            eq.CollectVariableIndices(vars);
            eqVarSets.Add(vars);

            int first = -1;
            foreach (int v in vars)
            {
                if (first < 0)
                {
                    first = v;
                }
                else
                {
                    compUf.Union(first, v);
                }
            }
        }

        // Map DragTarget if attached to an unfixed point class and ensure its X/Y share a component
        (int GlobalVarX, int GlobalVarY, double TargetX, double TargetY, double Weight)? globalDrag = null;
        if (options.DragTarget is { } drag && compiled.PointIndexById.TryGetValue(drag.PointId, out int dragPtIdx))
        {
            int rootPt = compiled.PointUf.Find(dragPtIdx);
            if (!compiled.PointClassFixed[rootPt])
            {
                int gx = compiled.PointClassVarX[rootPt];
                int gy = compiled.PointClassVarY[rootPt];
                compUf.Union(gx, gy);
                globalDrag = (gx, gy, drag.TargetX, drag.TargetY, drag.Weight);
            }
        }

        var varsByRoot = new Dictionary<int, List<int>>();
        for (int v = 0; v < varCount; v++)
        {
            int root = compUf.Find(v);
            if (!varsByRoot.TryGetValue(root, out var list))
            {
                list = [];
                varsByRoot[root] = list;
            }
            list.Add(v);
        }

        var eqsByRoot = new Dictionary<int, List<ResidualEquation>>();
        for (int i = 0; i < compiled.VariableEquations.Count; i++)
        {
            int firstVar = eqVarSets[i].First();
            int root = compUf.Find(firstVar);
            if (!eqsByRoot.TryGetValue(root, out var list))
            {
                list = [];
                eqsByRoot[root] = list;
            }
            list.Add(compiled.VariableEquations[i]);
        }

        var globalSolvedX = (double[])compiled.GlobalX.Clone();
        int totalIterations = 0;
        int totalDof = 0;
        var varIsFullyConstrained = new bool[varCount];
        var redundantIds = new HashSet<Guid>(zeroVarRedundant);
        var conflictingIds = new HashSet<Guid>(zeroVarConflicting);
        bool anyDiverged = false;

        foreach (var (compRoot, compVars) in varsByRoot)
        {
            int localN = compVars.Count;
            var localIndexByGlobal = new Dictionary<int, int>(localN);
            var localInitialX = new double[localN];
            var localIsRadius = new bool[localN];

            for (int i = 0; i < localN; i++)
            {
                int gv = compVars[i];
                localIndexByGlobal[gv] = i;
                localInitialX[i] = compiled.GlobalX[gv];
                localIsRadius[i] = compiled.IsRadiusVar[gv];
            }

            List<ResidualEquation> compEqs = eqsByRoot.TryGetValue(compRoot, out var list) ? list : [];
            var localizedEqs = compEqs.Select(eq => ConstraintSystemCompiler.LocalizeEquation(eq, localIndexByGlobal)).ToList();

            (int VarX, int VarY, double TargetX, double TargetY, double Weight)? localDrag = null;
            if (globalDrag is { } gd && compUf.Find(gd.GlobalVarX) == compRoot)
            {
                localDrag = (
                    localIndexByGlobal[gd.GlobalVarX],
                    localIndexByGlobal[gd.GlobalVarY],
                    gd.TargetX,
                    gd.TargetY,
                    gd.Weight
                );
            }

            var solveOutcome = DogLegLmSolver.SolveComponent(
                localN,
                localizedEqs,
                localIsRadius,
                localInitialX,
                options.MaxIterations,
                options.ResidualTol,
                options.StepTol,
                localDrag);

            totalIterations = Math.Max(totalIterations, solveOutcome.Iterations);
            maxGlobalResidual = Math.Max(maxGlobalResidual, solveOutcome.MaxHardResidual);

            for (int i = 0; i < localN; i++)
            {
                globalSolvedX[compVars[i]] = solveOutcome.SolvedX[i];
            }

            if (options.ComputeDiagnostics)
            {
                SolverDiagnosticsAnalyzer.AnalyzeComponentDiagnostics(
                    localN,
                    localIsRadius,
                    localizedEqs,
                    solveOutcome,
                    options,
                    compVars,
                    varIsFullyConstrained,
                    redundantIds,
                    conflictingIds,
                    ref totalDof,
                    ref anyDiverged);
            }
        }

        // Write back solved points & radii
        var solvedPoints = new Dictionary<Guid, (double X, double Y)>(system.Points.Count);
        for (int i = 0; i < system.Points.Count; i++)
        {
            SolverPoint pt = system.Points[i];
            int root = compiled.PointUf.Find(i);
            if (compiled.PointClassFixed[root])
            {
                solvedPoints[pt.Id] = compiled.PointClassFixedPos[root];
            }
            else
            {
                double sx = globalSolvedX[compiled.PointClassVarX[root]];
                double sy = globalSolvedX[compiled.PointClassVarY[root]];
                solvedPoints[pt.Id] = (sx, sy);
            }
        }

        var solvedRadii = new Dictionary<Guid, double>(system.Circles.Count + system.Arcs.Count);
        foreach (var (curveId, varIdx) in compiled.RadiusVarByCurveId)
        {
            solvedRadii[curveId] = globalSolvedX[varIdx];
        }

        // Compute entity states
        var entityStates = SolverDiagnosticsAnalyzer.ComputeEntityStates(
            system,
            compiled,
            varIsFullyConstrained,
            redundantIds,
            conflictingIds,
            options.ComputeDiagnostics);

        // Compute driven dimension values from solved geometry
        var drivenValues = SolverDiagnosticsAnalyzer.ComputeDrivenDimensions(system, solvedPoints, solvedRadii);

        SolveStatus status;
        if (conflictingIds.Count > 0 || maxGlobalResidual > options.ResidualTol)
        {
            status = anyDiverged && conflictingIds.Count == 0
                ? SolveStatus.Diverged
                : SolveStatus.Conflicting;
        }
        else if (!options.ComputeDiagnostics)
        {
            status = SolveStatus.Converged;
        }
        else if (redundantIds.Count > 0)
        {
            status = SolveStatus.OverConstrainedRedundant;
        }
        else if (totalDof == 0)
        {
            status = SolveStatus.FullyConstrained;
        }
        else
        {
            status = SolveStatus.UnderConstrained;
        }

        return new SolveResult(
            status,
            totalDof,
            totalIterations,
            maxGlobalResidual,
            solvedPoints,
            solvedRadii,
            entityStates,
            redundantIds.ToList(),
            conflictingIds.ToList(),
            drivenValues
        );
    }

    /// <summary>
    /// Evaluates the residual vector and analytic Jacobian on the compiled system (for finite-difference verification).
    /// </summary>
    internal static (double[] Residuals, double[,] Jacobian, double[] InitialX) EvaluateSystemJacobian(SolverSystem system) =>
        SolverDiagnosticsAnalyzer.EvaluateSystemJacobian(system);
}
