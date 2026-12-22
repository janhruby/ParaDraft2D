using ParaDraft.Core;

namespace ParaDraft.Solver;

internal sealed class CompiledSystem
{
    public required Dictionary<Guid, int> PointIndexById { get; init; }
    public required UnionFind PointUf { get; init; }
    public required bool[] PointClassFixed { get; init; }
    public required (double X, double Y)[] PointClassFixedPos { get; init; }
    public required int[] PointClassVarX { get; init; }
    public required int[] PointClassVarY { get; init; }
    public required Dictionary<Guid, int> RadiusVarByCurveId { get; init; }
    public required double[] GlobalX { get; init; }
    public required bool[] IsRadiusVar { get; init; }
    public required List<ResidualEquation> ZeroVarEquations { get; init; }
    public required List<ResidualEquation> VariableEquations { get; init; }
    public required List<Guid> CollapsedRedundantIds { get; init; }
}

internal static class ConstraintSystemCompiler
{
    internal static ResidualEquation LocalizeEquation(ResidualEquation eq, Dictionary<int, int> map)
    {
        return new ResidualEquation
        {
            ConstraintId = eq.ConstraintId,
            Op = eq.Op,
            RowCount = eq.RowCount,
            IsStructural = eq.IsStructural,
            P1 = MapPt(eq.P1, map),
            P2 = MapPt(eq.P2, map),
            P3 = MapPt(eq.P3, map),
            P4 = MapPt(eq.P4, map),
            R1 = MapRad(eq.R1, map),
            R2 = MapRad(eq.R2, map),
            Target = eq.Target,
            Target2 = eq.Target2,
            Sign = eq.Sign,
            SecondarySign = eq.SecondarySign
        };

        static PointRef? MapPt(PointRef? p, Dictionary<int, int> m) => p is null
            ? null
            : new PointRef(
                p.VarX >= 0 ? m[p.VarX] : -1,
                p.VarY >= 0 ? m[p.VarY] : -1,
                p.FixedX,
                p.FixedY);

        static RadiusRef? MapRad(RadiusRef? r, Dictionary<int, int> m) => r is null
            ? null
            : new RadiusRef(r.VarR >= 0 ? m[r.VarR] : -1, r.FixedR);
    }

