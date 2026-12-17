using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Tools;

public sealed record SnapResult(
    Vec2 Position,
    SnapGlyphKind Kind,
    Guid? TargetEntityId = null,
    Guid? SecondaryEntityId = null,
    ConstraintKind? InferredConstraint = null,
    Vec2? GuideStart = null,
    Vec2? GuideEnd = null,
    string? Label = null
)
{
    public static SnapResult None(Vec2 rawPos) => new(rawPos, SnapGlyphKind.None);
}

/// <summary>
/// 8-level priority snapping &amp; auto-constraint inference engine (SPEC 7.2).
/// </summary>
public sealed class SnapEngine
{
    public SnapResult Evaluate(
        Vec2 rawWorldPos,
        CameraState camera,
        CadDocument document,
        IReadOnlySet<Guid>? excludeEntityIds = null,
        Vec2? anchorPoint = null,
        Guid? anchorPointId = null,
        bool suppressSnaps = false)
    {
        if (suppressSnaps)
        {
            return SnapResult.None(rawWorldPos);
        }

        double snapRadiusWorld = camera.ScreenLengthToWorld(Tolerances.SnapRadiusPx);
        var layersById = document.Layers.ToDictionary(l => l.Id);

        bool IsVisible(SketchEntity e) =>
            (excludeEntityIds is null || !excludeEntityIds.Contains(e.Id)) &&
            (!layersById.TryGetValue(e.LayerId, out Layer? layer) || layer.IsVisible);

        var visiblePoints = document.Entities.OfType<PointEntity>().Where(IsVisible).ToList();
        var visibleLines = document.Entities.OfType<LineEntity>().Where(IsVisible).ToList();
        var visibleCircles = document.Entities.OfType<CircleEntity>().Where(IsVisible).ToList();
        var visibleArcs = document.Entities.OfType<ArcEntity>().Where(IsVisible).ToList();

        var centerPointIds = new HashSet<Guid>();
        foreach (CircleEntity c in visibleCircles) centerPointIds.Add(c.CenterPointId);
        foreach (ArcEntity a in visibleArcs) centerPointIds.Add(a.CenterPointId);

        // 1. Endpoint / Center Point -> Coincident
        PointEntity? bestPt = null;
        double bestPtDist = snapRadiusWorld;
        foreach (PointEntity pt in visiblePoints)
        {
            double d = rawWorldPos.DistanceTo(new Vec2(pt.X, pt.Y));
            if (d <= bestPtDist)
            {
                bestPtDist = d;
                bestPt = pt;
            }
        }
        if (bestPt is not null)
        {
            SnapGlyphKind glyph = centerPointIds.Contains(bestPt.Id) ? SnapGlyphKind.Center : SnapGlyphKind.Endpoint;
            return new SnapResult(
                new Vec2(bestPt.X, bestPt.Y),
                glyph,
                TargetEntityId: bestPt.Id,
                InferredConstraint: ConstraintKind.Coincident,
                Label: glyph == SnapGlyphKind.Center ? "Center" : "Endpoint");
        }

        // 2. Midpoint of Line / Arc -> Midpoint
        Guid? bestMidTarget = null;
        Vec2 bestMidPos = default;
        double bestMidDist = snapRadiusWorld;
        bool bestMidIsLine = false;
        foreach (LineEntity line in visibleLines)
        {
            if (document.GetPoint(line.StartPointId) is not { } a || document.GetPoint(line.EndPointId) is not { } b)
                continue;
            Vec2 mid = Vec2.Lerp(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y), 0.5);
            double d = rawWorldPos.DistanceTo(mid);
            if (d <= bestMidDist)
            {
                bestMidDist = d;
                bestMidTarget = line.Id;
                bestMidPos = mid;
                bestMidIsLine = true;
            }
        }
        foreach (ArcEntity arc in visibleArcs)
        {
            if (document.GetPoint(arc.CenterPointId) is not { } cPt ||
                document.GetPoint(arc.StartPointId) is not { } sPt ||
                document.GetPoint(arc.EndPointId) is not { } ePt)
                continue;
            var c = new Vec2(cPt.X, cPt.Y);
            double sAng = (new Vec2(sPt.X, sPt.Y) - c).Angle();
            double eAng = (new Vec2(ePt.X, ePt.Y) - c).Angle();
            double sweep = Geometry2D.GetArcSweepRadians(sAng, eAng, arc.IsCounterClockwise);
            double midAng = arc.IsCounterClockwise ? sAng + sweep * 0.5 : sAng - sweep * 0.5;
            Vec2 mid = c + Vec2.FromPolar(arc.Radius, midAng);
            double d = rawWorldPos.DistanceTo(mid);
            if (d <= bestMidDist)
            {
                bestMidDist = d;
                bestMidTarget = arc.Id;
                bestMidPos = mid;
                bestMidIsLine = false;
            }
        }
        if (bestMidTarget.HasValue)
        {
            return new SnapResult(
                bestMidPos,
                SnapGlyphKind.Midpoint,
                TargetEntityId: bestMidTarget.Value,
                InferredConstraint: bestMidIsLine ? ConstraintKind.Midpoint : ConstraintKind.PointOnCircle,
                Label: "Midpoint");
        }

