using System.Diagnostics;
using ParaDraft.Core;
using ParaDraft.Solver;
using Shouldly;
using Xunit;
using Xunit.Abstractions;

namespace ParaDraft.Solver.Tests;

public class ConstraintSolverGoldenTests(ITestOutputHelper output)
{
    private readonly ConstraintSolver _solver = new();

    [Fact]
    public void FiniteDifferenceJacobian_All19ConstraintKinds_MatchAnalyticJacobianWithin1e6()
    {
        // Build a rich unfixed system containing every constraint kind and variant
        var p1 = new SolverPoint(Guid.NewGuid(), 1.2, 2.3);
        var p2 = new SolverPoint(Guid.NewGuid(), 11.5, 4.7);
        var p3 = new SolverPoint(Guid.NewGuid(), 3.1, 14.2);
        var p4 = new SolverPoint(Guid.NewGuid(), 16.4, 17.8);
        var p5 = new SolverPoint(Guid.NewGuid(), 7.4, 9.1);
        var p6 = new SolverPoint(Guid.NewGuid(), -4.5, 6.2);
        var p7 = new SolverPoint(Guid.NewGuid(), 9.3, -2.7);
        var pC1 = new SolverPoint(Guid.NewGuid(), 20.5, 10.2);
        var pC2 = new SolverPoint(Guid.NewGuid(), 35.1, 15.8);
        var pArcC = new SolverPoint(Guid.NewGuid(), -10.0, -5.0);
        var pArcS = new SolverPoint(Guid.NewGuid(), -2.0, -4.0);
        var pArcE = new SolverPoint(Guid.NewGuid(), -11.0, 3.5);

        var l1 = new SolverLine(Guid.NewGuid(), p1.Id, p2.Id);
        var l2 = new SolverLine(Guid.NewGuid(), p3.Id, p4.Id);
        var l3 = new SolverLine(Guid.NewGuid(), p5.Id, p6.Id);

        var c1 = new SolverCircle(Guid.NewGuid(), pC1.Id, 6.5);
        var c2 = new SolverCircle(Guid.NewGuid(), pC2.Id, 11.2);
        var arc = new SolverArc(Guid.NewGuid(), pArcC.Id, pArcS.Id, pArcE.Id, 8.2, true);

        var constraints = new List<SolverConstraint>
        {
            new(Guid.NewGuid(), SolverConstraintKind.PointOnLine, [p5.Id, l1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.PointOnCircle, [p7.Id, c1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [l1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [p3.Id, p5.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [l2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [p6.Id, p7.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Parallel, [l1.Id, l3.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l1.Id, l2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Tangent, [l1.Id, c1.Id], Sign: 1),
            new(Guid.NewGuid(), SolverConstraintKind.Tangent, [c1.Id, c2.Id], Sign: 1),  // External
            new(Guid.NewGuid(), SolverConstraintKind.Tangent, [c2.Id, arc.Id], Sign: -1), // Internal
            new(Guid.NewGuid(), SolverConstraintKind.Equal, [l1.Id, l2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Equal, [c1.Id, c2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Midpoint, [p5.Id, l1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Symmetric, [p6.Id, p7.Id, l1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Symmetric, [p3.Id, p4.Id, p5.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [p1.Id, p2.Id], TargetValue: 12.0),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [p6.Id, l2.Id], TargetValue: 4.5, Sign: 1),
            new(Guid.NewGuid(), SolverConstraintKind.HorizontalDistance, [p1.Id, p4.Id], TargetValue: 15.0),
            new(Guid.NewGuid(), SolverConstraintKind.VerticalDistance, [p2.Id, p3.Id], TargetValue: 9.0),
            new(Guid.NewGuid(), SolverConstraintKind.Angle, [l1.Id, l3.Id], TargetValue: 0.7),
            new(Guid.NewGuid(), SolverConstraintKind.Radius, [c1.Id], TargetValue: 7.0),
            new(Guid.NewGuid(), SolverConstraintKind.Diameter, [c2.Id], TargetValue: 22.0)
        };

        var system = new SolverSystem(
            [p1, p2, p3, p4, p5, p6, p7, pC1, pC2, pArcC, pArcS, pArcE],
            [l1, l2, l3],
            [c1, c2],
            [arc],
            constraints
        );

        var (_, analyticJ, baseX) = ConstraintSolver.EvaluateSystemJacobian(system);
        int rows = analyticJ.GetLength(0);
        int cols = analyticJ.GetLength(1);
        const double h = 1e-7;

        double maxDiff = 0.0;
        for (int col = 0; col < cols; col++)
        {
            double orig = baseX[col];
            double[] fPlus = EvalAtPerturbed(system, col, orig + h);
            double[] fMinus = EvalAtPerturbed(system, col, orig - h);

            for (int row = 0; row < rows; row++)
            {
                double fd = (fPlus[row] - fMinus[row]) / (2.0 * h);
                double diff = Math.Abs(analyticJ[row, col] - fd);
                if (diff > maxDiff)
                {
                    maxDiff = diff;
                }
                diff.ShouldBeLessThan(1e-6, $"Row {row}, Col {col}: analytic={analyticJ[row, col]}, fd={fd}");
            }
        }

        output.WriteLine($"Max Jacobian finite-difference error across {rows} rows x {cols} cols: {maxDiff:E3}");
    }

    private static double[] EvalAtPerturbed(SolverSystem system, int varIdx, double newVal)
    {
        // Map varIdx back: 12 points (24 coords) + 2 circles + 1 arc = 27 vars
        var pts = system.Points.ToArray();
        var circles = system.Circles.ToArray();
        var arcs = system.Arcs.ToArray();

        int ptCoordCount = pts.Length * 2;
        if (varIdx < ptCoordCount)
        {
            int pIdx = varIdx / 2;
            bool isY = (varIdx % 2) == 1;
            pts[pIdx] = isY ? pts[pIdx] with { Y = newVal } : pts[pIdx] with { X = newVal };
        }
        else if (varIdx < ptCoordCount + circles.Length)
        {
            int cIdx = varIdx - ptCoordCount;
            circles[cIdx] = circles[cIdx] with { Radius = newVal };
        }
        else
        {
            int aIdx = varIdx - ptCoordCount - circles.Length;
            arcs[aIdx] = arcs[aIdx] with { Radius = newVal };
        }

        var perturbed = system with { Points = pts, Circles = circles, Arcs = arcs };
        return ConstraintSolver.EvaluateSystemJacobian(perturbed).Residuals;
    }

    [Fact]
    public void FourBarCrankRockerLinkage_360DegreeDragSweep_MaintainsSub1e10Residuals()
    {
        // Grashof crank-rocker: ground=100, crank=30, coupler=90, rocker=70
        var pGroundA = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var pGroundB = new SolverPoint(Guid.NewGuid(), 100, 0, IsFixed: true);
        var pCrankTip = new SolverPoint(Guid.NewGuid(), 30, 0);
        var pRockerTip = new SolverPoint(Guid.NewGuid(), 75, 65);

        var constraints = new List<SolverConstraint>
        {
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [pGroundA.Id, pCrankTip.Id], TargetValue: 30.0),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [pCrankTip.Id, pRockerTip.Id], TargetValue: 90.0),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [pGroundB.Id, pRockerTip.Id], TargetValue: 70.0)
        };

        var currentPoints = new List<SolverPoint> { pGroundA, pGroundB, pCrankTip, pRockerTip };

        // Sweep full 360 degrees in 15-degree increments
        for (int deg = 0; deg <= 360; deg += 15)
        {
            double rad = UnitConverter.DegreesToRadians(deg);
            double tx = 30.0 * Math.Cos(rad);
            double ty = 30.0 * Math.Sin(rad);

            var sys = new SolverSystem(currentPoints, [], [], [], constraints);
            var result = _solver.Solve(sys, new SolveOptions(
                DragTarget: new DragTarget(pCrankTip.Id, tx, ty, Weight: 1e-3)));

            result.MaxResidual.ShouldBeLessThan(1e-10, $"Failed at angle {deg} deg");
            result.DegreesOfFreedom.ShouldBe(1);

            var solvedCrank = result.SolvedPoints[pCrankTip.Id];
            var solvedRocker = result.SolvedPoints[pRockerTip.Id];
            Math.Sqrt(solvedCrank.X * solvedCrank.X + solvedCrank.Y * solvedCrank.Y).ShouldBe(30.0, 1e-9);
            Math.Sqrt((solvedRocker.X - solvedCrank.X) * (solvedRocker.X - solvedCrank.X) + (solvedRocker.Y - solvedCrank.Y) * (solvedRocker.Y - solvedCrank.Y)).ShouldBe(90.0, 1e-9);
            Math.Sqrt((solvedRocker.X - 100.0) * (solvedRocker.X - 100.0) + solvedRocker.Y * solvedRocker.Y).ShouldBe(70.0, 1e-9);

            // Feed solved positions into next step (continuation)
            currentPoints = currentPoints.Select(p =>
            {
                var sp = result.SolvedPoints[p.Id];
                return p with { X = sp.X, Y = sp.Y };
            }).ToList();
        }
    }

    [Fact]
    public void TangentChainAndSymmetricSlottedBracket_SolvesToZeroDof()
    {
        // Symmetric bracket centered on origin with two tangent rounded ends (slot):
        // Centerline along X: left arc center C1=(-25,0), right arc center C2=(25,0), radius=10
        // Top line T1->T2 tangent to both arcs, Bottom line B2->B1 tangent to both arcs
        var pOrigin = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var pC1 = new SolverPoint(Guid.NewGuid(), -20, 1);
        var pC2 = new SolverPoint(Guid.NewGuid(), 22, -2);
        var pT1 = new SolverPoint(Guid.NewGuid(), -20, 11);
        var pT2 = new SolverPoint(Guid.NewGuid(), 22, 12);
        var pB1 = new SolverPoint(Guid.NewGuid(), -20, -11);
        var pB2 = new SolverPoint(Guid.NewGuid(), 22, -12);

        var lTop = new SolverLine(Guid.NewGuid(), pT1.Id, pT2.Id);
        var lBot = new SolverLine(Guid.NewGuid(), pB2.Id, pB1.Id);
        var arcRight = new SolverArc(Guid.NewGuid(), pC2.Id, pB2.Id, pT2.Id, 10.0, IsCounterClockwise: true);
        var arcLeft = new SolverArc(Guid.NewGuid(), pC1.Id, pT1.Id, pB1.Id, 10.0, IsCounterClockwise: true);

        var slotConstraints = new List<SolverConstraint>
        {
            new(Guid.NewGuid(), SolverConstraintKind.Symmetric, [pC1.Id, pC2.Id, pOrigin.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [pC1.Id, pC2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [pC1.Id, pC2.Id], TargetValue: 50.0),
            new(Guid.NewGuid(), SolverConstraintKind.Radius, [arcRight.Id], TargetValue: 10.0),
            new(Guid.NewGuid(), SolverConstraintKind.Equal, [arcLeft.Id, arcRight.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pC1.Id, pT1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pC2.Id, pT2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pC1.Id, pB1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pC2.Id, pB2.Id])
        };

        var system = new SolverSystem(
            [pOrigin, pC1, pC2, pT1, pT2, pB1, pB2],
            [lTop, lBot],
            [],
            [arcRight, arcLeft],
            slotConstraints
        );

        var result = _solver.Solve(system, new SolveOptions());
        result.Status.ShouldBe(SolveStatus.FullyConstrained);
        result.DegreesOfFreedom.ShouldBe(0);
        result.MaxResidual.ShouldBeLessThan(1e-10);
        foreach (var state in result.EntityStates.Values)
        {
            state.ShouldBe(EntityConstraintState.FullyConstrained);
        }

        result.SolvedPoints[pT1.Id].X.ShouldBe(-25.0, 1e-9);
        result.SolvedPoints[pT1.Id].Y.ShouldBe(10.0, 1e-9);
        result.SolvedPoints[pB2.Id].X.ShouldBe(25.0, 1e-9);
        result.SolvedPoints[pB2.Id].Y.ShouldBe(-10.0, 1e-9);
    }

    [Fact]
    public void RedundantRectangle_ReportsOverConstrainedRedundantWithZeroDof()
    {
        var p0 = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var p1 = new SolverPoint(Guid.NewGuid(), 75, 2);
        var p2 = new SolverPoint(Guid.NewGuid(), 78, 42);
        var p3 = new SolverPoint(Guid.NewGuid(), -3, 39);

        var l0 = new SolverLine(Guid.NewGuid(), p0.Id, p1.Id);
        var l1 = new SolverLine(Guid.NewGuid(), p1.Id, p2.Id);
        var l2 = new SolverLine(Guid.NewGuid(), p2.Id, p3.Id);
        var l3 = new SolverLine(Guid.NewGuid(), p3.Id, p0.Id);

        // 4 Perpendicular constraints (4th is redundant!) + Horizontal + Width + Height
        var constraints = new List<SolverConstraint>
        {
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [l0.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l0.Id, l1.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l1.Id, l2.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l2.Id, l3.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l3.Id, l0.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [p0.Id, p1.Id], TargetValue: 80.0),
            new(Guid.NewGuid(), SolverConstraintKind.Distance, [p1.Id, p2.Id], TargetValue: 40.0)
        };

        var sys = new SolverSystem([p0, p1, p2, p3], [l0, l1, l2, l3], [], [], constraints);
        var result = _solver.Solve(sys, new SolveOptions());

        result.Status.ShouldBe(SolveStatus.OverConstrainedRedundant);
        result.DegreesOfFreedom.ShouldBe(0);
        result.MaxResidual.ShouldBeLessThan(1e-10);
        result.RedundantConstraintIds.Count.ShouldBe(1);
    }

    [Fact]
    public void ConflictingTriangleLengths_30_40_90_IsolatesConflictingConstraints()
    {
        var p0 = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var p1 = new SolverPoint(Guid.NewGuid(), 30, 0);
        var p2 = new SolverPoint(Guid.NewGuid(), 15, 25);

        var cHoriz = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Horizontal, [p0.Id, p1.Id]);
        var c30 = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p0.Id, p1.Id], TargetValue: 30.0);
        var c40 = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p1.Id, p2.Id], TargetValue: 40.0);
        var c90 = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p2.Id, p0.Id], TargetValue: 90.0);

        var sys = new SolverSystem([p0, p1, p2], [], [], [], [cHoriz, c30, c40, c90]);
        var result = _solver.Solve(sys, new SolveOptions());

        result.Status.ShouldBe(SolveStatus.Conflicting);
        result.ConflictingConstraintIds.ShouldContain(c30.Id);
        result.ConflictingConstraintIds.ShouldContain(c40.Id);
        result.ConflictingConstraintIds.ShouldContain(c90.Id);
        result.ConflictingConstraintIds.ShouldNotContain(cHoriz.Id);
    }

    [Fact]
    public void DrivenDimension_RightTriangle_ComputesExactHypotenuse50Mm()
    {
        var p0 = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var p1 = new SolverPoint(Guid.NewGuid(), 25, 2);
        var p2 = new SolverPoint(Guid.NewGuid(), 3, 35);

        var hypId = Guid.NewGuid();
        var sys = new SolverSystem(
            [p0, p1, p2],
            [],
            [],
            [],
            [
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Horizontal, [p0.Id, p1.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Vertical, [p0.Id, p2.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p0.Id, p1.Id], TargetValue: 30.0),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p0.Id, p2.Id], TargetValue: 40.0),
                new SolverConstraint(hypId, SolverConstraintKind.Distance, [p1.Id, p2.Id], TargetValue: 0.0, IsDriving: false)
            ]);

        var result = _solver.Solve(sys, new SolveOptions());
        result.Status.ShouldBe(SolveStatus.FullyConstrained);
        result.DegreesOfFreedom.ShouldBe(0);
        result.DrivenDimensionValues[hypId].ShouldBe(50.0, 1e-9);
    }

    [Fact]
    public void PerformanceBenchmark_200ConstraintsAcrossComponents_SolvesQuickly()
    {
        // Build 25 independent 8-constraint constrained rectangles (200 constraints total)
        var points = new List<SolverPoint>();
        var lines = new List<SolverLine>();
        var constraints = new List<SolverConstraint>();

        for (int i = 0; i < 25; i++)
        {
            double ox = i * 100.0;
            var p0 = new SolverPoint(Guid.NewGuid(), ox, 0, IsFixed: true);
            var p1 = new SolverPoint(Guid.NewGuid(), ox + 48, 2);
            var p2 = new SolverPoint(Guid.NewGuid(), ox + 52, 28);
            var p3 = new SolverPoint(Guid.NewGuid(), ox - 2, 31);
            var l0 = new SolverLine(Guid.NewGuid(), p0.Id, p1.Id);
            var l1 = new SolverLine(Guid.NewGuid(), p1.Id, p2.Id);
            var l2 = new SolverLine(Guid.NewGuid(), p2.Id, p3.Id);
            var l3 = new SolverLine(Guid.NewGuid(), p3.Id, p0.Id);

            points.AddRange([p0, p1, p2, p3]);
            lines.AddRange([l0, l1, l2, l3]);
            constraints.AddRange([
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Horizontal, [l0.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Vertical, [l1.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Horizontal, [l2.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Vertical, [l3.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p0.Id, p1.Id], TargetValue: 50.0),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Distance, [p1.Id, p2.Id], TargetValue: 30.0),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Parallel, [l0.Id, l2.Id]),
                new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Perpendicular, [l0.Id, l1.Id])
            ]);
        }

        var sys = new SolverSystem(points, lines, [], [], constraints);

        // Warmup JIT
        _solver.Solve(sys, new SolveOptions());

        var sw = Stopwatch.StartNew();
        var result = _solver.Solve(sys, new SolveOptions());
        sw.Stop();

        output.WriteLine($"200-constraint solve + diagnostics elapsed: {sw.Elapsed.TotalMilliseconds:F2} ms");
        result.MaxResidual.ShouldBeLessThan(1e-10);
        result.DegreesOfFreedom.ShouldBe(0);
        sw.Elapsed.TotalMilliseconds.ShouldBeLessThan(50.0);
    }

