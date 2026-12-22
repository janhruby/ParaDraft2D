using ParaDraft.Core;

namespace ParaDraft.Solver;

internal static class SolverDiagnosticsAnalyzer
{
    /// <summary>
    /// Evaluates the residual vector and analytic Jacobian on the compiled system (for finite-difference verification).
    /// </summary>
    internal static (double[] Residuals, double[,] Jacobian, double[] InitialX) EvaluateSystemJacobian(
        SolverSystem system)
    {
        var compiled = ConstraintSystemCompiler.Compile(system);
        var allEqs = new List<ResidualEquation>(compiled.ZeroVarEquations.Count + compiled.VariableEquations.Count);
        allEqs.AddRange(compiled.ZeroVarEquations);
        allEqs.AddRange(compiled.VariableEquations);

        int rows = allEqs.Sum(e => e.RowCount);
        int cols = compiled.GlobalX.Length;
        var f = new double[rows];
        var j = new double[rows, cols];

        int row = 0;
        foreach (ResidualEquation eq in allEqs)
        {
            eq.Evaluate(compiled.GlobalX, f, j, row, v => v);
            row += eq.RowCount;
        }

        return (f, j, compiled.GlobalX);
    }

    internal static void AnalyzeComponentDiagnostics(
        int localN,
        bool[] localIsRadius,
        List<ResidualEquation> localizedEqs,
        DogLegLmSolver.NumericSolveOutcome solveOutcome,
        SolveOptions options,
        List<int> compVars,
        bool[] varIsFullyConstrained,
        HashSet<Guid> redundantIds,
        HashSet<Guid> conflictingIds,
        ref int totalDof,
        ref bool anyDiverged)
    {
        int m = localizedEqs.Sum(e => e.RowCount);
        if (m == 0)
        {
            totalDof += localN;
            return;
        }

        var f = new double[m];
        var jac = new double[m, localN];
        var isStructural = new bool[m];
        var rowConstraintIds = new Guid?[m];

        int row = 0;
        foreach (ResidualEquation eq in localizedEqs)
        {
            eq.Evaluate(solveOutcome.SolvedX, f, jac, row, v => v);
            for (int r = 0; r < eq.RowCount; r++)
            {
                isStructural[row + r] = eq.IsStructural;
                rowConstraintIds[row + r] = eq.ConstraintId;
            }
            row += eq.RowCount;
        }

        var qr = DenseLinearAlgebra.ColumnPivotedQr(jac, Tolerances.RankPivotEps);
        int dof = localN - qr.Rank;
        totalDof += dof;

        if (dof == 0)
        {
            for (int i = 0; i < localN; i++)
            {
                varIsFullyConstrained[compVars[i]] = true;
            }
        }
        else
        {
            for (int i = 0; i < localN; i++)
            {
                double nullNormSq = 0.0;
                for (int c = 0; c < dof; c++)
                {
                    double val = qr.Nullspace[i, c];
                    nullNormSq += val * val;
                }
                if (Math.Sqrt(nullNormSq) < 1e-6)
                {
                    varIsFullyConstrained[compVars[i]] = true;
                }
            }
        }

        if (solveOutcome.ConvergedHard)
        {
            if (qr.Rank < m)
            {
                var redundantRows = DenseLinearAlgebra.FindRedundantRowIndices(
                    jac,
                    isStructural,
                    Tolerances.RankPivotEps);
                foreach (int r in redundantRows)
                {
                    if (rowConstraintIds[r] is { } cid)
                    {
                        redundantIds.Add(cid);
                    }
                }
            }
        }
        else
        {
            // Conflicting: run IIS deletion isolation on user constraints in this component
            var userConstraintIds = localizedEqs
                .Where(e => !e.IsStructural && e.ConstraintId.HasValue)
                .Select(e => e.ConstraintId!.Value)
                .Distinct()
                .ToList();

            if (userConstraintIds.Count == 0)
            {
                anyDiverged = true;
                return;
            }

            if (userConstraintIds.Count <= 40)
            {
                var activeSet = new HashSet<Guid>(userConstraintIds);
                foreach (Guid candidate in userConstraintIds)
                {
                    activeSet.Remove(candidate);
                    var subsetEqs = localizedEqs
                        .Where(e => e.IsStructural || (e.ConstraintId.HasValue && activeSet.Contains(e.ConstraintId.Value)))
                        .ToList();

                    var trial = DogLegLmSolver.SolveComponent(
                        localN,
                        subsetEqs,
                        localIsRadius,
                        solveOutcome.SolvedX,
                        Math.Min(60, options.MaxIterations),
                        options.ResidualTol,
                        options.StepTol,
                        dragTarget: null);

                    if (trial.ConvergedHard)
                    {
                        // Removing candidate resolves conflict -> candidate is part of IIS
                        activeSet.Add(candidate);
                    }
                }

                if (activeSet.Count > 0)
                {
                    foreach (Guid cid in activeSet)
                    {
                        conflictingIds.Add(cid);
                    }
                }
                else
                {
                    anyDiverged = true;
                }
            }
            else
            {
                // Fallback for oversized component: flag unsatisfied user constraints
                row = 0;
                foreach (ResidualEquation eq in localizedEqs)
                {
                    double maxR = 0.0;
                    for (int r = 0; r < eq.RowCount; r++)
                    {
                        maxR = Math.Max(maxR, Math.Abs(f[row + r]));
                    }
                    if (!eq.IsStructural && eq.ConstraintId is { } cid && maxR > options.ResidualTol)
                    {
                        conflictingIds.Add(cid);
                    }
                    row += eq.RowCount;
                }
                if (conflictingIds.Count == 0)
                {
                    anyDiverged = true;
                }
            }
        }
    }

