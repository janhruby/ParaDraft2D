using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.IO;

public enum ExportPreset
{
    CamOnly,
    FullDrawing
}

public enum DxfTargetVersion
{
    AC1024,
    AC1032
}

public sealed record ExportOptions(
    ExportPreset Preset = ExportPreset.CamOnly,
    DxfTargetVersion DxfVersion = DxfTargetVersion.AC1024,
    bool SvgHairlineMode = false,
    double AutoFitMarginMm = 10.0,
    string? SheetName = null
);

internal static class ExportFilter
{
    public static List<SketchEntity> GetExportableEntities(CadDocument doc, ExportPreset preset)
    {
        var layersById = doc.Layers.ToDictionary(l => l.Id);
        var result = new List<SketchEntity>();

        foreach (SketchEntity entity in doc.Entities)
        {
            if (entity is PointEntity)
            {
                continue;
            }

            if (layersById.TryGetValue(entity.LayerId, out Layer? layer))
            {
                if (!layer.IsVisible) continue;
                if (preset == ExportPreset.CamOnly && (!layer.IsCamExportable || entity.IsConstruction)) continue;
                if (preset == ExportPreset.FullDrawing && !layer.IsPrintable) continue;
            }
            else if (preset == ExportPreset.CamOnly && entity.IsConstruction)
            {
                continue;
            }

            result.Add(entity);
        }

        return result;
    }

    public static BoundingBox2D ComputeBounds(CadDocument doc, IEnumerable<SketchEntity> entities)
    {
        BoundingBox2D box = BoundingBox2D.Empty;
        foreach (SketchEntity entity in entities)
        {
            switch (entity)
            {
                case LineEntity l when doc.GetPoint(l.StartPointId) is { } a && doc.GetPoint(l.EndPointId) is { } b:
                    box = box.Union(BoundingBox2D.FromPoints(new Vec2(a.X, a.Y), new Vec2(b.X, b.Y)));
                    break;
                case CircleEntity c when doc.GetPoint(c.CenterPointId) is { } cp:
                    box = box.Union(BoundingBox2D.FromCircle(new Vec2(cp.X, cp.Y), c.Radius));
                    break;
                case ArcEntity a when doc.GetPoint(a.CenterPointId) is { } cp &&
                                      doc.GetPoint(a.StartPointId) is { } sp &&
                                      doc.GetPoint(a.EndPointId) is { } ep:
                    box = box.Union(BoundingBox2D.FromArc(
                        new Vec2(cp.X, cp.Y), a.Radius,
                        new Vec2(sp.X, sp.Y), new Vec2(ep.X, ep.Y),
                        a.IsCounterClockwise));
                    break;
            }
        }
        return box.IsEmpty ? new BoundingBox2D(0, 0, 100, 100) : box;
    }
}
