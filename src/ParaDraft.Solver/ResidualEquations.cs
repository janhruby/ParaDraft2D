using ParaDraft.Core;

namespace ParaDraft.Solver;

internal enum ResidualOpKind
{
    PointCoincidentMismatch,
    FixMismatch,
    PointOnLine,
    PointOnCircle,
    Horizontal,
    Vertical,
    Parallel,
    Perpendicular,
    TangentLineCircle,
    TangentCircleCircle,
    EqualLine,
    EqualRadius,
    Midpoint,
    SymmetricLine,
    SymmetricPoint,
    DistancePointPoint,
    DistancePointLine,
    HorizontalDistance,
    VerticalDistance,
    Angle,
    Radius,
    Diameter
}

internal sealed record PointRef(int VarX, int VarY, double FixedX, double FixedY)
{
    public (double X, double Y) Get(double[] x) =>
        (VarX >= 0 ? x[VarX] : FixedX, VarY >= 0 ? x[VarY] : FixedY);
}

internal sealed record RadiusRef(int VarR, double FixedR)
{
    public double Get(double[] x) => VarR >= 0 ? x[VarR] : FixedR;
}

internal sealed class ResidualEquation
{
    public required Guid? ConstraintId { get; init; }
    public required ResidualOpKind Op { get; init; }
    public required int RowCount { get; init; }
    public required bool IsStructural { get; init; }
    public PointRef? P1 { get; init; }
    public PointRef? P2 { get; init; }
    public PointRef? P3 { get; init; }
    public PointRef? P4 { get; init; }
    public RadiusRef? R1 { get; init; }
    public RadiusRef? R2 { get; init; }
    public double Target { get; init; }
    public double Target2 { get; init; }
    public int Sign { get; init; } = 1;
    public int SecondarySign { get; init; } = 1;

    public void CollectVariableIndices(HashSet<int> vars)
    {
        AddPoint(P1, vars);
        AddPoint(P2, vars);
        AddPoint(P3, vars);
        AddPoint(P4, vars);
        if (R1 is { VarR: >= 0 } r1) vars.Add(r1.VarR);
        if (R2 is { VarR: >= 0 } r2) vars.Add(r2.VarR);

        static void AddPoint(PointRef? p, HashSet<int> set)
        {
            if (p is null) return;
            if (p.VarX >= 0) set.Add(p.VarX);
            if (p.VarY >= 0) set.Add(p.VarY);
        }
    }