    internal static Dictionary<Guid, EntityConstraintState> ComputeEntityStates(
        SolverSystem system,
        CompiledSystem compiled,
        bool[] varIsFullyConstrained,
        HashSet<Guid> redundantIds,
        HashSet<Guid> conflictingIds,
        bool computeDiagnostics)
    {
        var conflictingEntities = new HashSet<Guid>();
        var redundantEntities = new HashSet<Guid>();

        foreach (SolverConstraint c in system.Constraints)
        {
            if (conflictingIds.Contains(c.Id))
            {
                foreach (Guid eid in c.EntityIds)
                {
                    conflictingEntities.Add(eid);
                }
            }
            else if (redundantIds.Contains(c.Id))
            {
                foreach (Guid eid in c.EntityIds)
                {
                    redundantEntities.Add(eid);
                }
            }
        }

        bool IsPointConstrained(Guid ptId)
        {
            if (!computeDiagnostics) return false;
            int idx = compiled.PointIndexById[ptId];
            int root = compiled.PointUf.Find(idx);
            if (compiled.PointClassFixed[root]) return true;
            return varIsFullyConstrained[compiled.PointClassVarX[root]] &&
                   varIsFullyConstrained[compiled.PointClassVarY[root]];
        }

        bool IsRadiusConstrained(Guid curveId)
        {
            if (!computeDiagnostics) return false;
            int varIdx = compiled.RadiusVarByCurveId[curveId];
            return varIsFullyConstrained[varIdx];
        }

        var states = new Dictionary<Guid, EntityConstraintState>();

        foreach (SolverPoint pt in system.Points)
        {
            states[pt.Id] = Classify(
                pt.Id,
                IsPointConstrained(pt.Id),
                conflictingEntities,
                redundantEntities);
        }

        foreach (SolverLine line in system.Lines)
        {
            bool constrained = IsPointConstrained(line.StartPointId) && IsPointConstrained(line.EndPointId);
            bool conflict = conflictingEntities.Contains(line.Id) ||
                            conflictingEntities.Contains(line.StartPointId) ||
                            conflictingEntities.Contains(line.EndPointId);
            bool redundant = redundantEntities.Contains(line.Id) ||
                             redundantEntities.Contains(line.StartPointId) ||
                             redundantEntities.Contains(line.EndPointId);
            states[line.Id] = conflict ? EntityConstraintState.Conflicting
                : redundant ? EntityConstraintState.OverConstrained
                : constrained ? EntityConstraintState.FullyConstrained
                : EntityConstraintState.UnderConstrained;
        }

        foreach (SolverCircle circle in system.Circles)
        {
            bool constrained = IsPointConstrained(circle.CenterPointId) && IsRadiusConstrained(circle.Id);
            bool conflict = conflictingEntities.Contains(circle.Id) ||
                            conflictingEntities.Contains(circle.CenterPointId);
            bool redundant = redundantEntities.Contains(circle.Id) ||
                             redundantEntities.Contains(circle.CenterPointId);
            states[circle.Id] = conflict ? EntityConstraintState.Conflicting
                : redundant ? EntityConstraintState.OverConstrained
                : constrained ? EntityConstraintState.FullyConstrained
                : EntityConstraintState.UnderConstrained;
        }

        foreach (SolverArc arc in system.Arcs)
        {
            bool constrained = IsPointConstrained(arc.CenterPointId) &&
                               IsPointConstrained(arc.StartPointId) &&
                               IsPointConstrained(arc.EndPointId) &&
                               IsRadiusConstrained(arc.Id);
            bool conflict = conflictingEntities.Contains(arc.Id) ||
                            conflictingEntities.Contains(arc.CenterPointId) ||
                            conflictingEntities.Contains(arc.StartPointId) ||
                            conflictingEntities.Contains(arc.EndPointId);
            bool redundant = redundantEntities.Contains(arc.Id) ||
                             redundantEntities.Contains(arc.CenterPointId) ||
                             redundantEntities.Contains(arc.StartPointId) ||
                             redundantEntities.Contains(arc.EndPointId);
            states[arc.Id] = conflict ? EntityConstraintState.Conflicting
                : redundant ? EntityConstraintState.OverConstrained
                : constrained ? EntityConstraintState.FullyConstrained
                : EntityConstraintState.UnderConstrained;
        }

        return states;

        static EntityConstraintState Classify(
            Guid id,
            bool isFullyConstrained,
            HashSet<Guid> conflicting,
            HashSet<Guid> redundant) =>
            conflicting.Contains(id) ? EntityConstraintState.Conflicting
            : redundant.Contains(id) ? EntityConstraintState.OverConstrained
            : isFullyConstrained ? EntityConstraintState.FullyConstrained
            : EntityConstraintState.UnderConstrained;
    }