        // 3. Quadrant (0, 90, 180, 270 deg) of Circle / Arc
        Guid? bestQuadCurve = null;
        Vec2 bestQuadPos = default;
        double bestQuadDist = snapRadiusWorld;
        double[] quadAngles = [0.0, Math.PI * 0.5, Math.PI, -Math.PI * 0.5];
        foreach (CircleEntity circle in visibleCircles)
        {
            if (document.GetPoint(circle.CenterPointId) is not { } cp) continue;
            var c = new Vec2(cp.X, cp.Y);
            foreach (double ang in quadAngles)
            {
                Vec2 q = c + Vec2.FromPolar(circle.Radius, ang);
                double d = rawWorldPos.DistanceTo(q);
                if (d <= bestQuadDist)
                {
                    bestQuadDist = d;
                    bestQuadCurve = circle.Id;
                    bestQuadPos = q;
                }
            }
        }
        foreach (ArcEntity arc in visibleArcs)
        {
            if (document.GetPoint(arc.CenterPointId) is not { } cp ||
                document.GetPoint(arc.StartPointId) is not { } sp ||
                document.GetPoint(arc.EndPointId) is not { } ep)
                continue;
            var c = new Vec2(cp.X, cp.Y);
            double sAng = (new Vec2(sp.X, sp.Y) - c).Angle();
            double eAng = (new Vec2(ep.X, ep.Y) - c).Angle();
            foreach (double ang in quadAngles)
            {
                if (!Geometry2D.IsAngleOnArc(ang, sAng, eAng, arc.IsCounterClockwise)) continue;
                Vec2 q = c + Vec2.FromPolar(arc.Radius, ang);
                double d = rawWorldPos.DistanceTo(q);
                if (d <= bestQuadDist)
                {
                    bestQuadDist = d;
                    bestQuadCurve = arc.Id;
                    bestQuadPos = q;
                }
            }
        }
        if (bestQuadCurve.HasValue)
        {
            return new SnapResult(
                bestQuadPos,
                SnapGlyphKind.Quadrant,
                TargetEntityId: bestQuadCurve.Value,
                InferredConstraint: ConstraintKind.PointOnCircle,
                Label: "Quadrant");
        }

        // 4. Intersection of nearby lines/circles
        if (TryFindIntersectionSnap(document, rawWorldPos, snapRadiusWorld, visibleLines, visibleCircles, out SnapResult? intSnap))
        {
            return intSnap!;
        }

