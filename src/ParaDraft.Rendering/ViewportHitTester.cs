using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.Rendering;

/// <summary>
/// Spatial-index-backed pointer hit-testing and Window/Crossing box selection.
/// </summary>
public sealed class ViewportHitTester
{
    private readonly SpatialGridIndex<Guid> _spatialIndex = new(cellSizeMm: 40.0);

    public void RebuildIndex(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _spatialIndex.Clear();

        foreach (SketchEntity entity in document.Entities)
        {
            BoundingBox2D box = ComputeEntityBounds(document, entity);
            if (!box.IsEmpty)
            {
                _spatialIndex.Insert(entity.Id, box);
            }
        }
    }

    public Guid? HitTest(
        Vec2 screenPos,
        CameraState camera,
        double viewportWidth,
        double viewportHeight,
        CadDocument document,
        bool camViewOnly = false)
    {
        if (_spatialIndex.Count != document.Entities.Count)
        {
            RebuildIndex(document);
        }

        Vec2 worldPos = camera.ScreenToWorld(screenPos, viewportWidth, viewportHeight);
        double worldHitRadius = camera.ScreenLengthToWorld(Tolerances.HitRadiusPx);
        IReadOnlyList<Guid> candidates = _spatialIndex.QueryPoint(worldPos, worldHitRadius);

        var layersById = document.Layers.ToDictionary(l => l.Id);
        Guid? bestPointId = null;
        double bestPointDist = double.MaxValue;
        Guid? bestCurveId = null;
        double bestCurveDist = double.MaxValue;

        foreach (Guid id in candidates)
        {
            SketchEntity? entity = document.GetEntity(id);
            if (entity is null || !IsEntitySelectable(entity, layersById, camViewOnly))
            {
                continue;
            }

            if (entity is PointEntity pt)
            {
                double d = worldPos.DistanceTo(new Vec2(pt.X, pt.Y));
                if (d <= worldHitRadius && d < bestPointDist)
                {
                    bestPointDist = d;
                    bestPointId = pt.Id;
                }
            }
            else
            {
                double d = DistanceToCurve(document, entity, worldPos);
                if (d <= worldHitRadius && d < bestCurveDist)
                {
                    bestCurveDist = d;
                    bestCurveId = entity.Id;
                }
            }
        }

        return bestPointId ?? bestCurveId;
    }

    public IReadOnlyList<Guid> SelectByBox(
        Vec2 screenStart,
        Vec2 screenEnd,
        CameraState camera,
        double viewportWidth,
        double viewportHeight,
        CadDocument document,
        bool camViewOnly = false)
    {
        if (_spatialIndex.Count != document.Entities.Count)
        {
            RebuildIndex(document);
        }

        bool isWindowMode = screenEnd.X >= screenStart.X;
        Vec2 w1 = camera.ScreenToWorld(screenStart, viewportWidth, viewportHeight);
        Vec2 w2 = camera.ScreenToWorld(screenEnd, viewportWidth, viewportHeight);
        var box = new BoundingBox2D(
            Math.Min(w1.X, w2.X),
            Math.Min(w1.Y, w2.Y),
            Math.Max(w1.X, w2.X),
            Math.Max(w1.Y, w2.Y));

        var layersById = document.Layers.ToDictionary(l => l.Id);
        IReadOnlyList<Guid> candidates = _spatialIndex.Query(box);
        var selected = new List<Guid>();

        foreach (Guid id in candidates)
        {
            SketchEntity? entity = document.GetEntity(id);
            if (entity is null || !IsEntitySelectable(entity, layersById, camViewOnly))
            {
                continue;
            }
            if (entity is PointEntity p && p.IsOrigin)
            {
                continue;
            }

            BoundingBox2D entityBox = ComputeEntityBounds(document, entity);
            if (entityBox.IsEmpty)
            {
                continue;
            }

            if (isWindowMode)
            {
                if (box.Contains(entityBox))
                {
                    selected.Add(entity.Id);
                }
            }
            else
            {
                if (DoesEntityIntersectBox(document, entity, box))
                {
                    selected.Add(entity.Id);
                }
            }
        }

        return selected;
    }