    internal static CompiledSystem Compile(SolverSystem system)
    {
        int ptCount = system.Points.Count;
        var pointIndexById = new Dictionary<Guid, int>(ptCount);
        for (int i = 0; i < ptCount; i++)
        {
            pointIndexById[system.Points[i].Id] = i;
        }

        var linesById = system.Lines.ToDictionary(l => l.Id);
        var circlesById = system.Circles.ToDictionary(c => c.Id);
        var arcsById = system.Arcs.ToDictionary(a => a.Id);

        var pointUf = new UnionFind(Math.Max(1, ptCount));
        var fixedTargetByPoint = new Dictionary<int, (double X, double Y)>();
        for (int i = 0; i < ptCount; i++)
        {
            if (system.Points[i].IsFixed)
            {
                fixedTargetByPoint[i] = (system.Points[i].X, system.Points[i].Y);
            }
        }

        var zeroVarEquations = new List<ResidualEquation>();
        var variableEquations = new List<ResidualEquation>();
        var collapsedRedundant = new List<Guid>();
        var deferredFixMismatches = new List<(Guid ConstraintId, int PtIdx, double Tx, double Ty)>();

        // Pass 1: Process Fix constraints
        foreach (SolverConstraint c in system.Constraints)
        {
            if (c.Kind != SolverConstraintKind.Fix || c.EntityIds.Count < 1)
            {
                continue;
            }
            if (!pointIndexById.TryGetValue(c.EntityIds[0], out int ptIdx))
            {
                continue;
            }

            double tx = c.FixX ?? system.Points[ptIdx].X;
            double ty = c.FixY ?? system.Points[ptIdx].Y;

            if (fixedTargetByPoint.TryGetValue(ptIdx, out var existing))
            {
                if (Math.Abs(existing.X - tx) <= Tolerances.GeoEps &&
                    Math.Abs(existing.Y - ty) <= Tolerances.GeoEps)
                {
                    collapsedRedundant.Add(c.Id);
                }
                else
                {
                    deferredFixMismatches.Add((c.Id, ptIdx, tx, ty));
                }
            }
            else
            {
                fixedTargetByPoint[ptIdx] = (tx, ty);
            }
        }

        // Track fixed status per UF root
        var classFixed = new bool[Math.Max(1, ptCount)];
        var classFixedPos = new (double X, double Y)[Math.Max(1, ptCount)];
        for (int i = 0; i < ptCount; i++)
        {
            if (fixedTargetByPoint.TryGetValue(i, out var pos))
            {
                classFixed[i] = true;
                classFixedPos[i] = pos;
            }
        }

        var deferredCoincidentMismatches = new List<(Guid ConstraintId, int PtA, int PtB)>();

        // Pass 2: Union-Find collapse for Coincident and Concentric
        foreach (SolverConstraint c in system.Constraints)
        {
            if (c.Kind == SolverConstraintKind.Coincident && c.EntityIds.Count >= 2)
            {
                if (!pointIndexById.TryGetValue(c.EntityIds[0], out int a) ||
                    !pointIndexById.TryGetValue(c.EntityIds[1], out int b))
                {
                    continue;
                }
                MergePoints(c.Id, a, b);
            }
            else if (c.Kind == SolverConstraintKind.Concentric && c.EntityIds.Count >= 2)
            {
                Guid? c1 = GetCenterPointId(c.EntityIds[0], circlesById, arcsById);
                Guid? c2 = GetCenterPointId(c.EntityIds[1], circlesById, arcsById);
                if (c1 is { } id1 && c2 is { } id2 &&
                    pointIndexById.TryGetValue(id1, out int a) &&
                    pointIndexById.TryGetValue(id2, out int b))
                {
                    MergePoints(c.Id, a, b);
                }
            }
        }

        void MergePoints(Guid constraintId, int a, int b)
        {
            int ra = pointUf.Find(a);
            int rb = pointUf.Find(b);
            if (ra == rb)
            {
                collapsedRedundant.Add(constraintId);
                return;
            }

            if (classFixed[ra] && classFixed[rb])
            {
                var pa = classFixedPos[ra];
                var pb = classFixedPos[rb];
                if (Math.Abs(pa.X - pb.X) > Tolerances.GeoEps ||
                    Math.Abs(pa.Y - pb.Y) > Tolerances.GeoEps)
                {
                    deferredCoincidentMismatches.Add((constraintId, a, b));
                    return;
                }
            }

            bool isFixed = classFixed[ra] || classFixed[rb];
            var fixedPos = classFixed[ra] ? classFixedPos[ra] : classFixedPos[rb];
            pointUf.Union(ra, rb);
            int newRoot = pointUf.Find(ra);
            classFixed[newRoot] = isFixed;
            if (isFixed)
            {
                classFixedPos[newRoot] = fixedPos;
            }
        }

        // Assign free variable indices
        var xList = new List<double>();
        var isRadiusList = new List<bool>();
        var classVarX = new int[Math.Max(1, ptCount)];
        var classVarY = new int[Math.Max(1, ptCount)];
        Array.Fill(classVarX, -1);
        Array.Fill(classVarY, -1);

        for (int i = 0; i < ptCount; i++)
        {
            int root = pointUf.Find(i);
            if (root != i || classFixed[root])
            {
                continue;
            }
            classVarX[root] = xList.Count;
            xList.Add(system.Points[root].X);
            isRadiusList.Add(false);

            classVarY[root] = xList.Count;
            xList.Add(system.Points[root].Y);
            isRadiusList.Add(false);
        }

        var radiusVarByCurveId = new Dictionary<Guid, int>();
        foreach (SolverCircle circle in system.Circles)
        {
            radiusVarByCurveId[circle.Id] = xList.Count;
            xList.Add(Math.Max(circle.Radius, Tolerances.GeoEps));
            isRadiusList.Add(true);
        }
        foreach (SolverArc arc in system.Arcs)
        {
            radiusVarByCurveId[arc.Id] = xList.Count;
            xList.Add(Math.Max(arc.Radius, Tolerances.GeoEps));
            isRadiusList.Add(true);
        }

        double[] globalX = xList.ToArray();

        PointRef MakePointRef(Guid ptId)
        {
            int idx = pointIndexById[ptId];
            int root = pointUf.Find(idx);
            if (classFixed[root])
            {
                var pos = classFixedPos[root];
                return new PointRef(-1, -1, pos.X, pos.Y);
            }
            return new PointRef(classVarX[root], classVarY[root], 0.0, 0.0);
        }

        RadiusRef MakeRadiusRef(Guid curveId) =>
            new(radiusVarByCurveId[curveId], 0.0);

        void AddEquation(ResidualEquation eq)
        {
            var vars = new HashSet<int>();
            eq.CollectVariableIndices(vars);
            if (vars.Count == 0)
            {
                zeroVarEquations.Add(eq);
            }
            else
            {
                variableEquations.Add(eq);
            }
        }

        foreach (var (cid, ptIdx, tx, ty) in deferredFixMismatches)
        {
            AddEquation(new ResidualEquation
            {
                ConstraintId = cid,
                Op = ResidualOpKind.FixMismatch,
                RowCount = 2,
                IsStructural = false,
                P1 = MakePointRef(system.Points[ptIdx].Id),
                Target = tx,
                Target2 = ty
            });
        }

        foreach (var (cid, ptA, ptB) in deferredCoincidentMismatches)
        {
            AddEquation(new ResidualEquation
            {
                ConstraintId = cid,
                Op = ResidualOpKind.PointCoincidentMismatch,
                RowCount = 2,
                IsStructural = false,
                P1 = MakePointRef(system.Points[ptA].Id),
                P2 = MakePointRef(system.Points[ptB].Id)
            });
        }

        // Structural equations for every Arc
        foreach (SolverArc arc in system.Arcs)
        {
            PointRef center = MakePointRef(arc.CenterPointId);
            RadiusRef rad = MakeRadiusRef(arc.Id);
            AddEquation(new ResidualEquation
            {
                ConstraintId = null,
                Op = ResidualOpKind.PointOnCircle,
                RowCount = 1,
                IsStructural = true,
                P1 = MakePointRef(arc.StartPointId),
                P2 = center,
                R1 = rad
            });
            AddEquation(new ResidualEquation
            {
                ConstraintId = null,
                Op = ResidualOpKind.PointOnCircle,
                RowCount = 1,
                IsStructural = true,
                P1 = MakePointRef(arc.EndPointId),
                P2 = center,
                R1 = rad
            });
        }

        // User constraints
        foreach (SolverConstraint c in system.Constraints)
        {
            if (!c.IsDriving)
            {
                continue;
            }

            switch (c.Kind)
            {
                case SolverConstraintKind.Coincident:
                case SolverConstraintKind.Concentric:
                case SolverConstraintKind.Fix:
                    break;

                case SolverConstraintKind.PointOnLine:
                {
                    if (c.EntityIds.Count >= 2 &&
                        TrySplitPointAndLine(c.EntityIds[0], c.EntityIds[1], pointIndexById, linesById, out Guid ptId, out SolverLine? line))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.PointOnLine,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(ptId),
                            P2 = MakePointRef(line.StartPointId),
                            P3 = MakePointRef(line.EndPointId)
                        });
                    }
                    break;
                }

