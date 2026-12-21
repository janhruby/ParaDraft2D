using ParaDraft.Core;

namespace ParaDraft.Solver;

internal static class DogLegLmSolver
{
    public readonly record struct NumericSolveOutcome(
        bool ConvergedHard,
        int Iterations,
        double MaxHardResidual,
        double[] SolvedX
    );

    public static NumericSolveOutcome SolveComponent(
        int varCount,
        IReadOnlyList<ResidualEquation> hardEquations,
        bool[] isRadiusVar,
        double[] initialX,
        int maxIterations,
        double residualTol,
        double stepTol,
        (int VarX, int VarY, double TargetX, double TargetY, double Weight)? dragTarget)
    {
        var x = (double[])initialX.Clone();
        int hardRows = 0;
        foreach (ResidualEquation eq in hardEquations)
        {
            hardRows += eq.RowCount;
        }

        if (varCount == 0)
        {
            double maxRes0 = EvaluateMaxResidual(hardEquations, hardRows, x);
            return new NumericSolveOutcome(maxRes0 <= residualTol, 0, maxRes0, x);
        }

        bool hasDrag = dragTarget is not null;
        int totalRows = hardRows + (hasDrag ? 2 : 0);
        if (totalRows == 0)
        {
            return new NumericSolveOutcome(true, 0, 0.0, x);
        }

        var f = new double[totalRows];
        var j = new double[totalRows, varCount];
        var fNew = new double[totalRows];

        EvaluateAll(hardEquations, hardRows, dragTarget, x, f, j);
        double maxHard = ComputeMaxAbsPrefix(f, hardRows);

        if (!hasDrag && maxHard <= residualTol)
        {
            return new NumericSolveOutcome(true, 0, maxHard, x);
        }

        double cost = 0.5 * Dot(f, f, totalRows);
        double trustRadius = 10.0;
        double lmLambda = 1e-6;
        int iterations = 0;

        var g = new double[varCount];
        var dxGn = new double[varCount];
        var dxCauchy = new double[varCount];
        var dxStep = new double[varCount];
        var xCand = new double[varCount];
        var jg = new double[totalRows];
        var jDx = new double[totalRows];

        for (int iter = 0; iter < maxIterations; iter++)
        {
            iterations = iter + 1;

            // Gradient g = J^T * f
            ComputeTransposeMatVec(j, f, totalRows, varCount, g);
            double gNorm = Math.Sqrt(Dot(g, g, varCount));
            if (gNorm < 1e-15 && (!hasDrag ? maxHard <= residualTol : true))
            {
                break;
            }

            // Cauchy step: dx_c = -(||g||^2 / ||J*g||^2) * g
            ComputeMatVec(j, g, totalRows, varCount, jg);
            double jgNormSq = Dot(jg, jg, totalRows);
            double gNormSq = gNorm * gNorm;
            double cauchyScale = jgNormSq > 1e-24 ? gNormSq / jgNormSq : 0.0;
            for (int k = 0; k < varCount; k++)
            {
                dxCauchy[k] = -cauchyScale * g[k];
            }

            bool usedStep = false;
            bool gnAvailable = TryComputeMinNormGaussNewton(j, f, g, totalRows, varCount, dxGn);

            if (gnAvailable)
            {
                double gnNorm = Norm2(dxGn, varCount);
                double cauchyNorm = Norm2(dxCauchy, varCount);

                if (gnNorm <= trustRadius)
                {
                    Array.Copy(dxGn, dxStep, varCount);
                }
                else if (cauchyNorm >= trustRadius)
                {
                    double scale = cauchyNorm > 1e-18 ? trustRadius / cauchyNorm : 0.0;
                    for (int k = 0; k < varCount; k++)
                    {
                        dxStep[k] = dxCauchy[k] * scale;
                    }
                }
                else
                {
                    // DogLeg interpolation between Cauchy and Gauss-Newton
                    double aa = 0.0;
                    double bb = 0.0;
                    for (int k = 0; k < varCount; k++)
                    {
                        double diff = dxGn[k] - dxCauchy[k];
                        aa += diff * diff;
                        bb += dxCauchy[k] * diff;
                    }
                    double cc = cauchyNorm * cauchyNorm - trustRadius * trustRadius;
                    double disc = Math.Max(0.0, bb * bb - aa * cc);
                    double beta = aa > 1e-24 ? (-bb + Math.Sqrt(disc)) / aa : 0.0;
                    beta = Math.Clamp(beta, 0.0, 1.0);
                    for (int k = 0; k < varCount; k++)
                    {
                        dxStep[k] = dxCauchy[k] + beta * (dxGn[k] - dxCauchy[k]);
                    }
                }

                ClampRadiusStep(x, dxStep, isRadiusVar, varCount);
                for (int k = 0; k < varCount; k++)
                {
                    xCand[k] = x[k] + dxStep[k];
                }

                EvaluateAll(hardEquations, hardRows, dragTarget, xCand, fNew, null);
                double newCost = 0.5 * Dot(fNew, fNew, totalRows);

                ComputeMatVec(j, dxStep, totalRows, varCount, jDx);
                double predRed = 0.0;
                for (int r = 0; r < totalRows; r++)
                {
                    double mVal = f[r] + jDx[r];
                    predRed += 0.5 * (f[r] * f[r] - mVal * mVal);
                }

                double rho = predRed > 1e-24 ? (cost - newCost) / predRed : -1.0;
                if (rho > 0.0 && newCost < cost)
                {
                    double stepNorm = Norm2(dxStep, varCount);
                    Array.Copy(xCand, x, varCount);
                    EvaluateAll(hardEquations, hardRows, dragTarget, x, f, j);
                    cost = newCost;
                    maxHard = ComputeMaxAbsPrefix(f, hardRows);
                    usedStep = true;

                    if (rho > 0.75)
                    {
                        trustRadius = Math.Max(trustRadius, 3.0 * stepNorm);
                    }
                    else if (rho < 0.25)
                    {
                        trustRadius = Math.Max(1e-12, 0.5 * trustRadius);
                    }

                    if (!hasDrag && maxHard <= residualTol)
                    {
                        return new NumericSolveOutcome(true, iterations, maxHard, x);
                    }
                    if (stepNorm < stepTol)
                    {
                        break;
                    }
                }
                else
                {
                    trustRadius = Math.Max(1e-12, 0.25 * trustRadius);
                }
            }

            if (!usedStep)
            {
                // Damped Levenberg-Marquardt fallback
                bool lmAccepted = false;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    if (!TryComputeLmStep(j, f, g, totalRows, varCount, lmLambda, dxStep))
                    {
                        lmLambda *= 10.0;
                        continue;
                    }

                    ClampRadiusStep(x, dxStep, isRadiusVar, varCount);
                    double stepNorm = Norm2(dxStep, varCount);
                    if (stepNorm < stepTol)
                    {
                        break;
                    }

                    for (int k = 0; k < varCount; k++)
                    {
                        xCand[k] = x[k] + dxStep[k];
                    }

                    EvaluateAll(hardEquations, hardRows, dragTarget, xCand, fNew, null);
                    double newCost = 0.5 * Dot(fNew, fNew, totalRows);
                    if (newCost < cost)
                    {
                        Array.Copy(xCand, x, varCount);
                        EvaluateAll(hardEquations, hardRows, dragTarget, x, f, j);
                        cost = newCost;
                        maxHard = ComputeMaxAbsPrefix(f, hardRows);
                        lmLambda = Math.Max(1e-12, lmLambda * 0.3);
                        trustRadius = Math.Max(trustRadius, stepNorm);
                        lmAccepted = true;
                        break;
                    }

                    lmLambda = Math.Min(1e10, lmLambda * 5.0);
                }

                if (!hasDrag && maxHard <= residualTol)
                {
                    return new NumericSolveOutcome(true, iterations, maxHard, x);
                }

                if (!lmAccepted)
                {
                    break;
                }
            }
        }