    [Fact]
    public void LineCircleArcTangentChain_WithConcentricCoincidentFix_SolvesToZeroDof()
    {
        // Base circle centered at (0,0) via Fix constraint, concentric inner circle,
        // externally tangent arc centered on +X at (35,0) with r=15,
        // and horizontal line tangent to outer circle with Coincident witness endpoint.
        var pC0 = new SolverPoint(Guid.NewGuid(), 1.0, -1.0);
        var pCInner = new SolverPoint(Guid.NewGuid(), 3.0, 2.0);
        var pCArc = new SolverPoint(Guid.NewGuid(), 33.0, 1.5);
        var pArcStart = new SolverPoint(Guid.NewGuid(), 35.0, 14.0);
        var pArcEnd = new SolverPoint(Guid.NewGuid(), 49.0, 0.5);
        var pLineA = new SolverPoint(Guid.NewGuid(), 1.0, 21.0);
        var pLineB = new SolverPoint(Guid.NewGuid(), 34.0, 21.0);
        var pWitness = new SolverPoint(Guid.NewGuid(), 30.0, 19.0);

        var cOuter = new SolverCircle(Guid.NewGuid(), pC0.Id, 18.0);
        var cInner = new SolverCircle(Guid.NewGuid(), pCInner.Id, 9.0);
        var arc = new SolverArc(Guid.NewGuid(), pCArc.Id, pArcStart.Id, pArcEnd.Id, 14.0, IsCounterClockwise: false);
        var line = new SolverLine(Guid.NewGuid(), pLineA.Id, pLineB.Id);

        var constraints = new List<SolverConstraint>
        {
            new(Guid.NewGuid(), SolverConstraintKind.Fix, [pC0.Id], FixX: 0.0, FixY: 0.0),
            new(Guid.NewGuid(), SolverConstraintKind.Concentric, [cOuter.Id, cInner.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Radius, [cOuter.Id], TargetValue: 20.0),
            new(Guid.NewGuid(), SolverConstraintKind.Radius, [cInner.Id], TargetValue: 10.0),

            // Arc externally tangent to outer circle on +X axis -> center at (35, 0)
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [pC0.Id, pCArc.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Tangent, [cOuter.Id, arc.Id], Sign: 1),
            new(Guid.NewGuid(), SolverConstraintKind.Radius, [arc.Id], TargetValue: 15.0),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pCArc.Id, pArcStart.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [pCArc.Id, pArcEnd.Id]),

            // Horizontal line tangent to outer circle at y=20, spanning x=0..35, with Coincident witness
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pC0.Id, pLineA.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Horizontal, [line.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Tangent, [line.Id, cOuter.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Vertical, [pCArc.Id, pLineB.Id]),
            new(Guid.NewGuid(), SolverConstraintKind.Coincident, [pLineB.Id, pWitness.Id])
        };

        var sys = new SolverSystem(
            [pC0, pCInner, pCArc, pArcStart, pArcEnd, pLineA, pLineB, pWitness],
            [line],
            [cOuter, cInner],
            [arc],
            constraints);

        var result = _solver.Solve(sys, new SolveOptions());
        result.Status.ShouldBe(SolveStatus.FullyConstrained);
        result.DegreesOfFreedom.ShouldBe(0);
        result.MaxResidual.ShouldBeLessThan(1e-10);
        result.SolvedPoints[pCInner.Id].X.ShouldBe(0.0, 1e-9);
        result.SolvedPoints[pCInner.Id].Y.ShouldBe(0.0, 1e-9);
        result.SolvedPoints[pCArc.Id].X.ShouldBe(35.0, 1e-9);
        result.SolvedPoints[pCArc.Id].Y.ShouldBe(0.0, 1e-9);
        result.SolvedPoints[pWitness.Id].X.ShouldBe(35.0, 1e-9);
        result.SolvedPoints[pWitness.Id].Y.ShouldBe(20.0, 1e-9);
    }

    [Fact]
    public void Coincident_BetweenDistinctFixedPoints_ReportsConflicting_AndDuplicateReportsRedundant()
    {
        var p0 = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var p1 = new SolverPoint(Guid.NewGuid(), 10, 0, IsFixed: true);
        var cConflict = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Coincident, [p0.Id, p1.Id]);

        var conflictRes = _solver.Solve(new SolverSystem([p0, p1], [], [], [], [cConflict]), new SolveOptions());
        conflictRes.Status.ShouldBe(SolveStatus.Conflicting);
        conflictRes.ConflictingConstraintIds.ShouldContain(cConflict.Id);

        var pA = new SolverPoint(Guid.NewGuid(), 0, 0, IsFixed: true);
        var pB = new SolverPoint(Guid.NewGuid(), 0, 0);
        var c1 = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Coincident, [pA.Id, pB.Id]);
        var c2 = new SolverConstraint(Guid.NewGuid(), SolverConstraintKind.Coincident, [pA.Id, pB.Id]);

        var dupRes = _solver.Solve(new SolverSystem([pA, pB], [], [], [], [c1, c2]), new SolveOptions());
        dupRes.Status.ShouldBe(SolveStatus.OverConstrainedRedundant);
        dupRes.DegreesOfFreedom.ShouldBe(0);
        dupRes.RedundantConstraintIds.ShouldContain(c2.Id);
    }
}