                case SolverConstraintKind.PointOnCircle:
                {
                    if (c.EntityIds.Count >= 2 &&
                        TrySplitPointAndCircleOrArc(c.EntityIds[0], c.EntityIds[1], pointIndexById, circlesById, arcsById, out Guid ptId, out Guid curveId, out Guid centerPtId))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.PointOnCircle,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(ptId),
                            P2 = MakePointRef(centerPtId),
                            R1 = MakeRadiusRef(curveId)
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Horizontal:
                {
                    if (c.EntityIds.Count == 1 && linesById.TryGetValue(c.EntityIds[0], out SolverLine? line))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Horizontal,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(line.StartPointId),
                            P2 = MakePointRef(line.EndPointId)
                        });
                    }
                    else if (c.EntityIds.Count >= 2 &&
                             pointIndexById.ContainsKey(c.EntityIds[0]) &&
                             pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Horizontal,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(c.EntityIds[0]),
                            P2 = MakePointRef(c.EntityIds[1])
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Vertical:
                {
                    if (c.EntityIds.Count == 1 && linesById.TryGetValue(c.EntityIds[0], out SolverLine? line))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Vertical,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(line.StartPointId),
                            P2 = MakePointRef(line.EndPointId)
                        });
                    }
                    else if (c.EntityIds.Count >= 2 &&
                             pointIndexById.ContainsKey(c.EntityIds[0]) &&
                             pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Vertical,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(c.EntityIds[0]),
                            P2 = MakePointRef(c.EntityIds[1])
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Parallel:
                case SolverConstraintKind.Perpendicular:
                {
                    if (c.EntityIds.Count >= 2 &&
                        linesById.TryGetValue(c.EntityIds[0], out SolverLine? l1) &&
                        linesById.TryGetValue(c.EntityIds[1], out SolverLine? l2))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = c.Kind == SolverConstraintKind.Parallel
                                ? ResidualOpKind.Parallel
                                : ResidualOpKind.Perpendicular,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(l1.StartPointId),
                            P2 = MakePointRef(l1.EndPointId),
                            P3 = MakePointRef(l2.StartPointId),
                            P4 = MakePointRef(l2.EndPointId)
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Tangent:
                {
                    if (c.EntityIds.Count >= 2)
                    {
                        bool hasL0 = linesById.TryGetValue(c.EntityIds[0], out SolverLine? line0);
                        bool hasL1 = linesById.TryGetValue(c.EntityIds[1], out SolverLine? line1);
                        if (hasL0 ^ hasL1)
                        {
                            SolverLine line = hasL0 ? line0! : line1!;
                            Guid curveId = hasL0 ? c.EntityIds[1] : c.EntityIds[0];
                            if (GetCenterPointId(curveId, circlesById, arcsById) is { } centerId)
                            {
                                PointRef oRef = MakePointRef(centerId);
                                PointRef aRef = MakePointRef(line.StartPointId);
                                PointRef bRef = MakePointRef(line.EndPointId);
                                int sign = c.Sign ?? ComputePointLineSign(oRef, aRef, bRef, globalX);

                                AddEquation(new ResidualEquation
                                {
                                    ConstraintId = c.Id,
                                    Op = ResidualOpKind.TangentLineCircle,
                                    RowCount = 1,
                                    IsStructural = false,
                                    P1 = oRef,
                                    P2 = aRef,
                                    P3 = bRef,
                                    R1 = MakeRadiusRef(curveId),
                                    Sign = sign
                                });
                            }
                        }
                        else if (GetCenterPointId(c.EntityIds[0], circlesById, arcsById) is { } c1 &&
                                 GetCenterPointId(c.EntityIds[1], circlesById, arcsById) is { } c2)
                        {
                            PointRef p1 = MakePointRef(c1);
                            PointRef p2 = MakePointRef(c2);
                            RadiusRef r1 = MakeRadiusRef(c.EntityIds[0]);
                            RadiusRef r2 = MakeRadiusRef(c.EntityIds[1]);

                            var (o1x, o1y) = p1.Get(globalX);
                            var (o2x, o2y) = p2.Get(globalX);
                            double rad1 = r1.Get(globalX);
                            double rad2 = r2.Get(globalX);
                            double ddx = o2x - o1x;
                            double ddy = o2y - o1y;
                            double dist = Math.Sqrt(ddx * ddx + ddy * ddy);

                            int modeSign = c.Sign ??
                                (Math.Abs(dist - (rad1 + rad2)) <= Math.Abs(dist - Math.Abs(rad1 - rad2)) ? 1 : -1);
                            int radSign = rad1 >= rad2 ? 1 : -1;

                            AddEquation(new ResidualEquation
                            {
                                ConstraintId = c.Id,
                                Op = ResidualOpKind.TangentCircleCircle,
                                RowCount = 1,
                                IsStructural = false,
                                P1 = p1,
                                P2 = p2,
                                R1 = r1,
                                R2 = r2,
                                Sign = modeSign,
                                SecondarySign = radSign
                            });
                        }
                    }
                    break;
                }

                case SolverConstraintKind.Equal:
                {
                    if (c.EntityIds.Count >= 2)
                    {
                        if (linesById.TryGetValue(c.EntityIds[0], out SolverLine? l1) &&
                            linesById.TryGetValue(c.EntityIds[1], out SolverLine? l2))
                        {
                            AddEquation(new ResidualEquation
                            {
                                ConstraintId = c.Id,
                                Op = ResidualOpKind.EqualLine,
                                RowCount = 1,
                                IsStructural = false,
                                P1 = MakePointRef(l1.StartPointId),
                                P2 = MakePointRef(l1.EndPointId),
                                P3 = MakePointRef(l2.StartPointId),
                                P4 = MakePointRef(l2.EndPointId)
                            });
                        }
                        else if (IsCircleOrArc(c.EntityIds[0], circlesById, arcsById) &&
                                 IsCircleOrArc(c.EntityIds[1], circlesById, arcsById))
                        {
                            AddEquation(new ResidualEquation
                            {
                                ConstraintId = c.Id,
                                Op = ResidualOpKind.EqualRadius,
                                RowCount = 1,
                                IsStructural = false,
                                R1 = MakeRadiusRef(c.EntityIds[0]),
                                R2 = MakeRadiusRef(c.EntityIds[1])
                            });
                        }
                    }
                    break;
                }

                case SolverConstraintKind.Midpoint:
                {
                    if (c.EntityIds.Count >= 2 &&
                        TrySplitPointAndLine(c.EntityIds[0], c.EntityIds[1], pointIndexById, linesById, out Guid ptId, out SolverLine? line))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Midpoint,
                            RowCount = 2,
                            IsStructural = false,
                            P1 = MakePointRef(ptId),
                            P2 = MakePointRef(line.StartPointId),
                            P3 = MakePointRef(line.EndPointId)
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Symmetric:
                {
                    if (c.EntityIds.Count >= 3 &&
                        pointIndexById.ContainsKey(c.EntityIds[0]) &&
                        pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        if (linesById.TryGetValue(c.EntityIds[2], out SolverLine? axisLine))
                        {
                            AddEquation(new ResidualEquation
                            {
                                ConstraintId = c.Id,
                                Op = ResidualOpKind.SymmetricLine,
                                RowCount = 2,
                                IsStructural = false,
                                P1 = MakePointRef(c.EntityIds[0]),
                                P2 = MakePointRef(c.EntityIds[1]),
                                P3 = MakePointRef(axisLine.StartPointId),
                                P4 = MakePointRef(axisLine.EndPointId)
                            });
                        }
                        else if (pointIndexById.ContainsKey(c.EntityIds[2]))
                        {
                            AddEquation(new ResidualEquation
                            {
                                ConstraintId = c.Id,
                                Op = ResidualOpKind.SymmetricPoint,
                                RowCount = 2,
                                IsStructural = false,
                                P1 = MakePointRef(c.EntityIds[0]),
                                P2 = MakePointRef(c.EntityIds[1]),
                                P3 = MakePointRef(c.EntityIds[2])
                            });
                        }
                    }
                    break;
                }

                case SolverConstraintKind.Distance:
                {
                    if (c.EntityIds.Count == 1 && linesById.TryGetValue(c.EntityIds[0], out SolverLine? singleLine))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.DistancePointPoint,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(singleLine.StartPointId),
                            P2 = MakePointRef(singleLine.EndPointId),
                            Target = c.TargetValue
                        });
                    }
                    else if (c.EntityIds.Count >= 2 &&
                             pointIndexById.ContainsKey(c.EntityIds[0]) &&
                             pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.DistancePointPoint,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(c.EntityIds[0]),
                            P2 = MakePointRef(c.EntityIds[1]),
                            Target = c.TargetValue
                        });
                    }
                    else if (c.EntityIds.Count >= 2 &&
                             TrySplitPointAndLine(c.EntityIds[0], c.EntityIds[1], pointIndexById, linesById, out Guid ptId, out SolverLine? line))
                    {
                        PointRef pRef = MakePointRef(ptId);
                        PointRef aRef = MakePointRef(line.StartPointId);
                        PointRef bRef = MakePointRef(line.EndPointId);
                        int sign = c.Sign ?? ComputePointLineSign(pRef, aRef, bRef, globalX);

                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.DistancePointLine,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = pRef,
                            P2 = aRef,
                            P3 = bRef,
                            Target = c.TargetValue,
                            Sign = sign
                        });
                    }
                    break;
                }

                case SolverConstraintKind.HorizontalDistance:
                {
                    if (c.EntityIds.Count >= 2 &&
                        pointIndexById.ContainsKey(c.EntityIds[0]) &&
                        pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.HorizontalDistance,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(c.EntityIds[0]),
                            P2 = MakePointRef(c.EntityIds[1]),
                            Target = c.TargetValue,
                            Sign = c.Sign ?? 1
                        });
                    }
                    break;
                }

                case SolverConstraintKind.VerticalDistance:
                {
                    if (c.EntityIds.Count >= 2 &&
                        pointIndexById.ContainsKey(c.EntityIds[0]) &&
                        pointIndexById.ContainsKey(c.EntityIds[1]))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.VerticalDistance,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(c.EntityIds[0]),
                            P2 = MakePointRef(c.EntityIds[1]),
                            Target = c.TargetValue,
                            Sign = c.Sign ?? 1
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Angle:
                {
                    if (c.EntityIds.Count >= 2 &&
                        linesById.TryGetValue(c.EntityIds[0], out SolverLine? l1) &&
                        linesById.TryGetValue(c.EntityIds[1], out SolverLine? l2))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Angle,
                            RowCount = 1,
                            IsStructural = false,
                            P1 = MakePointRef(l1.StartPointId),
                            P2 = MakePointRef(l1.EndPointId),
                            P3 = MakePointRef(l2.StartPointId),
                            P4 = MakePointRef(l2.EndPointId),
                            Target = c.TargetValue
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Radius:
                {
                    if (c.EntityIds.Count >= 1 && IsCircleOrArc(c.EntityIds[0], circlesById, arcsById))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Radius,
                            RowCount = 1,
                            IsStructural = false,
                            R1 = MakeRadiusRef(c.EntityIds[0]),
                            Target = c.TargetValue
                        });
                    }
                    break;
                }

                case SolverConstraintKind.Diameter:
                {
                    if (c.EntityIds.Count >= 1 && IsCircleOrArc(c.EntityIds[0], circlesById, arcsById))
                    {
                        AddEquation(new ResidualEquation
                        {
                            ConstraintId = c.Id,
                            Op = ResidualOpKind.Diameter,
                            RowCount = 1,
                            IsStructural = false,
                            R1 = MakeRadiusRef(c.EntityIds[0]),
                            Target = c.TargetValue
                        });
                    }
                    break;
                }
            }
        }

        return new CompiledSystem
        {
            PointIndexById = pointIndexById,
            PointUf = pointUf,
            PointClassFixed = classFixed,
            PointClassFixedPos = classFixedPos,
            PointClassVarX = classVarX,
            PointClassVarY = classVarY,
            RadiusVarByCurveId = radiusVarByCurveId,
            GlobalX = globalX,
            IsRadiusVar = isRadiusList.ToArray(),
            ZeroVarEquations = zeroVarEquations,
            VariableEquations = variableEquations,
            CollapsedRedundantIds = collapsedRedundant
        };
    }

    private static int ComputePointLineSign(PointRef pRef, PointRef aRef, PointRef bRef, double[] x)
    {
        var (px, py) = pRef.Get(x);
        var (ax, ay) = aRef.Get(x);
        var (bx, by) = bRef.Get(x);
        double cross = (px - ax) * (by - ay) - (py - ay) * (bx - ax);
        return cross >= 0.0 ? 1 : -1;
    }

    private static Guid? GetCenterPointId(
        Guid curveId,
        Dictionary<Guid, SolverCircle> circles,
        Dictionary<Guid, SolverArc> arcs)
    {
        if (circles.TryGetValue(curveId, out var c)) return c.CenterPointId;
        if (arcs.TryGetValue(curveId, out var a)) return a.CenterPointId;
        return null;
    }

    private static bool IsCircleOrArc(
        Guid curveId,
        Dictionary<Guid, SolverCircle> circles,
        Dictionary<Guid, SolverArc> arcs) =>
        circles.ContainsKey(curveId) || arcs.ContainsKey(curveId);

    private static bool TrySplitPointAndLine(
        Guid id0,
        Guid id1,
        Dictionary<Guid, int> points,
        Dictionary<Guid, SolverLine> lines,
        out Guid ptId,
        out SolverLine line)
    {
        if (points.ContainsKey(id0) && lines.TryGetValue(id1, out line!))
        {
            ptId = id0;
            return true;
        }
        if (points.ContainsKey(id1) && lines.TryGetValue(id0, out line!))
        {
            ptId = id1;
            return true;
        }
        ptId = default;
        line = null!;
        return false;
    }

    private static bool TrySplitPointAndCircleOrArc(
        Guid id0,
        Guid id1,
        Dictionary<Guid, int> points,
        Dictionary<Guid, SolverCircle> circles,
        Dictionary<Guid, SolverArc> arcs,
        out Guid ptId,
        out Guid curveId,
        out Guid centerPtId)
    {
        if (points.ContainsKey(id0) && GetCenterPointId(id1, circles, arcs) is { } c1)
        {
            ptId = id0;
            curveId = id1;
            centerPtId = c1;
            return true;
        }
        if (points.ContainsKey(id1) && GetCenterPointId(id0, circles, arcs) is { } c0)
        {
            ptId = id1;
            curveId = id0;
            centerPtId = c0;
            return true;
        }
        ptId = default;
        curveId = default;
        centerPtId = default;
        return false;
    }
}