    internal static Dictionary<Guid, double> ComputeDrivenDimensions(
        SolverSystem system,
        Dictionary<Guid, (double X, double Y)> points,
        Dictionary<Guid, double> radii)
    {
        var linesById = system.Lines.ToDictionary(l => l.Id);
        var driven = new Dictionary<Guid, double>();

        foreach (SolverConstraint c in system.Constraints)
        {
            if (c.IsDriving)
            {
                continue;
            }

            switch (c.Kind)
            {
                case SolverConstraintKind.Distance:
                {
                    if (c.EntityIds.Count == 2 &&
                        points.TryGetValue(c.EntityIds[0], out var p1) &&
                        points.TryGetValue(c.EntityIds[1], out var p2))
                    {
                        double dx = p2.X - p1.X;
                        double dy = p2.Y - p1.Y;
                        driven[c.Id] = Math.Sqrt(dx * dx + dy * dy);
                    }
                    else if (c.EntityIds.Count == 2)
                    {
                        Guid ptId = points.ContainsKey(c.EntityIds[0]) ? c.EntityIds[0] : c.EntityIds[1];
                        Guid lnId = linesById.ContainsKey(c.EntityIds[0]) ? c.EntityIds[0] : c.EntityIds[1];
                        if (points.TryGetValue(ptId, out var p) && linesById.TryGetValue(lnId, out var line))
                        {
                            var a = points[line.StartPointId];
                            var b = points[line.EndPointId];
                            double dist = Math.Abs(Geometry2D.SignedDistancePointToLine(
                                new Vec2(p.X, p.Y), new Vec2(a.X, a.Y), new Vec2(b.X, b.Y)));
                            driven[c.Id] = dist;
                        }
                    }
                    break;
                }

                case SolverConstraintKind.HorizontalDistance:
                    if (c.EntityIds.Count >= 2 &&
                        points.TryGetValue(c.EntityIds[0], out var hp1) &&
                        points.TryGetValue(c.EntityIds[1], out var hp2))
                    {
                        driven[c.Id] = Math.Abs(hp2.X - hp1.X);
                    }
                    break;

                case SolverConstraintKind.VerticalDistance:
                    if (c.EntityIds.Count >= 2 &&
                        points.TryGetValue(c.EntityIds[0], out var vp1) &&
                        points.TryGetValue(c.EntityIds[1], out var vp2))
                    {
                        driven[c.Id] = Math.Abs(vp2.Y - vp1.Y);
                    }
                    break;

                case SolverConstraintKind.Angle:
                    if (c.EntityIds.Count >= 2 &&
                        linesById.TryGetValue(c.EntityIds[0], out var l1) &&
                        linesById.TryGetValue(c.EntityIds[1], out var l2))
                    {
                        var a = points[l1.StartPointId];
                        var b = points[l1.EndPointId];
                        var cPt = points[l2.StartPointId];
                        var d = points[l2.EndPointId];
                        double u1x = b.X - a.X, u1y = b.Y - a.Y;
                        double u2x = d.X - cPt.X, u2y = d.Y - cPt.Y;
                        driven[c.Id] = Math.Atan2(u1x * u2y - u1y * u2x, u1x * u2x + u1y * u2y);
                    }
                    break;

                case SolverConstraintKind.Radius:
                    if (c.EntityIds.Count >= 1 && radii.TryGetValue(c.EntityIds[0], out double rVal))
                    {
                        driven[c.Id] = rVal;
                    }
                    break;

                case SolverConstraintKind.Diameter:
                    if (c.EntityIds.Count >= 1 && radii.TryGetValue(c.EntityIds[0], out double radVal))
                    {
                        driven[c.Id] = 2.0 * radVal;
                    }
                    break;
            }
        }

        return driven;
    }
}