        // 5. Tangent / Perpendicular from anchor
        if (anchorPoint is { } anchor)
        {
            // Perpendicular to an existing line from anchor
            foreach (LineEntity line in visibleLines)
            {
                if (document.GetPoint(line.StartPointId) is not { } aPt || document.GetPoint(line.EndPointId) is not { } bPt)
                    continue;
                var a = new Vec2(aPt.X, aPt.Y);
                var b = new Vec2(bPt.X, bPt.Y);
                Vec2 foot = Geometry2D.ClosestPointOnLine(anchor, a, b, out double t);
                if (t >= -0.05 && t <= 1.05 && rawWorldPos.DistanceTo(foot) <= snapRadiusWorld)
                {
                    return new SnapResult(
                        foot,
                        SnapGlyphKind.Perpendicular,
                        TargetEntityId: line.Id,
                        InferredConstraint: ConstraintKind.Perpendicular,
                        GuideStart: anchor,
                        GuideEnd: foot,
                        Label: "Perp");
                }
            }

            // Tangent from anchor to nearby circle
            foreach (CircleEntity circle in visibleCircles)
            {
                if (document.GetPoint(circle.CenterPointId) is not { } cp) continue;
                var c = new Vec2(cp.X, cp.Y);
                double dist = anchor.DistanceTo(c);
                if (dist <= circle.Radius + Tolerances.GeoEps) continue;
                double alpha = Math.Acos(circle.Radius / dist);
                double baseAng = (anchor - c).Angle();
                foreach (int sign in new[] { 1, -1 })
                {
                    Vec2 tPt = c + Vec2.FromPolar(circle.Radius, baseAng + sign * alpha);
                    if (rawWorldPos.DistanceTo(tPt) <= snapRadiusWorld)
                    {
                        return new SnapResult(
                            tPt,
                            SnapGlyphKind.Tangent,
                            TargetEntityId: circle.Id,
                            InferredConstraint: ConstraintKind.Tangent,
                            GuideStart: anchor,
                            GuideEnd: tPt,
                            Label: "Tangent");
                    }
                }
            }
        }

        // 6. Point-on-Curve
        Guid? bestCurveId = null;
        Vec2 bestCurvePos = default;
        double bestCurveDist = snapRadiusWorld;
        ConstraintKind bestCurveConstraint = ConstraintKind.PointOnLine;

