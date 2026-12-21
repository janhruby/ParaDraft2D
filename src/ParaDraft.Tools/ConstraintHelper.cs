using System.Globalization;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Expressions;
using ParaDraft.Tools.Modify;

namespace ParaDraft.Tools;

/// <summary>
/// Validates entity selections and creates any of the 19 geometric or dimensional constraints (SPEC 5.3).
/// </summary>
public static class ConstraintHelper
{
    public static ModifyResult ApplyConstraint(
        DocumentSession session,
        IReadOnlyCollection<Guid> selectedIds,
        ConstraintKind kind,
        string? expression = null,
        bool isDriving = true)
    {
        ArgumentNullException.ThrowIfNull(session);
        CadDocument doc = session.Document;

        var entities = selectedIds
            .Select(doc.GetEntity)
            .Where(e => e is not null)
            .Cast<SketchEntity>()
            .ToList();

        var points = entities.OfType<PointEntity>().ToList();
        var lines = entities.OfType<LineEntity>().ToList();
        var circlesOrArcs = entities.Where(e => e is CircleEntity or ArcEntity).ToList();

        switch (kind)
        {
            case ConstraintKind.Coincident:
                if (points.Count != 2)
                    return new ModifyResult(false, "Coincident requires 2 selected points.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = ConstraintKind.Coincident,
                    EntityIds = { points[0].Id, points[1].Id }
                }, "Coincident Constraint");

            case ConstraintKind.Fix:
                if (points.Count == 0)
                    return new ModifyResult(false, "Fix requires 1 or more selected points.");
                session.History.BeginTransaction("Fix Points");
                foreach (PointEntity pt in points)
                {
                    session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Fix,
                        EntityIds = { pt.Id },
                        FixX = pt.X,
                        FixY = pt.Y
                    }));
                }
                session.History.Commit();
                return new ModifyResult(true);

            case ConstraintKind.PointOnLine:
                if (points.Count != 1 || lines.Count != 1)
                    return new ModifyResult(false, "PointOnLine requires 1 point and 1 line.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = ConstraintKind.PointOnLine,
                    EntityIds = { points[0].Id, lines[0].Id }
                }, "Point on Line Constraint");

            case ConstraintKind.PointOnCircle:
                if (points.Count != 1 || circlesOrArcs.Count != 1)
                    return new ModifyResult(false, "PointOnCircle requires 1 point and 1 circle or arc.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = ConstraintKind.PointOnCircle,
                    EntityIds = { points[0].Id, circlesOrArcs[0].Id }
                }, "Point on Circle Constraint");

            case ConstraintKind.Horizontal:
            case ConstraintKind.Vertical:
                if (lines.Count == 1 && entities.Count == 1)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = kind,
                        EntityIds = { lines[0].Id }
                    }, $"{kind} Constraint");
                }
                if (points.Count == 2)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = kind,
                        EntityIds = { points[0].Id, points[1].Id }
                    }, $"{kind} Constraint");
                }
                return new ModifyResult(false, $"{kind} requires 1 line or 2 points.");

            case ConstraintKind.Parallel:
            case ConstraintKind.Perpendicular:
                if (lines.Count != 2)
                    return new ModifyResult(false, $"{kind} requires 2 lines.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = kind,
                    EntityIds = { lines[0].Id, lines[1].Id }
                }, $"{kind} Constraint");

            case ConstraintKind.Tangent:
                if (lines.Count == 1 && circlesOrArcs.Count == 1)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Tangent,
                        EntityIds = { lines[0].Id, circlesOrArcs[0].Id }
                    }, "Tangent Constraint");
                }
                if (circlesOrArcs.Count == 2)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Tangent,
                        EntityIds = { circlesOrArcs[0].Id, circlesOrArcs[1].Id }
                    }, "Tangent Constraint");
                }
                return new ModifyResult(false, "Tangent requires 1 line + 1 circle/arc, or 2 circles/arcs.");

            case ConstraintKind.Concentric:
                if (circlesOrArcs.Count != 2)
                    return new ModifyResult(false, "Concentric requires 2 circles or arcs.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = ConstraintKind.Concentric,
                    EntityIds = { circlesOrArcs[0].Id, circlesOrArcs[1].Id }
                }, "Concentric Constraint");

            case ConstraintKind.Equal:
                if (lines.Count == 2 && entities.Count == 2)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Equal,
                        EntityIds = { lines[0].Id, lines[1].Id }
                    }, "Equal Length Constraint");
                }
                if (circlesOrArcs.Count == 2 && entities.Count == 2)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Equal,
                        EntityIds = { circlesOrArcs[0].Id, circlesOrArcs[1].Id }
                    }, "Equal Radius Constraint");
                }
                return new ModifyResult(false, "Equal requires 2 lines or 2 circles/arcs.");

            case ConstraintKind.Midpoint:
                if (points.Count != 1 || lines.Count != 1)
                    return new ModifyResult(false, "Midpoint requires 1 point and 1 line.");
                return ExecuteSingle(session, new ConstraintDefinition
                {
                    Kind = ConstraintKind.Midpoint,
                    EntityIds = { points[0].Id, lines[0].Id }
                }, "Midpoint Constraint");

            case ConstraintKind.Symmetric:
                if (points.Count == 2 && lines.Count == 1)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Symmetric,
                        EntityIds = { points[0].Id, points[1].Id, lines[0].Id }
                    }, "Symmetric Constraint");
                }
                if (points.Count == 3)
                {
                    return ExecuteSingle(session, new ConstraintDefinition
                    {
                        Kind = ConstraintKind.Symmetric,
                        EntityIds = { points[0].Id, points[1].Id, points[2].Id }
                    }, "Symmetric Constraint");
                }
                return new ModifyResult(false, "Symmetric requires 2 points + 1 axis line, or 3 points.");

            case ConstraintKind.Distance:
            case ConstraintKind.HorizontalDistance:
            case ConstraintKind.VerticalDistance:
            case ConstraintKind.Angle:
            case ConstraintKind.Radius:
            case ConstraintKind.Diameter:
                return ApplyDimensional(session, doc, kind, points, lines, circlesOrArcs, expression, isDriving);

            default:
                return new ModifyResult(false, $"Unsupported constraint kind: {kind}");
        }
    }

    private static ModifyResult ApplyDimensional(
        DocumentSession session,
        CadDocument doc,
        ConstraintKind kind,
        List<PointEntity> points,
        List<LineEntity> lines,
        List<SketchEntity> circlesOrArcs,
        string? expression,
        bool isDriving)
    {
        var ids = new List<Guid>();
        double measuredCanonical;

        switch (kind)
        {
            case ConstraintKind.Distance:
                if (points.Count == 2 && lines.Count == 0)
                {
                    ids.AddRange([points[0].Id, points[1].Id]);
                    measuredCanonical = new Vec2(points[0].X, points[0].Y).DistanceTo(new Vec2(points[1].X, points[1].Y));
                }
                else if (lines.Count == 1 && points.Count == 0 &&
                         doc.GetPoint(lines[0].StartPointId) is { } a &&
                         doc.GetPoint(lines[0].EndPointId) is { } b)
                {
                    ids.AddRange([a.Id, b.Id]);
                    measuredCanonical = new Vec2(a.X, a.Y).DistanceTo(new Vec2(b.X, b.Y));
                }
                else if (points.Count == 1 && lines.Count == 1 &&
                         doc.GetPoint(lines[0].StartPointId) is { } la &&
                         doc.GetPoint(lines[0].EndPointId) is { } lb)
                {
                    ids.AddRange([points[0].Id, lines[0].Id]);
                    Vec2 pa = new(la.X, la.Y);
                    Vec2 pb = new(lb.X, lb.Y);
                    Vec2 u = (pb - pa).Normalized();
                    measuredCanonical = Math.Abs((new Vec2(points[0].X, points[0].Y) - pa).Cross(u));
                }
                else
                {
                    return new ModifyResult(false, "Distance requires 2 points, 1 line, or 1 point + 1 line.");
                }
                break;

            case ConstraintKind.HorizontalDistance:
            case ConstraintKind.VerticalDistance:
                if (points.Count == 2)
                {
                    ids.AddRange([points[0].Id, points[1].Id]);
                    measuredCanonical = kind == ConstraintKind.HorizontalDistance
                        ? points[1].X - points[0].X
                        : points[1].Y - points[0].Y;
                }
                else if (lines.Count == 1 &&
                         doc.GetPoint(lines[0].StartPointId) is { } a &&
                         doc.GetPoint(lines[0].EndPointId) is { } b)
                {
                    ids.AddRange([a.Id, b.Id]);
                    measuredCanonical = kind == ConstraintKind.HorizontalDistance
                        ? b.X - a.X
                        : b.Y - a.Y;
                }
                else
                {
                    return new ModifyResult(false, $"{kind} requires 2 points or 1 line.");
                }
                break;

            case ConstraintKind.Angle:
                if (lines.Count != 2 ||
                    doc.GetPoint(lines[0].StartPointId) is not { } l1a ||
                    doc.GetPoint(lines[0].EndPointId) is not { } l1b ||
                    doc.GetPoint(lines[1].StartPointId) is not { } l2a ||
                    doc.GetPoint(lines[1].EndPointId) is not { } l2b)
                {
                    return new ModifyResult(false, "Angle dimension requires 2 lines.");
                }
                ids.AddRange([lines[0].Id, lines[1].Id]);
                Vec2 u1 = (new Vec2(l1b.X, l1b.Y) - new Vec2(l1a.X, l1a.Y)).Normalized();
                Vec2 u2 = (new Vec2(l2b.X, l2b.Y) - new Vec2(l2a.X, l2a.Y)).Normalized();
                measuredCanonical = Math.Atan2(u1.Cross(u2), u1.Dot(u2));
                break;

            case ConstraintKind.Radius:
            case ConstraintKind.Diameter:
                if (circlesOrArcs.Count != 1)
                    return new ModifyResult(false, $"{kind} requires 1 circle or arc.");
                ids.Add(circlesOrArcs[0].Id);
                double r = circlesOrArcs[0] switch
                {
                    CircleEntity c => c.Radius,
                    ArcEntity arc => arc.Radius,
                    _ => 1.0
                };
                measuredCanonical = kind == ConstraintKind.Diameter ? r * 2.0 : r;
                break;

            default:
                return new ModifyResult(false, $"Unsupported dimension kind: {kind}");
        }

        double val = measuredCanonical;
        string? expr = null;

        if (!string.IsNullOrWhiteSpace(expression))
        {
            expr = expression.Trim();
            ExpressionUnitKind expected = kind == ConstraintKind.Angle ? ExpressionUnitKind.Angle : ExpressionUnitKind.Length;
            try
            {
                var evalCtx = new ExpressionEvaluationContext(doc.DefaultUnit, expected, session.ResolvedVariables);
                val = ExpressionEvaluator.Evaluate(expr, evalCtx).CanonicalValue;
            }
            catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
            {
                return new ModifyResult(false, $"Invalid dimension expression: {ex.Message}");
            }
        }
        else if (isDriving)
        {
            expr = kind == ConstraintKind.Angle
                ? $"{UnitConverter.RadiansToDegrees(measuredCanonical).ToString("F2", CultureInfo.InvariantCulture)} deg"
                : $"{UnitConverter.FromMillimeters(measuredCanonical, doc.DefaultUnit).ToString("F2", CultureInfo.InvariantCulture)} {UnitConverter.GetUnitSymbol(doc.DefaultUnit)}";
        }

        var constraint = new ConstraintDefinition
        {
            Kind = kind,
            Expression = expr,
            Value = val,
            IsDriving = isDriving
        };
        constraint.EntityIds.AddRange(ids);
        return ExecuteSingle(session, constraint, $"Add {kind} Dimension");
    }

    private static ModifyResult ExecuteSingle(DocumentSession session, ConstraintDefinition constraint, string description)
    {
        session.History.Execute(new AddConstraintCommand(constraint, description));
        return new ModifyResult(true);
    }
}
