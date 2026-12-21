using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools.Modify;

public enum ChamferMode
{
    Equal,
    TwoDistances,
    DistanceAngle
}

/// <summary>
/// Corner Fillet and Chamfer operations with exact tangent/bevel trimming and driving constraints (SPEC 7.5).
/// </summary>
public static class FilletAndChamferOperations
{
    public static ModifyResult Fillet(
        DocumentSession session,
        Guid line1Id,
        Guid line2Id,
        double radius,
        string? radiusExpression = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (radius <= Tolerances.GeoEps)
            return new ModifyResult(false, "Fillet radius must be positive.");

        CadDocument doc = session.Document;
        if (!TryGetCornerGeometry(doc, line1Id, line2Id, out LineEntity l1, out LineEntity l2,
                out Vec2 corner, out Vec2 u1, out Vec2 u2, out double availLen1, out double availLen2,
                out Guid l1KeepPtId, out Guid l1CornerPtId, out Guid l2KeepPtId, out Guid l2CornerPtId))
        {
            return new ModifyResult(false, "Lines do not form a valid non-parallel corner.");
        }

        double dot = Math.Clamp(u1.Dot(u2), -1.0, 1.0);
        double alpha = Math.Acos(dot);
        if (alpha <= 1e-5 || Math.PI - alpha <= 1e-5)
            return new ModifyResult(false, "Collinear or zero-angle corner cannot be filleted.");

        double setback = radius / Math.Tan(alpha * 0.5);
        if (setback > availLen1 - Tolerances.GeoEps || setback > availLen2 - Tolerances.GeoEps)
            return new ModifyResult(false, "Fillet radius exceeds segment length.");

        Vec2 t1 = corner + u1 * setback;
        Vec2 t2 = corner + u2 * setback;
        Vec2 bisector = (u1 + u2).Normalized();
        Vec2 center = corner + bisector * (radius / Math.Sin(alpha * 0.5));
        bool isCcw = u1.Cross(u2) < 0.0;

        var ptC = new PointEntity { LayerId = l1.LayerId, X = center.X, Y = center.Y };
        var ptT1 = new PointEntity { LayerId = l1.LayerId, X = t1.X, Y = t1.Y };
        var ptT2 = new PointEntity { LayerId = l2.LayerId, X = t2.X, Y = t2.Y };
        var newL1 = new LineEntity
        {
            LayerId = l1.LayerId,
            StartPointId = l1.StartPointId == l1CornerPtId ? ptT1.Id : l1KeepPtId,
            EndPointId = l1.EndPointId == l1CornerPtId ? ptT1.Id : l1KeepPtId,
            IsConstruction = l1.IsConstruction
        };
        var newL2 = new LineEntity
        {
            LayerId = l2.LayerId,
            StartPointId = l2.StartPointId == l2CornerPtId ? ptT2.Id : l2KeepPtId,
            EndPointId = l2.EndPointId == l2CornerPtId ? ptT2.Id : l2KeepPtId,
            IsConstruction = l2.IsConstruction
        };
        var arc = new ArcEntity
        {
            LayerId = l1.LayerId,
            CenterPointId = ptC.Id,
            StartPointId = ptT1.Id,
            EndPointId = ptT2.Id,
            Radius = radius,
            IsCounterClockwise = isCcw,
            IsConstruction = l1.IsConstruction
        };

        session.History.BeginTransaction("Fillet Corner");
        var preserved = CapturePreservedLineConstraints(doc, l1, newL1, l2, newL2);
        session.History.Execute(new RemoveEntitiesCommand([l1.Id, l2.Id]));
        session.History.Execute(new AddEntitiesCommand([ptC, ptT1, ptT2, newL1, newL2, arc]));
        foreach (ConstraintDefinition c in preserved)
        {
            session.History.Execute(new AddConstraintCommand(c));
        }

        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
        {
            Kind = ConstraintKind.Tangent,
            EntityIds = { newL1.Id, arc.Id }
        }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
        {
            Kind = ConstraintKind.Tangent,
            EntityIds = { newL2.Id, arc.Id }
        }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
        {
            Kind = ConstraintKind.Radius,
            EntityIds = { arc.Id },
            Expression = radiusExpression,
            Value = radius,
            IsDriving = true
        }));

        session.History.Commit();
        return new ModifyResult(true, CreatedEntityIds: [ptC.Id, ptT1.Id, ptT2.Id, newL1.Id, newL2.Id, arc.Id]);
    }

    public static ModifyResult Chamfer(
        DocumentSession session,
        Guid line1Id,
        Guid line2Id,
        ChamferMode mode,
        double distance1,
        double distance2OrAngleRad)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (distance1 <= Tolerances.GeoEps)
            return new ModifyResult(false, "Chamfer distance must be positive.");

        CadDocument doc = session.Document;
        if (!TryGetCornerGeometry(doc, line1Id, line2Id, out LineEntity l1, out LineEntity l2,
                out Vec2 corner, out Vec2 u1, out Vec2 u2, out double availLen1, out double availLen2,
                out Guid l1KeepPtId, out Guid l1CornerPtId, out Guid l2KeepPtId, out Guid l2CornerPtId))
        {
            return new ModifyResult(false, "Lines do not form a valid non-parallel corner.");
        }

        double alpha = Math.Acos(Math.Clamp(u1.Dot(u2), -1.0, 1.0));
        double d1 = distance1;
        double d2;
        if (mode == ChamferMode.Equal)
        {
            d2 = d1;
        }
        else if (mode == ChamferMode.TwoDistances)
        {
            d2 = distance2OrAngleRad;
        }
        else
        {
            double theta = distance2OrAngleRad;
            double denom = Math.Sin(alpha + theta);
            if (theta <= 1e-5 || alpha + theta >= Math.PI - 1e-5 || Math.Abs(denom) <= 1e-6)
                return new ModifyResult(false, "Invalid chamfer angle for corner.");
            d2 = d1 * Math.Sin(theta) / denom;
        }

        if (d1 > availLen1 - Tolerances.GeoEps || d2 > availLen2 - Tolerances.GeoEps || d2 <= Tolerances.GeoEps)
            return new ModifyResult(false, "Chamfer setback exceeds segment length.");

        Vec2 t1 = corner + u1 * d1;
        Vec2 t2 = corner + u2 * d2;

        var ptT1 = new PointEntity { LayerId = l1.LayerId, X = t1.X, Y = t1.Y };
        var ptT2 = new PointEntity { LayerId = l2.LayerId, X = t2.X, Y = t2.Y };
        var newL1 = new LineEntity
        {
            LayerId = l1.LayerId,
            StartPointId = l1.StartPointId == l1CornerPtId ? ptT1.Id : l1KeepPtId,
            EndPointId = l1.EndPointId == l1CornerPtId ? ptT1.Id : l1KeepPtId,
            IsConstruction = l1.IsConstruction
        };
        var newL2 = new LineEntity
        {
            LayerId = l2.LayerId,
            StartPointId = l2.StartPointId == l2CornerPtId ? ptT2.Id : l2KeepPtId,
            EndPointId = l2.EndPointId == l2CornerPtId ? ptT2.Id : l2KeepPtId,
            IsConstruction = l2.IsConstruction
        };
        var bevel = new LineEntity
        {
            LayerId = l1.LayerId,
            StartPointId = ptT1.Id,
            EndPointId = ptT2.Id,
            IsConstruction = l1.IsConstruction
        };

        session.History.BeginTransaction("Chamfer Corner");
        var preserved = CapturePreservedLineConstraints(doc, l1, newL1, l2, newL2);
        session.History.Execute(new RemoveEntitiesCommand([l1.Id, l2.Id]));
        session.History.Execute(new AddEntitiesCommand([ptT1, ptT2, newL1, newL2, bevel]));
        foreach (ConstraintDefinition c in preserved)
        {
            session.History.Execute(new AddConstraintCommand(c));
        }
        session.History.Commit();

        return new ModifyResult(true, CreatedEntityIds: [ptT1.Id, ptT2.Id, newL1.Id, newL2.Id, bevel.Id]);
    }

    private static bool TryGetCornerGeometry(
        CadDocument doc,
        Guid line1Id,
        Guid line2Id,
        out LineEntity l1,
        out LineEntity l2,
        out Vec2 corner,
        out Vec2 u1,
        out Vec2 u2,
        out double availLen1,
        out double availLen2,
        out Guid l1KeepPtId,
        out Guid l1CornerPtId,
        out Guid l2KeepPtId,
        out Guid l2CornerPtId)
    {
        l1 = doc.GetEntity(line1Id) as LineEntity ?? null!;
        l2 = doc.GetEntity(line2Id) as LineEntity ?? null!;
        corner = default;
        u1 = default;
        u2 = default;
        availLen1 = 0;
        availLen2 = 0;
        l1KeepPtId = Guid.Empty;
        l1CornerPtId = Guid.Empty;
        l2KeepPtId = Guid.Empty;
        l2CornerPtId = Guid.Empty;

        if (l1 is null || l2 is null || l1.Id == l2.Id) return false;
        if (doc.GetPoint(l1.StartPointId) is not { } a1 || doc.GetPoint(l1.EndPointId) is not { } b1 ||
            doc.GetPoint(l2.StartPointId) is not { } a2 || doc.GetPoint(l2.EndPointId) is not { } b2)
            return false;

        var p1a = new Vec2(a1.X, a1.Y);
        var p1b = new Vec2(b1.X, b1.Y);
        var p2a = new Vec2(a2.X, a2.Y);
        var p2b = new Vec2(b2.X, b2.Y);

        if (!Geometry2D.IntersectLines(p1a, p1b, p2a, p2b, out corner))
            return false;

        bool l1UseAAsCorner = p1a.DistanceTo(corner) <= p1b.DistanceTo(corner);
        Vec2 keep1 = l1UseAAsCorner ? p1b : p1a;
        l1KeepPtId = l1UseAAsCorner ? l1.EndPointId : l1.StartPointId;
        l1CornerPtId = l1UseAAsCorner ? l1.StartPointId : l1.EndPointId;
        availLen1 = corner.DistanceTo(keep1);
        u1 = (keep1 - corner).Normalized();

        bool l2UseAAsCorner = p2a.DistanceTo(corner) <= p2b.DistanceTo(corner);
        Vec2 keep2 = l2UseAAsCorner ? p2b : p2a;
        l2KeepPtId = l2UseAAsCorner ? l2.EndPointId : l2.StartPointId;
        l2CornerPtId = l2UseAAsCorner ? l2.StartPointId : l2.EndPointId;
        availLen2 = corner.DistanceTo(keep2);
        u2 = (keep2 - corner).Normalized();

        return availLen1 > Tolerances.GeoEps && availLen2 > Tolerances.GeoEps;
    }

    private static List<ConstraintDefinition> CapturePreservedLineConstraints(
        CadDocument doc, LineEntity old1, LineEntity new1, LineEntity old2, LineEntity new2)
    {
        var preserved = new List<ConstraintDefinition>();
        foreach (ConstraintDefinition c in doc.Constraints)
        {
            if (c.Kind is not (ConstraintKind.Horizontal or ConstraintKind.Vertical)) continue;
            if (c.EntityIds.Count == 1 && c.EntityIds[0] == old1.Id)
            {
                preserved.Add(new ConstraintDefinition { Kind = c.Kind, EntityIds = { new1.Id } });
            }
            else if (c.EntityIds.Count == 1 && c.EntityIds[0] == old2.Id)
            {
                preserved.Add(new ConstraintDefinition { Kind = c.Kind, EntityIds = { new2.Id } });
            }
        }
        return preserved;
    }
}