        foreach (LineEntity line in visibleLines)
        {
            if (document.GetPoint(line.StartPointId) is not { } aPt || document.GetPoint(line.EndPointId) is not { } bPt)
                continue;
            Vec2 closest = Geometry2D.ClosestPointOnSegment(rawWorldPos, new Vec2(aPt.X, aPt.Y), new Vec2(bPt.X, bPt.Y), out _);
            double d = rawWorldPos.DistanceTo(closest);
            if (d <= bestCurveDist)
            {
                bestCurveDist = d;
                bestCurveId = line.Id;
                bestCurvePos = closest;
                bestCurveConstraint = ConstraintKind.PointOnLine;
            }
        }
        foreach (CircleEntity circle in visibleCircles)
        {
            if (document.GetPoint(circle.CenterPointId) is not { } cp) continue;
            Vec2 closest = Geometry2D.ClosestPointOnCircle(rawWorldPos, new Vec2(cp.X, cp.Y), circle.Radius);
            double d = rawWorldPos.DistanceTo(closest);
            if (d <= bestCurveDist)
            {
                bestCurveDist = d;
                bestCurveId = circle.Id;
                bestCurvePos = closest;
                bestCurveConstraint = ConstraintKind.PointOnCircle;
            }
        }
        foreach (ArcEntity arc in visibleArcs)
        {
            if (document.GetPoint(arc.CenterPointId) is not { } cp ||
                document.GetPoint(arc.StartPointId) is not { } sp ||
                document.GetPoint(arc.EndPointId) is not { } ep)
                continue;
            Vec2 closest = Geometry2D.ClosestPointOnArc(
                rawWorldPos, new Vec2(cp.X, cp.Y), arc.Radius,
                new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y), arc.IsCounterClockwise);
            double d = rawWorldPos.DistanceTo(closest);
            if (d <= bestCurveDist)
            {
                bestCurveDist = d;
                bestCurveId = arc.Id;
                bestCurvePos = closest;
                bestCurveConstraint = ConstraintKind.PointOnCircle;
            }
        }
        if (bestCurveId.HasValue)
        {
            return new SnapResult(
                bestCurvePos,
                SnapGlyphKind.PointOnCurve,
                TargetEntityId: bestCurveId.Value,
                InferredConstraint: bestCurveConstraint);
        }

        // 7. Horizontal / Vertical alignment with anchor or existing points
        double alignTol = snapRadiusWorld * 0.75;
        if (anchorPoint is { } anc)
        {
            if (Math.Abs(rawWorldPos.Y - anc.Y) <= alignTol)
            {
                var snapped = new Vec2(rawWorldPos.X, anc.Y);
                return new SnapResult(
                    snapped,
                    SnapGlyphKind.Alignment,
                    TargetEntityId: anchorPointId,
                    InferredConstraint: ConstraintKind.Horizontal,
                    GuideStart: anc,
                    GuideEnd: snapped,
                    Label: "H");
            }
            if (Math.Abs(rawWorldPos.X - anc.X) <= alignTol)
            {
                var snapped = new Vec2(anc.X, rawWorldPos.Y);
                return new SnapResult(
                    snapped,
                    SnapGlyphKind.Alignment,
                    TargetEntityId: anchorPointId,
                    InferredConstraint: ConstraintKind.Vertical,
                    GuideStart: anc,
                    GuideEnd: snapped,
                    Label: "V");
            }
        }

        foreach (PointEntity pt in visiblePoints)
        {
            if (Math.Abs(rawWorldPos.Y - pt.Y) <= alignTol)
            {
                var snapped = new Vec2(rawWorldPos.X, pt.Y);
                return new SnapResult(
                    snapped,
                    SnapGlyphKind.Alignment,
                    TargetEntityId: pt.Id,
                    InferredConstraint: ConstraintKind.Horizontal,
                    GuideStart: new Vec2(pt.X, pt.Y),
                    GuideEnd: snapped,
                    Label: "H");
            }
            if (Math.Abs(rawWorldPos.X - pt.X) <= alignTol)
            {
                var snapped = new Vec2(pt.X, rawWorldPos.Y);
                return new SnapResult(
                    snapped,
                    SnapGlyphKind.Alignment,
                    TargetEntityId: pt.Id,
                    InferredConstraint: ConstraintKind.Vertical,
                    GuideStart: new Vec2(pt.X, pt.Y),
                    GuideEnd: snapped,
                    Label: "V");
            }
        }

        // 8. Grid Snap
        if (document.Grid.SnapEnabled)
        {
            double step = Math.Max(document.Grid.MajorStepMm / Math.Max(1, document.Grid.Subdivisions), 0.1);
            double gx = Math.Round(rawWorldPos.X / step) * step;
            double gy = Math.Round(rawWorldPos.Y / step) * step;
            var gridPos = new Vec2(gx, gy);
            if (rawWorldPos.DistanceTo(gridPos) <= snapRadiusWorld)
            {
                return new SnapResult(gridPos, SnapGlyphKind.Grid);
            }
        }

        return SnapResult.None(rawWorldPos);
    }

    private static bool TryFindIntersectionSnap(
        CadDocument doc,
        Vec2 rawWorldPos,
        double snapRadiusWorld,
        List<LineEntity> lines,
        List<CircleEntity> circles,
        out SnapResult? snap)
    {
        double bestDist = snapRadiusWorld;
        Vec2 bestPos = default;
        Guid? e1 = null;
        Guid? e2 = null;

        for (int i = 0; i < lines.Count; i++)
        {
            LineEntity l1 = lines[i];
            if (doc.GetPoint(l1.StartPointId) is not { } a1 || doc.GetPoint(l1.EndPointId) is not { } a2) continue;
            var p1 = new Vec2(a1.X, a1.Y);
            var p2 = new Vec2(a2.X, a2.Y);

            for (int j = i + 1; j < lines.Count; j++)
            {
                LineEntity l2 = lines[j];
                if (doc.GetPoint(l2.StartPointId) is not { } b1 || doc.GetPoint(l2.EndPointId) is not { } b2) continue;
                if (Geometry2D.IntersectSegments(p1, p2, new Vec2(b1.X, b1.Y), new Vec2(b2.X, b2.Y), out Vec2 hit))
                {
                    double d = rawWorldPos.DistanceTo(hit);
                    if (d <= bestDist)
                    {
                        bestDist = d;
                        bestPos = hit;
                        e1 = l1.Id;
                        e2 = l2.Id;
                    }
                }
            }

            foreach (CircleEntity circle in circles)
            {
                if (doc.GetPoint(circle.CenterPointId) is not { } cp) continue;
                foreach (Vec2 hit in Geometry2D.IntersectSegmentCircle(p1, p2, new Vec2(cp.X, cp.Y), circle.Radius))
                {
                    double d = rawWorldPos.DistanceTo(hit);
                    if (d <= bestDist)
                    {
                        bestDist = d;
                        bestPos = hit;
                        e1 = l1.Id;
                        e2 = circle.Id;
                    }
                }
            }
        }

        if (e1.HasValue && e2.HasValue)
        {
            snap = new SnapResult(bestPos, SnapGlyphKind.Intersection, e1.Value, e2.Value, Label: "Intersection");
            return true;
        }

        snap = null;
        return false;
    }

    public static void EmitSnapAutoConstraints(
        DocumentSession session,
        Guid createdPointId,
        SnapResult snap,
        Guid? createdLineId = null,
        Guid? anchorPointId = null)
    {
        switch (snap.Kind)
        {
            case SnapGlyphKind.Endpoint or SnapGlyphKind.Center when snap.TargetEntityId is { } ptId && ptId != createdPointId:
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Coincident,
                    EntityIds = { createdPointId, ptId }
                }));
                break;

            case SnapGlyphKind.Midpoint when snap.TargetEntityId is { } targetId && snap.InferredConstraint is { } mk:
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = mk,
                    EntityIds = { createdPointId, targetId }
                }));
                break;

            case SnapGlyphKind.PointOnCurve or SnapGlyphKind.Quadrant when snap.TargetEntityId is { } curveId && snap.InferredConstraint is { } ck:
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ck,
                    EntityIds = { createdPointId, curveId }
                }));
                break;

            case SnapGlyphKind.Intersection when snap.TargetEntityId is { } id1 && snap.SecondaryEntityId is { } id2:
                AddCurveConstraint(session, createdPointId, id1);
                AddCurveConstraint(session, createdPointId, id2);
                break;

            case SnapGlyphKind.Alignment when snap.InferredConstraint is { } ak:
                if (createdLineId is { } lineId && snap.TargetEntityId == anchorPointId)
                {
                    session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                    {
                        Kind = ak,
                        EntityIds = { lineId }
                    }));
                }
                else if (snap.TargetEntityId is { } alignPtId && alignPtId != createdPointId)
                {
                    session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                    {
                        Kind = ak,
                        EntityIds = { createdPointId, alignPtId }
                    }));
                }
                break;

            case SnapGlyphKind.Perpendicular when createdLineId is { } lId && snap.TargetEntityId is { } otherLineId:
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.PointOnLine,
                    EntityIds = { createdPointId, otherLineId }
                }));
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Perpendicular,
                    EntityIds = { lId, otherLineId }
                }));
                break;

            case SnapGlyphKind.Tangent when createdLineId is { } tLineId && snap.TargetEntityId is { } circleId:
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.PointOnCircle,
                    EntityIds = { createdPointId, circleId }
                }));
                session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
                {
                    Kind = ConstraintKind.Tangent,
                    EntityIds = { tLineId, circleId }
                }));
                break;
        }
    }

    private static void AddCurveConstraint(DocumentSession session, Guid pointId, Guid curveId)
    {
        SketchEntity? entity = session.Document.GetEntity(curveId);
        if (entity is LineEntity)
        {
            session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.PointOnLine,
                EntityIds = { pointId, curveId }
            }));
        }
        else if (entity is CircleEntity or ArcEntity)
        {
            session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            {
                Kind = ConstraintKind.PointOnCircle,
                EntityIds = { pointId, curveId }
            }));
        }
    }
}