    public static BoundingBox2D ComputeEntityBounds(CadDocument doc, SketchEntity entity)
    {
        switch (entity)
        {
            case PointEntity p:
                return BoundingBox2D.FromPoint(new Vec2(p.X, p.Y));

            case LineEntity l:
            {
                PointEntity? a = doc.GetPoint(l.StartPointId);
                PointEntity? b = doc.GetPoint(l.EndPointId);
                return a is not null && b is not null
                    ? BoundingBox2D.FromPoints(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y))
                    : BoundingBox2D.Empty;
            }

            case CircleEntity c:
            {
                PointEntity? center = doc.GetPoint(c.CenterPointId);
                return center is not null
                    ? BoundingBox2D.FromCircle(new Vec2(center.X, center.Y), c.Radius)
                    : BoundingBox2D.Empty;
            }

            case ArcEntity a:
            {
                PointEntity? center = doc.GetPoint(a.CenterPointId);
                PointEntity? start = doc.GetPoint(a.StartPointId);
                PointEntity? end = doc.GetPoint(a.EndPointId);
                return center is not null && start is not null && end is not null
                    ? BoundingBox2D.FromArc(
                        new Vec2(center.X, center.Y),
                        a.Radius,
                        new Vec2(start.X, start.Y),
                        new Vec2(end.X, end.Y),
                        a.IsCounterClockwise)
                    : BoundingBox2D.Empty;
            }

            default:
                return BoundingBox2D.Empty;
        }
    }

    private static bool IsEntitySelectable(
        SketchEntity entity,
        Dictionary<Guid, Layer> layersById,
        bool camViewOnly)
    {
        if (layersById.TryGetValue(entity.LayerId, out Layer? layer))
        {
            if (!layer.IsVisible || layer.IsLocked)
            {
                return false;
            }
            if (camViewOnly && (!layer.IsCamExportable || entity.IsConstruction))
            {
                return false;
            }
        }
        return true;
    }

    private static double DistanceToCurve(CadDocument doc, SketchEntity entity, Vec2 p)
    {
        switch (entity)
        {
            case LineEntity l:
            {
                PointEntity? a = doc.GetPoint(l.StartPointId);
                PointEntity? b = doc.GetPoint(l.EndPointId);
                return a is not null && b is not null
                    ? Geometry2D.DistancePointToSegment(p, new Vec2(a.X, a.Y), new Vec2(b.X, b.Y))
                    : double.MaxValue;
            }
            case CircleEntity c:
            {
                PointEntity? center = doc.GetPoint(c.CenterPointId);
                return center is not null
                    ? Geometry2D.DistancePointToCircle(p, new Vec2(center.X, center.Y), c.Radius)
                    : double.MaxValue;
            }
            case ArcEntity a:
            {
                PointEntity? center = doc.GetPoint(a.CenterPointId);
                PointEntity? start = doc.GetPoint(a.StartPointId);
                PointEntity? end = doc.GetPoint(a.EndPointId);
                return center is not null && start is not null && end is not null
                    ? Geometry2D.DistancePointToArc(
                        p,
                        new Vec2(center.X, center.Y),
                        a.Radius,
                        new Vec2(start.X, start.Y),
                        new Vec2(end.X, end.Y),
                        a.IsCounterClockwise)
                    : double.MaxValue;
            }
            default:
                return double.MaxValue;
        }
    }

    private static bool DoesEntityIntersectBox(CadDocument doc, SketchEntity entity, BoundingBox2D box)
    {
        switch (entity)
        {
            case PointEntity p:
                return box.Contains(new Vec2(p.X, p.Y));

            case LineEntity l:
            {
                PointEntity? aPt = doc.GetPoint(l.StartPointId);
                PointEntity? bPt = doc.GetPoint(l.EndPointId);
                if (aPt is null || bPt is null) return false;
                var a = new Vec2(aPt.X, aPt.Y);
                var b = new Vec2(bPt.X, bPt.Y);
                if (box.Contains(a) || box.Contains(b)) return true;

                var c0 = new Vec2(box.MinX, box.MinY);
                var c1 = new Vec2(box.MaxX, box.MinY);
                var c2 = new Vec2(box.MaxX, box.MaxY);
                var c3 = new Vec2(box.MinX, box.MaxY);
                return Geometry2D.IntersectSegments(a, b, c0, c1, out _) ||
                       Geometry2D.IntersectSegments(a, b, c1, c2, out _) ||
                       Geometry2D.IntersectSegments(a, b, c2, c3, out _) ||
                       Geometry2D.IntersectSegments(a, b, c3, c0, out _);
            }

            case CircleEntity c:
            {
                PointEntity? centerPt = doc.GetPoint(c.CenterPointId);
                if (centerPt is null) return false;
                var center = new Vec2(centerPt.X, centerPt.Y);
                if (box.Contains(BoundingBox2D.FromCircle(center, c.Radius))) return true;
                double clampedX = Math.Clamp(center.X, box.MinX, box.MaxX);
                double clampedY = Math.Clamp(center.Y, box.MinY, box.MaxY);
                double minDist = center.DistanceTo(new Vec2(clampedX, clampedY));
                double maxCornerDist = new[]
                {
                    center.DistanceTo(new Vec2(box.MinX, box.MinY)),
                    center.DistanceTo(new Vec2(box.MaxX, box.MinY)),
                    center.DistanceTo(new Vec2(box.MaxX, box.MaxY)),
                    center.DistanceTo(new Vec2(box.MinX, box.MaxY))
                }.Max();
                return minDist <= c.Radius && maxCornerDist >= c.Radius;
            }

            case ArcEntity a:
            {
                BoundingBox2D arcBox = ComputeEntityBounds(doc, a);
                if (!arcBox.Intersects(box)) return false;
                PointEntity? centerPt = doc.GetPoint(a.CenterPointId);
                PointEntity? sPt = doc.GetPoint(a.StartPointId);
                PointEntity? ePt = doc.GetPoint(a.EndPointId);
                if (centerPt is null || sPt is null || ePt is null) return false;
                var s = new Vec2(sPt.X, sPt.Y);
                var e = new Vec2(ePt.X, ePt.Y);
                if (box.Contains(s) || box.Contains(e)) return true;
                var c = new Vec2(centerPt.X, centerPt.Y);
                var b0 = new Vec2(box.MinX, box.MinY);
                var b1 = new Vec2(box.MaxX, box.MinY);
                var b2 = new Vec2(box.MaxX, box.MaxY);
                var b3 = new Vec2(box.MinX, box.MaxY);
                return Geometry2D.IntersectSegmentArc(b0, b1, c, a.Radius, s, e, a.IsCounterClockwise).Count > 0 ||
                       Geometry2D.IntersectSegmentArc(b1, b2, c, a.Radius, s, e, a.IsCounterClockwise).Count > 0 ||
                       Geometry2D.IntersectSegmentArc(b2, b3, c, a.Radius, s, e, a.IsCounterClockwise).Count > 0 ||
                       Geometry2D.IntersectSegmentArc(b3, b0, c, a.Radius, s, e, a.IsCounterClockwise).Count > 0;
            }

            default:
                return false;
        }
    }
}
