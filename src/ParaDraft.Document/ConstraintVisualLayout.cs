using ParaDraft.Core;
using ParaDraft.Solver;

namespace ParaDraft.Document;

public readonly record struct ConstraintBadgePlacement(
    ConstraintDefinition Constraint,
    string Glyph,
    double Left,
    double Top,
    double Width,
    double Height);

public readonly record struct DimensionVisualLayout(
    ConstraintDefinition Constraint,
    string FormattedText,
    Vec2 LabelScreen,
    double LabelLeft,
    double LabelTop,
    double LabelWidth,
    double LabelHeight,
    Vec2? DimLineStartScreen,
    Vec2? DimLineEndScreen,
    Vec2? Ext1StartScreen,
    Vec2? Ext2StartScreen);

/// <summary>
/// Shared screen-space layout and hit-testing for geometric constraint badges and dimensions.
/// Used identically by both Skia renderer and interactive selection/inspection tools.
/// </summary>
public static class ConstraintVisualLayout
{
    public static List<ConstraintBadgePlacement> ComputeBadgePlacements(
        CadDocument doc,
        CameraState camera,
        double width,
        double height)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var result = new List<ConstraintBadgePlacement>();
        var layersById = doc.Layers.ToDictionary(l => l.Id);
        var entitySlotCounts = new Dictionary<Guid, int>();

        foreach (ConstraintDefinition c in doc.Constraints)
        {
            if (c.IsDimensional || c.EntityIds.Count == 0) continue;

            string? glyph = c.Kind switch
            {
                ConstraintKind.Coincident => "Co",
                ConstraintKind.PointOnLine => "PL",
                ConstraintKind.PointOnCircle => "PC",
                ConstraintKind.Horizontal => "H",
                ConstraintKind.Vertical => "V",
                ConstraintKind.Parallel => "||",
                ConstraintKind.Perpendicular => "⊥",
                ConstraintKind.Tangent => "T",
                ConstraintKind.Equal => "=",
                ConstraintKind.Concentric => "◎",
                ConstraintKind.Midpoint => "M",
                ConstraintKind.Symmetric => "S",
                ConstraintKind.Fix => "Fix",
                _ => null
            };
            if (glyph is null) continue;

            SketchEntity? primary = doc.GetEntity(c.EntityIds[0]);
            if (primary is null) continue;
            if (layersById.TryGetValue(primary.LayerId, out Layer? layer) && !layer.IsVisible) continue;

            entitySlotCounts.TryGetValue(primary.Id, out int slot);
            entitySlotCounts[primary.Id] = slot + 1;

            Vec2 anchor = GetEntityAnchor(doc, primary);
            Vec2 s = camera.WorldToScreen(anchor, width, height);
            double badgeWidth = glyph.Length * 7.0 + 9.0;
            const double badgeHeight = 15.0;
            double left = s.X + 4.0 + slot * 24.0;
            double top = s.Y - 18.0;

            result.Add(new ConstraintBadgePlacement(c, glyph, left, top, badgeWidth, badgeHeight));
        }

