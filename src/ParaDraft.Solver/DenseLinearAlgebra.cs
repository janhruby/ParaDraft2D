namespace ParaDraft.Solver;

internal static class DenseLinearAlgebra
{
    public static bool TryCholeskySolve(double[,] a, double[] b, double[] x)
    {
        int n = b.Length;
        if (n == 0)
        {
            return true;
        }

        var l = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j <= i; j++)
            {
                double sum = a[i, j];
                for (int k = 0; k < j; k++)
                {
                    sum -= l[i, k] * l[j, k];
                }

                if (i == j)
                {
                    if (sum <= 1e-14 || double.IsNaN(sum))
                    {
                        return false;
                    }
                    l[i, j] = Math.Sqrt(sum);
                }
                else
                {
                    l[i, j] = sum / l[j, j];
                }
            }
        }

        // Forward substitution: L * y = b
        var y = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = b[i];
            for (int k = 0; k < i; k++)
            {
                sum -= l[i, k] * y[k];
            }
            y[i] = sum / l[i, i];
        }

        // Backward substitution: L^T * x = y
        for (int i = n - 1; i >= 0; i--)
        {
            double sum = y[i];
            for (int k = i + 1; k < n; k++)
            {
                sum -= l[k, i] * x[k];
            }
            x[i] = sum / l[i, i];
        }

        return true;
    }

    public readonly record struct QrResult(int Rank, int[] Permutation, double[,] R, double[,] Nullspace);

    /// <summary>
    /// Computes column-pivoted Householder QR factorization of an m x n matrix A (A*P = Q*R),
    /// its numerical rank, and an orthonormal nullspace basis N (n x (n - Rank)) in original column order.
    /// </summary>
    public static QrResult ColumnPivotedQr(double[,] matrix, double rankPivotEps)
    {
        int m = matrix.GetLength(0);
        int n = matrix.GetLength(1);

        if (n == 0)
        {
            return new QrResult(0, [], new double[m, 0], new double[0, 0]);
        }

        if (m == 0)
        {
            var identityNull = new double[n, n];
            var perm0 = new int[n];
            for (int i = 0; i < n; i++)
            {
                perm0[i] = i;
                identityNull[i, i] = 1.0;
            }
            return new QrResult(0, perm0, new double[0, n], identityNull);
        }

        var r = (double[,])matrix.Clone();
        var perm = new int[n];
        var colNormSq = new double[n];
        for (int j = 0; j < n; j++)
        {
            perm[j] = j;
            double normSq = 0.0;
            for (int i = 0; i < m; i++)
            {
                normSq += r[i, j] * r[i, j];
            }
            colNormSq[j] = normSq;
        }

        int maxK = Math.Min(m, n);
        int rank = 0;

        for (int k = 0; k < maxK; k++)
        {
            // Find pivot column with largest remaining norm^2
            int pivotCol = k;
            double bestNormSq = -1.0;
            for (int j = k; j < n; j++)
            {
                if (colNormSq[j] > bestNormSq)
                {
                    bestNormSq = colNormSq[j];
                    pivotCol = j;
                }
            }

            if (bestNormSq <= rankPivotEps * rankPivotEps)
            {
                break;
            }

            if (pivotCol != k)
            {
                SwapColumns(r, m, k, pivotCol);
                (perm[k], perm[pivotCol]) = (perm[pivotCol], perm[k]);
                (colNormSq[k], colNormSq[pivotCol]) = (colNormSq[pivotCol], colNormSq[k]);
            }

            // Householder vector on column k, rows k..m-1
            double norm = 0.0;
            for (int i = k; i < m; i++)
            {
                norm += r[i, k] * r[i, k];
            }
            norm = Math.Sqrt(norm);
            if (norm <= rankPivotEps)
            {
                break;
            }

            double alpha = r[k, k] >= 0.0 ? -norm : norm;
            double v0 = r[k, k] - alpha;
            var v = new double[m - k];
            v[0] = 1.0;
            double vNormSq = 1.0;
            for (int i = k + 1; i < m; i++)
            {
                double val = r[i, k] / v0;
                v[i - k] = val;
                vNormSq += val * val;
            }
            double beta = 2.0 / vNormSq;

            r[k, k] = alpha;
            for (int i = k + 1; i < m; i++)
            {
                r[i, k] = 0.0;
            }

            // Apply Householder reflection to columns k+1..n-1
            for (int j = k + 1; j < n; j++)
            {
                double dot = 0.0;
                for (int i = k; i < m; i++)
                {
                    dot += v[i - k] * r[i, j];
                }
                double scale = beta * dot;
                for (int i = k; i < m; i++)
                {
                    r[i, j] -= scale * v[i - k];
                }

                // Update remaining column norm^2
                double rem = 0.0;
                for (int i = k + 1; i < m; i++)
                {
                    rem += r[i, j] * r[i, j];
                }
                colNormSq[j] = rem;
            }

            rank++;
        }

        int nullDim = n - rank;
        var nullspace = new double[n, nullDim];
        if (nullDim > 0)
        {
            var zPerm = new double[n];
            for (int col = 0; col < nullDim; col++)
            {
                Array.Clear(zPerm);
                zPerm[rank + col] = 1.0;

                // Back-substitute R11 * u = -R12[:, col]
                for (int i = rank - 1; i >= 0; i--)
                {
                    double sum = -r[i, rank + col];
                    for (int j = i + 1; j < rank; j++)
                    {
                        sum -= r[i, j] * zPerm[j];
                    }
                    zPerm[i] = sum / r[i, i];
                }

                for (int i = 0; i < n; i++)
                {
                    nullspace[perm[i], col] = zPerm[i];
                }
            }

            // Orthonormalize columns via two-pass Modified Gram-Schmidt
            for (int c = 0; c < nullDim; c++)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int prev = 0; prev < c; prev++)
                    {
                        double dot = 0.0;
                        for (int i = 0; i < n; i++)
                        {
                            dot += nullspace[i, c] * nullspace[i, prev];
                        }
                        for (int i = 0; i < n; i++)
                        {
                            nullspace[i, c] -= dot * nullspace[i, prev];
                        }
                    }
                }

                double norm = 0.0;
                for (int i = 0; i < n; i++)
                {
                    norm += nullspace[i, c] * nullspace[i, c];
                }
                norm = Math.Sqrt(norm);
                if (norm > 1e-15)
                {
                    for (int i = 0; i < n; i++)
                    {
                        nullspace[i, c] /= norm;
                    }
                }
            }
        }

        return new QrResult(rank, perm, r, nullspace);
    }

    /// <summary>
    /// Identifies row indices that are linearly dependent on earlier (or structural) rows.
    /// Structural rows are processed first so user rows are flagged redundant instead of structural rows.
    /// </summary>
    public static List<int> FindRedundantRowIndices(
        double[,] jacobian,
        bool[] isStructuralRow,
        double rankPivotEps)
    {
        int m = jacobian.GetLength(0);
        int n = jacobian.GetLength(1);
        var redundant = new List<int>();
        if (m == 0)
        {
            return redundant;
        }

        var basis = new List<double[]>(Math.Min(m, n));
        var row = new double[n];

        // Pass 1: structural rows first; Pass 2: user rows
        for (int pass = 0; pass < 2; pass++)
        {
            bool wantStructural = pass == 0;
            for (int r = 0; r < m; r++)
            {
                if (isStructuralRow[r] != wantStructural)
                {
                    continue;
                }

                double origNormSq = 0.0;
                for (int j = 0; j < n; j++)
                {
                    row[j] = jacobian[r, j];
                    origNormSq += row[j] * row[j];
                }

                if (origNormSq <= rankPivotEps * rankPivotEps)
                {
                    if (!wantStructural)
                    {
                        redundant.Add(r);
                    }
                    continue;
                }

                // Two-pass Modified Gram-Schmidt against orthonormal basis
                for (int gs = 0; gs < 2; gs++)
                {
                    foreach (double[] q in basis)
                    {
                        double dot = 0.0;
                        for (int j = 0; j < n; j++)
                        {
                            dot += row[j] * q[j];
                        }
                        for (int j = 0; j < n; j++)
                        {
                            row[j] -= dot * q[j];
                        }
                    }
                }

                double remNormSq = 0.0;
                for (int j = 0; j < n; j++)
                {
                    remNormSq += row[j] * row[j];
                }

                double remNorm = Math.Sqrt(remNormSq);
                if (remNorm <= rankPivotEps)
                {
                    if (!wantStructural)
                    {
                        redundant.Add(r);
                    }
                }
                else
                {
                    var qNew = new double[n];
                    for (int j = 0; j < n; j++)
                    {
                        qNew[j] = row[j] / remNorm;
                    }
                    basis.Add(qNew);
                }
            }
        }

        return redundant;
    }

    private static void SwapColumns(double[,] a, int rows, int colA, int colB)
    {
        for (int i = 0; i < rows; i++)
        {
            (a[i, colA], a[i, colB]) = (a[i, colB], a[i, colA]);
        }
    }
}