        // If DragTarget was active, polish hard constraints without drag so hard residuals meet tol
        if (hasDrag && hardRows > 0 && maxHard > residualTol)
        {
            var polish = SolveComponent(
                varCount,
                hardEquations,
                isRadiusVar,
                x,
                Math.Min(30, maxIterations),
                residualTol,
                stepTol,
                dragTarget: null);
            x = polish.SolvedX;
            maxHard = polish.MaxHardResidual;
            iterations += polish.Iterations;
        }

        return new NumericSolveOutcome(maxHard <= residualTol, iterations, maxHard, x);
    }

    private static bool TryComputeMinNormGaussNewton(
        double[,] j,
        double[] f,
        double[] g,
        int m,
        int n,
        double[] dxOut)
    {
        if (m <= n)
        {
            // Underdetermined/square minimum-norm: dx = -J^T * (J * J^T)^-1 * f
            var jjt = new double[m, m];
            for (int r1 = 0; r1 < m; r1++)
            {
                for (int r2 = r1; r2 < m; r2++)
                {
                    double sum = 0.0;
                    for (int c = 0; c < n; c++)
                    {
                        sum += j[r1, c] * j[r2, c];
                    }
                    jjt[r1, r2] = sum;
                    jjt[r2, r1] = sum;
                }
            }

            var rhs = new double[m];
            for (int r = 0; r < m; r++)
            {
                rhs[r] = -f[r];
            }

            var y = new double[m];
            if (!DenseLinearAlgebra.TryCholeskySolve(jjt, rhs, y))
            {
                return false;
            }

            ComputeTransposeMatVec(j, y, m, n, dxOut);
            return true;
        }
        else
        {
            // Overdetermined: dx = -(J^T * J)^-1 * g
            var jtj = new double[n, n];
            for (int c1 = 0; c1 < n; c1++)
            {
                for (int c2 = c1; c2 < n; c2++)
                {
                    double sum = 0.0;
                    for (int r = 0; r < m; r++)
                    {
                        sum += j[r, c1] * j[r, c2];
                    }
                    jtj[c1, c2] = sum;
                    jtj[c2, c1] = sum;
                }
            }

            var rhs = new double[n];
            for (int c = 0; c < n; c++)
            {
                rhs[c] = -g[c];
            }

            return DenseLinearAlgebra.TryCholeskySolve(jtj, rhs, dxOut);
        }
    }

    private static bool TryComputeLmStep(
        double[,] j,
        double[] f,
        double[] g,
        int m,
        int n,
        double lambda,
        double[] dxOut)
    {
        if (m < n)
        {
            var jjt = new double[m, m];
            for (int r1 = 0; r1 < m; r1++)
            {
                for (int r2 = r1; r2 < m; r2++)
                {
                    double sum = 0.0;
                    for (int c = 0; c < n; c++)
                    {
                        sum += j[r1, c] * j[r2, c];
                    }
                    jjt[r1, r2] = sum;
                    jjt[r2, r1] = sum;
                }
                jjt[r1, r1] += lambda;
            }

            var rhs = new double[m];
            for (int r = 0; r < m; r++)
            {
                rhs[r] = -f[r];
            }

            var y = new double[m];
            if (!DenseLinearAlgebra.TryCholeskySolve(jjt, rhs, y))
            {
                return false;
            }

            ComputeTransposeMatVec(j, y, m, n, dxOut);
            return true;
        }
        else
        {
            var jtj = new double[n, n];
            for (int c1 = 0; c1 < n; c1++)
            {
                for (int c2 = c1; c2 < n; c2++)
                {
                    double sum = 0.0;
                    for (int r = 0; r < m; r++)
                    {
                        sum += j[r, c1] * j[r, c2];
                    }
                    jtj[c1, c2] = sum;
                    jtj[c2, c1] = sum;
                }
                jtj[c1, c1] += lambda;
            }

            var rhs = new double[n];
            for (int c = 0; c < n; c++)
            {
                rhs[c] = -g[c];
            }

            return DenseLinearAlgebra.TryCholeskySolve(jtj, rhs, dxOut);
        }
    }

    private static void ClampRadiusStep(double[] x, double[] dx, bool[] isRadiusVar, int n)
    {
        double alpha = 1.0;
        for (int k = 0; k < n; k++)
        {
            if (isRadiusVar[k] && x[k] + alpha * dx[k] < Tolerances.GeoEps)
            {
                double allowed = (Tolerances.GeoEps - x[k]) / dx[k];
                if (allowed >= 0.0 && allowed < alpha)
                {
                    alpha = Math.Max(0.0, allowed * 0.99);
                }
            }
        }
        if (alpha < 1.0)
        {
            for (int k = 0; k < n; k++)
            {
                dx[k] *= alpha;
            }
        }
    }

    private static void EvaluateAll(
        IReadOnlyList<ResidualEquation> hardEquations,
        int hardRows,
        (int VarX, int VarY, double TargetX, double TargetY, double Weight)? dragTarget,
        double[] x,
        double[] f,
        double[,]? jac)
    {
        Array.Clear(f);
        if (jac is not null)
        {
            Array.Clear(jac);
        }

        int row = 0;
        foreach (ResidualEquation eq in hardEquations)
        {
            eq.Evaluate(x, f, jac, row, v => v);
            row += eq.RowCount;
        }

        if (dragTarget is { } drag)
        {
            double sw = Math.Sqrt(Math.Max(drag.Weight, 1e-12));
            f[hardRows] = sw * (x[drag.VarX] - drag.TargetX);
            f[hardRows + 1] = sw * (x[drag.VarY] - drag.TargetY);
            if (jac is not null)
            {
                jac[hardRows, drag.VarX] = sw;
                jac[hardRows + 1, drag.VarY] = sw;
            }
        }
    }

    private static double EvaluateMaxResidual(IReadOnlyList<ResidualEquation> hardEquations, int hardRows, double[] x)
    {
        if (hardRows == 0)
        {
            return 0.0;
        }

        var f = new double[hardRows];
        int row = 0;
        foreach (ResidualEquation eq in hardEquations)
        {
            eq.Evaluate(x, f, null, row, v => v);
            row += eq.RowCount;
        }
        return ComputeMaxAbsPrefix(f, hardRows);
    }

    private static double ComputeMaxAbsPrefix(double[] f, int count)
    {
        double max = 0.0;
        for (int i = 0; i < count; i++)
        {
            double a = Math.Abs(f[i]);
            if (a > max)
            {
                max = a;
            }
        }
        return max;
    }

    private static double Dot(double[] a, double[] b, int len)
    {
        double s = 0.0;
        for (int i = 0; i < len; i++)
        {
            s += a[i] * b[i];
        }
        return s;
    }

    private static double Norm2(double[] a, int len) => Math.Sqrt(Dot(a, a, len));

    private static void ComputeMatVec(double[,] a, double[] v, int m, int n, double[] outVec)
    {
        for (int i = 0; i < m; i++)
        {
            double sum = 0.0;
            for (int j = 0; j < n; j++)
            {
                sum += a[i, j] * v[j];
            }
            outVec[i] = sum;
        }
    }

    private static void ComputeTransposeMatVec(double[,] a, double[] v, int m, int n, double[] outVec)
    {
        Array.Clear(outVec, 0, n);
        for (int i = 0; i < m; i++)
        {
            double vi = v[i];
            if (vi == 0.0) continue;
            for (int j = 0; j < n; j++)
            {
                outVec[j] += a[i, j] * vi;
            }
        }
    }
}