        return result;
    }

    public static List<DimensionVisualLayout> ComputeDimensionLayouts(
        CadDocument doc,
        SolveResult? solveResult,
        CameraState camera,
        double width,
        double height)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var result = new List<DimensionVisualLayout>();
        double zoom = Math.Max(camera.ZoomPxPerMm, 0.1);
        double defaultOffsetMm = 24.0 / zoom;
        double textLiftMm = 5.0 / zoom;

        foreach (ConstraintDefinition c in doc.Constraints)
        {
            if (!c.IsDimensional || c.EntityIds.Count == 0) continue;

            Vec2? s1 = null;
            Vec2? s2 = null;
            Vec2? d1 = null;
            Vec2? d2 = null;
            Vec2 labelWorld;

            (PointEntity? p1, PointEntity? p2) = ResolveDimensionPoints(doc, c);
            if (p1 is not null && p2 is not null)
            {
                Vec2 w1 = new(p1.X, p1.Y);
                Vec2 w2 = new(p2.X, p2.Y);
                s1 = camera.WorldToScreen(w1, width, height);
                s2 = camera.WorldToScreen(w2, width, height);
                Vec2 offsetDir = (w2 - w1).Normalized().Perpendicular();
                if (offsetDir.LengthSquared < 1e-9)
                {
                    offsetDir = new Vec2(0.0, 1.0);
                }

                Vec2 off = new(c.LabelOffsetX, c.LabelOffsetY);
                if (off.LengthSquared < 1e-6)
                {
                    off = offsetDir * defaultOffsetMm;
                }

                d1 = camera.WorldToScreen(w1 + off, width, height);
                d2 = camera.WorldToScreen(w2 + off, width, height);
                labelWorld = Vec2.Lerp(w1, w2, 0.5) + off + new Vec2(0.0, textLiftMm);
            }
            else
            {
                Vec2 midWorld = GetDimensionMidpoint(doc, c);
                Vec2 off = new(c.LabelOffsetX, c.LabelOffsetY);
                if (off.LengthSquared < 1e-6)
                {
                    off = new Vec2(0.0, defaultOffsetMm);
                }

                labelWorld = midWorld + off;
            }

            Vec2 sLabel = camera.WorldToScreen(labelWorld, width, height);

            string formatted = DimensionFormatter.Format(c, doc, solveResult);
            double labelW = Math.Max(24.0, formatted.Length * 7.2 + 12.0);
            const double labelH = 18.0;
            double labelLeft = sLabel.X - labelW * 0.5;
            double labelTop = sLabel.Y - 13.5;

            result.Add(new DimensionVisualLayout(
                c,
                formatted,
                sLabel,
                labelLeft,
                labelTop,
                labelW,
                labelH,
                d1,
                d2,
                s1,
                s2));
        }

        return result;
    }

    public static Guid? HitTestConstraint(
        Vec2 screenPos,
        CadDocument doc,
        SolveResult? solveResult,
        CameraState camera,
        double width,
        double height,
        bool includeBadges = true)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (width <= 0 || height <= 0) return null;

        List<DimensionVisualLayout> dims = ComputeDimensionLayouts(doc, solveResult, camera, width, height);
        for (int i = dims.Count - 1; i >= 0; i--)
        {
            DimensionVisualLayout dim = dims[i];
            if (ContainsPoint(screenPos, dim.LabelLeft, dim.LabelTop, dim.LabelWidth, dim.LabelHeight, padPx: 3.0))
            {
                return dim.Constraint.Id;
            }

            if (dim.DimLineStartScreen is { } d1 && dim.DimLineEndScreen is { } d2 &&
                Geometry2D.DistancePointToSegment(screenPos, d1, d2) <= Tolerances.HitRadiusPx)
            {
                return dim.Constraint.Id;
            }
        }

        if (!includeBadges) return null;

        List<ConstraintBadgePlacement> badges = ComputeBadgePlacements(doc, camera, width, height);
        for (int i = badges.Count - 1; i >= 0; i--)
        {
            ConstraintBadgePlacement badge = badges[i];
            if (ContainsPoint(screenPos, badge.Left, badge.Top, badge.Width, badge.Height, padPx: 2.0))
            {
                return badge.Constraint.Id;
            }
        }

        return null;
    }

    public static Vec2 GetEntityAnchor(CadDocument doc, SketchEntity entity) => entity switch
    {
        PointEntity p => new Vec2(p.X, p.Y),
        LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b =>
            Vec2.Lerp(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y), 0.5),
        CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp =>
            new Vec2(cp.X + c.Radius, cp.Y),
        ArcEntity a when doc.GetPoint(a.StartPointId) is { } sp && doc.GetPoint(a.EndPointId) is { } ep =>
            Vec2.Lerp(new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y), 0.5),
        _ => Vec2.Zero
    };

    private static (PointEntity? P1, PointEntity? P2) ResolveDimensionPoints(CadDocument doc, ConstraintDefinition c)
    {
        if (c.EntityIds.Count >= 2 &&
            doc.GetPoint(c.EntityIds[0]) is { } p1 &&
            doc.GetPoint(c.EntityIds[1]) is { } p2)
        {
            return (p1, p2);
        }

        if (c.EntityIds.Count == 1 &&
            doc.GetEntity(c.EntityIds[0]) is LineEntity l &&
            doc.GetPoint(l.StartPointId) is { } la &&
            doc.GetPoint(l.EndPointId) is { } lb)
        {
            return (la, lb);
        }

        return (null, null);
    }

    private static Vec2 GetDimensionMidpoint(CadDocument doc, ConstraintDefinition c)
    {
        (PointEntity? p1, PointEntity? p2) = ResolveDimensionPoints(doc, c);
        if (p1 is not null && p2 is not null)
        {
            return Vec2.Lerp(new Vec2(p1.X, p1.Y), new Vec2(p2.X, p2.Y), 0.5);
        }

        SketchEntity? first = doc.GetEntity(c.EntityIds[0]);
        return first is not null ? GetEntityAnchor(doc, first) : Vec2.Zero;
    }

    private static bool ContainsPoint(Vec2 p, double left, double top, double width, double height, double padPx) =>
        p.X >= left - padPx &&
        p.X <= left + width + padPx &&
        p.Y >= top - padPx &&
        p.Y <= top + height + padPx;
}
