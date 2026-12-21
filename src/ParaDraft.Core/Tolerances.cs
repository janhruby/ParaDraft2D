namespace ParaDraft.Core;

/// <summary>
/// Centralized numerical tolerances used across geometry, solver, and export modules.
/// </summary>
public static class Tolerances
{
    public const double GeoEps = 1e-9;             // General geometric coincidence / zero-length check (mm)
    public const double AngleEps = 1e-9;           // Collinearity / parallel dot-product check (rad)
    public const double SolverResidualEps = 1e-10; // Convergence stop threshold for ||f(x)||_inf
    public const double SolverStepEps = 1e-12;     // Minimum parameter delta before termination
    public const double RankPivotEps = 1e-8;       // QR/SVD singular value cutoff for rank/DOF
    public const double MergePointEps = 1e-6;      // Endpoint merge & half-edge loop stitching (mm)
    public const double CurveChordTolMm = 0.01;    // Max chord sagitta when flattening arcs if required
    public const double HitRadiusPx = 8.0;         // Screen-space pointer hit-testing radius (px)
    public const double SnapRadiusPx = 12.0;       // Screen-space pointer magnetic snap radius (px)
}