    public void Evaluate(
        double[] x,
        double[] f,
        double[,]? jac,
        int rowOffset,
        Func<int, int> mapVar)
    {
        const double LenClamp = 1e-12;

        switch (Op)
        {
            case ResidualOpKind.PointCoincidentMismatch:
            {
                var (x1, y1) = P1!.Get(x);
                var (x2, y2) = P2!.Get(x);
                f[rowOffset] = x1 - x2;
                f[rowOffset + 1] = y1 - y2;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), -1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarY), 1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P2.VarY), -1.0);
                }
                break;
            }

            case ResidualOpKind.FixMismatch:
            {
                var (px, py) = P1!.Get(x);
                f[rowOffset] = px - Target;
                f[rowOffset + 1] = py - Target2;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), 1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarY), 1.0);
                }
                break;
            }

            case ResidualOpKind.PointOnLine:
            {
                EvalPointLineSignedDist(x, f, jac, rowOffset, mapVar, P1!, P2!, P3!, 1, 0.0);
                break;
            }

            case ResidualOpKind.DistancePointLine:
            {
                EvalPointLineSignedDist(x, f, jac, rowOffset, mapVar, P1!, P2!, P3!, Sign, Target);
                break;
            }

            case ResidualOpKind.TangentLineCircle:
            {
                var (ox, oy) = P1!.Get(x);
                var (ax, ay) = P2!.Get(x);
                var (bx, by) = P3!.Get(x);
                double r = R1!.Get(x);

                double dx = bx - ax;
                double dy = by - ay;
                double lenSq = dx * dx + dy * dy;
                double rawLen = Math.Sqrt(lenSq);
                double len = Math.Max(rawLen, LenClamp);

                double cross = (ox - ax) * dy - (oy - ay) * dx;
                double signedDist = cross / len;
                f[rowOffset] = Sign * signedDist - r;

                if (jac is not null)
                {
                    double sOverL = Sign / len;
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), sOverL * dy);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -sOverL * dx);

                    double dCrossAx = oy - by;
                    double dCrossAy = bx - ox;
                    double dCrossBx = ay - oy;
                    double dCrossBy = ox - ax;

                    if (rawLen >= LenClamp)
                    {
                        double sdTerm = Sign * signedDist / lenSq;
                        AddGrad(jac, rowOffset, mapVar(P2.VarX), sOverL * dCrossAx + sdTerm * dx);
                        AddGrad(jac, rowOffset, mapVar(P2.VarY), sOverL * dCrossAy + sdTerm * dy);
                        AddGrad(jac, rowOffset, mapVar(P3.VarX), sOverL * dCrossBx - sdTerm * dx);
                        AddGrad(jac, rowOffset, mapVar(P3.VarY), sOverL * dCrossBy - sdTerm * dy);
                    }
                    else
                    {
                        AddGrad(jac, rowOffset, mapVar(P2.VarX), sOverL * dCrossAx);
                        AddGrad(jac, rowOffset, mapVar(P2.VarY), sOverL * dCrossAy);
                        AddGrad(jac, rowOffset, mapVar(P3.VarX), sOverL * dCrossBx);
                        AddGrad(jac, rowOffset, mapVar(P3.VarY), sOverL * dCrossBy);
                    }

                    AddGrad(jac, rowOffset, mapVar(R1.VarR), -1.0);
                }
                break;
            }

            case ResidualOpKind.PointOnCircle:
            {
                var (px, py) = P1!.Get(x);
                var (cx, cy) = P2!.Get(x);
                double r = R1!.Get(x);
                double dx = px - cx;
                double dy = py - cy;
                double rawD = Math.Sqrt(dx * dx + dy * dy);
                double d = Math.Max(rawD, LenClamp);
                f[rowOffset] = rawD - r;

                if (jac is not null)
                {
                    double gx = dx / d;
                    double gy = dy / d;
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), gx);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), gy);
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), -gx);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), -gy);
                    AddGrad(jac, rowOffset, mapVar(R1.VarR), -1.0);
                }
                break;
            }

            case ResidualOpKind.Horizontal:
            {
                var (_, ay) = P1!.Get(x);
                var (_, by) = P2!.Get(x);
                f[rowOffset] = by - ay;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -1.0);
                }
                break;
            }

            case ResidualOpKind.Vertical:
            {
                var (ax, _) = P1!.Get(x);
                var (bx, _) = P2!.Get(x);
                f[rowOffset] = bx - ax;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -1.0);
                }
                break;
            }

            case ResidualOpKind.Parallel:
            {
                var (ax, ay) = P1!.Get(x);
                var (bx, by) = P2!.Get(x);
                var (cx, cy) = P3!.Get(x);
                var (dx, dy) = P4!.Get(x);

                double ux = bx - ax;
                double uy = by - ay;
                double rawL1 = Math.Sqrt(ux * ux + uy * uy);
                double l1 = Math.Max(rawL1, LenClamp);
                double uhx = ux / l1;
                double uhy = uy / l1;

                double vx = dx - cx;
                double vy = dy - cy;
                double rawL2 = Math.Sqrt(vx * vx + vy * vy);
                double l2 = Math.Max(rawL2, LenClamp);
                double vhx = vx / l2;
                double vhy = vy / l2;

                double res = uhx * vhy - uhy * vhx;
                f[rowOffset] = res;

                if (jac is not null)
                {
                    double gux = (vhy - res * uhx) / l1;
                    double guy = (-vhx - res * uhy) / l1;
                    double gvx = (-uhy - res * vhx) / l2;
                    double gvy = (uhx - res * vhy) / l2;

                    AddGrad(jac, rowOffset, mapVar(P2.VarX), gux);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), guy);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -gux);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -guy);

                    AddGrad(jac, rowOffset, mapVar(P4.VarX), gvx);
                    AddGrad(jac, rowOffset, mapVar(P4.VarY), gvy);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), -gvx);
                    AddGrad(jac, rowOffset, mapVar(P3.VarY), -gvy);
                }
                break;
            }

            case ResidualOpKind.Perpendicular:
            {
                var (ax, ay) = P1!.Get(x);
                var (bx, by) = P2!.Get(x);
                var (cx, cy) = P3!.Get(x);
                var (dx, dy) = P4!.Get(x);

                double ux = bx - ax;
                double uy = by - ay;
                double l1 = Math.Max(Math.Sqrt(ux * ux + uy * uy), LenClamp);
                double uhx = ux / l1;
                double uhy = uy / l1;

                double vx = dx - cx;
                double vy = dy - cy;
                double l2 = Math.Max(Math.Sqrt(vx * vx + vy * vy), LenClamp);
                double vhx = vx / l2;
                double vhy = vy / l2;

                double res = uhx * vhx + uhy * vhy;
                f[rowOffset] = res;

                if (jac is not null)
                {
                    double gux = (vhx - res * uhx) / l1;
                    double guy = (vhy - res * uhy) / l1;
                    double gvx = (uhx - res * vhx) / l2;
                    double gvy = (uhy - res * vhy) / l2;

                    AddGrad(jac, rowOffset, mapVar(P2.VarX), gux);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), guy);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -gux);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -guy);

                    AddGrad(jac, rowOffset, mapVar(P4.VarX), gvx);
                    AddGrad(jac, rowOffset, mapVar(P4.VarY), gvy);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), -gvx);
                    AddGrad(jac, rowOffset, mapVar(P3.VarY), -gvy);
                }
                break;
            }

            case ResidualOpKind.TangentCircleCircle:
            {
                var (x1, y1) = P1!.Get(x);
                var (x2, y2) = P2!.Get(x);
                double r1 = R1!.Get(x);
                double r2 = R2!.Get(x);

                double dx = x2 - x1;
                double dy = y2 - y1;
                double rawD = Math.Sqrt(dx * dx + dy * dy);
                double d = Math.Max(rawD, LenClamp);

                if (Sign >= 0)
                {
                    // External tangency: ||O2 - O1|| - (r1 + r2) = 0
                    f[rowOffset] = rawD - (r1 + r2);
                    if (jac is not null)
                    {
                        double gx = dx / d;
                        double gy = dy / d;
                        AddGrad(jac, rowOffset, mapVar(P2.VarX), gx);
                        AddGrad(jac, rowOffset, mapVar(P2.VarY), gy);
                        AddGrad(jac, rowOffset, mapVar(P1.VarX), -gx);
                        AddGrad(jac, rowOffset, mapVar(P1.VarY), -gy);
                        AddGrad(jac, rowOffset, mapVar(R1.VarR), -1.0);
                        AddGrad(jac, rowOffset, mapVar(R2.VarR), -1.0);
                    }
                }
                else
                {
                    // Internal tangency: ||O2 - O1|| - SecondarySign * (r1 - r2) = 0
                    f[rowOffset] = rawD - SecondarySign * (r1 - r2);
                    if (jac is not null)
                    {
                        double gx = dx / d;
                        double gy = dy / d;
                        AddGrad(jac, rowOffset, mapVar(P2.VarX), gx);
                        AddGrad(jac, rowOffset, mapVar(P2.VarY), gy);
                        AddGrad(jac, rowOffset, mapVar(P1.VarX), -gx);
                        AddGrad(jac, rowOffset, mapVar(P1.VarY), -gy);
                        AddGrad(jac, rowOffset, mapVar(R1.VarR), -SecondarySign);
                        AddGrad(jac, rowOffset, mapVar(R2.VarR), SecondarySign);
                    }
                }
                break;
            }

            case ResidualOpKind.EqualLine:
            {
                var (ax, ay) = P1!.Get(x);
                var (bx, by) = P2!.Get(x);
                var (cx, cy) = P3!.Get(x);
                var (dx, dy) = P4!.Get(x);

                double ux = bx - ax;
                double uy = by - ay;
                double rawL1 = Math.Sqrt(ux * ux + uy * uy);
                double l1 = Math.Max(rawL1, LenClamp);

                double vx = dx - cx;
                double vy = dy - cy;
                double rawL2 = Math.Sqrt(vx * vx + vy * vy);
                double l2 = Math.Max(rawL2, LenClamp);

                f[rowOffset] = rawL1 - rawL2;
                if (jac is not null)
                {
                    double gux = ux / l1;
                    double guy = uy / l1;
                    double gvx = vx / l2;
                    double gvy = vy / l2;

                    AddGrad(jac, rowOffset, mapVar(P2.VarX), gux);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), guy);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -gux);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -guy);

                    AddGrad(jac, rowOffset, mapVar(P4.VarX), -gvx);
                    AddGrad(jac, rowOffset, mapVar(P4.VarY), -gvy);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), gvx);
                    AddGrad(jac, rowOffset, mapVar(P3.VarY), gvy);
                }
                break;
            }

            case ResidualOpKind.EqualRadius:
            {
                double r1 = R1!.Get(x);
                double r2 = R2!.Get(x);
                f[rowOffset] = r1 - r2;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(R1.VarR), 1.0);
                    AddGrad(jac, rowOffset, mapVar(R2.VarR), -1.0);
                }
                break;
            }

            case ResidualOpKind.Midpoint:
            {
                var (px, py) = P1!.Get(x);
                var (ax, ay) = P2!.Get(x);
                var (bx, by) = P3!.Get(x);

                f[rowOffset] = px - 0.5 * (ax + bx);
                f[rowOffset + 1] = py - 0.5 * (ay + by);

                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), -0.5);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), -0.5);

                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarY), 1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P2.VarY), -0.5);
                    AddGrad(jac, rowOffset + 1, mapVar(P3.VarY), -0.5);
                }
                break;
            }

            case ResidualOpKind.SymmetricLine:
            {
                // P1, P2 symmetric about Line(P3, P4)
                var (x1, y1) = P1!.Get(x);
                var (x2, y2) = P2!.Get(x);
                var (ax, ay) = P3!.Get(x);
                var (bx, by) = P4!.Get(x);

                double mx = 0.5 * (x1 + x2);
                double my = 0.5 * (y1 + y2);

                double ux = bx - ax;
                double uy = by - ay;
                double lenSq = ux * ux + uy * uy;
                double rawLen = Math.Sqrt(lenSq);
                double len = Math.Max(rawLen, LenClamp);

                // Row 0: PointOnLine(M, Line(A, B))
                double cross = (mx - ax) * uy - (my - ay) * ux;
                double pol = cross / len;
                f[rowOffset] = pol;

                // Row 1: (P2 - P1) . u_hat = 0
                double dx = x2 - x1;
                double dy = y2 - y1;
                double proj = (dx * ux + dy * uy) / len;
                f[rowOffset + 1] = proj;

                if (jac is not null)
                {
                    // Row 0 derivatives
                    double dMx = uy / len;
                    double dMy = -ux / len;
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), 0.5 * dMx);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), 0.5 * dMy);
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), 0.5 * dMx);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), 0.5 * dMy);

                    double dCrossAx = my - by;
                    double dCrossAy = bx - mx;
                    double dCrossBx = ay - my;
                    double dCrossBy = mx - ax;

                    if (rawLen >= LenClamp)
                    {
                        double sdTerm = pol / lenSq;
                        AddGrad(jac, rowOffset, mapVar(P3.VarX), dCrossAx / len + sdTerm * ux);
                        AddGrad(jac, rowOffset, mapVar(P3.VarY), dCrossAy / len + sdTerm * uy);
                        AddGrad(jac, rowOffset, mapVar(P4.VarX), dCrossBx / len - sdTerm * ux);
                        AddGrad(jac, rowOffset, mapVar(P4.VarY), dCrossBy / len - sdTerm * uy);
                    }
                    else
                    {
                        AddGrad(jac, rowOffset, mapVar(P3.VarX), dCrossAx / len);
                        AddGrad(jac, rowOffset, mapVar(P3.VarY), dCrossAy / len);
                        AddGrad(jac, rowOffset, mapVar(P4.VarX), dCrossBx / len);
                        AddGrad(jac, rowOffset, mapVar(P4.VarY), dCrossBy / len);
                    }

                    // Row 1 derivatives
                    double uhx = ux / len;
                    double uhy = uy / len;
                    AddGrad(jac, rowOffset + 1, mapVar(P2.VarX), uhx);
                    AddGrad(jac, rowOffset + 1, mapVar(P2.VarY), uhy);
                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarX), -uhx);
                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarY), -uhy);

                    double gux = (dx - proj * uhx) / len;
                    double guy = (dy - proj * uhy) / len;
                    AddGrad(jac, rowOffset + 1, mapVar(P4.VarX), gux);
                    AddGrad(jac, rowOffset + 1, mapVar(P4.VarY), guy);
                    AddGrad(jac, rowOffset + 1, mapVar(P3.VarX), -gux);
                    AddGrad(jac, rowOffset + 1, mapVar(P3.VarY), -guy);
                }
                break;
            }

            case ResidualOpKind.SymmetricPoint:
            {
                // P1, P2 symmetric about center P3
                var (x1, y1) = P1!.Get(x);
                var (x2, y2) = P2!.Get(x);
                var (xc, yc) = P3!.Get(x);

                f[rowOffset] = x1 + x2 - 2.0 * xc;
                f[rowOffset + 1] = y1 + y2 - 2.0 * yc;

                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), 1.0);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), -2.0);

                    AddGrad(jac, rowOffset + 1, mapVar(P1.VarY), 1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P2.VarY), 1.0);
                    AddGrad(jac, rowOffset + 1, mapVar(P3.VarY), -2.0);
                }
                break;
            }

            case ResidualOpKind.DistancePointPoint:
            {
                var (x1, y1) = P1!.Get(x);
                var (x2, y2) = P2!.Get(x);
                double dx = x2 - x1;
                double dy = y2 - y1;
                double rawD = Math.Sqrt(dx * dx + dy * dy);
                double d = Math.Max(rawD, LenClamp);
                f[rowOffset] = rawD - Target;

                if (jac is not null)
                {
                    double gx = dx / d;
                    double gy = dy / d;
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), gx);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), gy);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -gx);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -gy);
                }
                break;
            }

            case ResidualOpKind.HorizontalDistance:
            {
                var (x1, _) = P1!.Get(x);
                var (x2, _) = P2!.Get(x);
                f[rowOffset] = Sign * (x2 - x1) - Target;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P2.VarX), Sign);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -Sign);
                }
                break;
            }

            case ResidualOpKind.VerticalDistance:
            {
                var (_, y1) = P1!.Get(x);
                var (_, y2) = P2!.Get(x);
                f[rowOffset] = Sign * (y2 - y1) - Target;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), Sign);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -Sign);
                }
                break;
            }

            case ResidualOpKind.Angle:
            {
                var (ax, ay) = P1!.Get(x);
                var (bx, by) = P2!.Get(x);
                var (cx, cy) = P3!.Get(x);
                var (dx, dy) = P4!.Get(x);

                double u1x = bx - ax;
                double u1y = by - ay;
                double l1Sq = Math.Max(u1x * u1x + u1y * u1y, LenClamp * LenClamp);

                double u2x = dx - cx;
                double u2y = dy - cy;
                double l2Sq = Math.Max(u2x * u2x + u2y * u2y, LenClamp * LenClamp);

                double cross = u1x * u2y - u1y * u2x;
                double dot = u1x * u2x + u1y * u2y;
                double phi = Math.Atan2(cross, dot);
                f[rowOffset] = UnitConverter.WrapAngleMinusPiToPi(phi - Target);

                if (jac is not null)
                {
                    // d(phi)/d(u1) = (u1y, -u1x)/l1Sq ; d(phi)/d(u2) = (-u2y, u2x)/l2Sq
                    double g1x = u1y / l1Sq;
                    double g1y = -u1x / l1Sq;
                    double g2x = -u2y / l2Sq;
                    double g2y = u2x / l2Sq;

                    AddGrad(jac, rowOffset, mapVar(P2.VarX), g1x);
                    AddGrad(jac, rowOffset, mapVar(P2.VarY), g1y);
                    AddGrad(jac, rowOffset, mapVar(P1.VarX), -g1x);
                    AddGrad(jac, rowOffset, mapVar(P1.VarY), -g1y);

                    AddGrad(jac, rowOffset, mapVar(P4.VarX), g2x);
                    AddGrad(jac, rowOffset, mapVar(P4.VarY), g2y);
                    AddGrad(jac, rowOffset, mapVar(P3.VarX), -g2x);
                    AddGrad(jac, rowOffset, mapVar(P3.VarY), -g2y);
                }
                break;
            }

            case ResidualOpKind.Radius:
            {
                double r = R1!.Get(x);
                f[rowOffset] = r - Target;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(R1.VarR), 1.0);
                }
                break;
            }

            case ResidualOpKind.Diameter:
            {
                double r = R1!.Get(x);
                f[rowOffset] = 2.0 * r - Target;
                if (jac is not null)
                {
                    AddGrad(jac, rowOffset, mapVar(R1.VarR), 2.0);
                }
                break;
            }
        }
    }

    private static void EvalPointLineSignedDist(
        double[] x,
        double[] f,
        double[,]? jac,
        int rowOffset,
        Func<int, int> mapVar,
        PointRef pRef,
        PointRef aRef,
        PointRef bRef,
        int sign,
        double target)
    {
        const double LenClamp = 1e-12;
        var (px, py) = pRef.Get(x);
        var (ax, ay) = aRef.Get(x);
        var (bx, by) = bRef.Get(x);

        double dx = bx - ax;
        double dy = by - ay;
        double lenSq = dx * dx + dy * dy;
        double rawLen = Math.Sqrt(lenSq);
        double len = Math.Max(rawLen, LenClamp);

        double cross = (px - ax) * dy - (py - ay) * dx;
        double signedDist = cross / len;
        f[rowOffset] = sign * signedDist - target;

        if (jac is not null)
        {
            double sOverL = sign / len;
            AddGrad(jac, rowOffset, mapVar(pRef.VarX), sOverL * dy);
            AddGrad(jac, rowOffset, mapVar(pRef.VarY), -sOverL * dx);

            double dCrossAx = py - by;
            double dCrossAy = bx - px;
            double dCrossBx = ay - py;
            double dCrossBy = px - ax;

            if (rawLen >= LenClamp)
            {
                double sdTerm = sign * signedDist / lenSq;
                AddGrad(jac, rowOffset, mapVar(aRef.VarX), sOverL * dCrossAx + sdTerm * dx);
                AddGrad(jac, rowOffset, mapVar(aRef.VarY), sOverL * dCrossAy + sdTerm * dy);
                AddGrad(jac, rowOffset, mapVar(bRef.VarX), sOverL * dCrossBx - sdTerm * dx);
                AddGrad(jac, rowOffset, mapVar(bRef.VarY), sOverL * dCrossBy - sdTerm * dy);
            }
            else
            {
                AddGrad(jac, rowOffset, mapVar(aRef.VarX), sOverL * dCrossAx);
                AddGrad(jac, rowOffset, mapVar(aRef.VarY), sOverL * dCrossAy);
                AddGrad(jac, rowOffset, mapVar(bRef.VarX), sOverL * dCrossBx);
                AddGrad(jac, rowOffset, mapVar(bRef.VarY), sOverL * dCrossBy);
            }
        }
    }

    private static void AddGrad(double[,] jac, int row, int col, double value)
    {
        if (col >= 0)
        {
            jac[row, col] += value;
        }
    }
}
