using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using ParaDraft.Core;
using ParaDraft.Document;
using CadDoc = ParaDraft.Document.CadDocument;
using DxfDoc = ACadSharp.CadDocument;

namespace ParaDraft.IO;

/// <summary>
/// Imports DXF entities (LINE, CIRCLE, ARC, LWPOLYLINE, POLYLINE, MTEXT) via ACadSharp into CadDocument (SPEC 9.5).
/// </summary>
public static class DxfImporter
{
    public static CadDoc ImportFromFile(string filePath, bool mergeCoincidentEndpoints = true)
    {
        using FileStream fs = File.OpenRead(filePath);
        return ImportFromStream(fs, Path.GetFileNameWithoutExtension(filePath), mergeCoincidentEndpoints);
    }

    public static CadDoc ImportFromBytes(byte[] dxfBytes, string name = "Imported DXF", bool mergeCoincidentEndpoints = true)
    {
        using var ms = new MemoryStream(dxfBytes);
        return ImportFromStream(ms, name, mergeCoincidentEndpoints);
    }

    public static CadDoc ImportFromStream(Stream stream, string name = "Imported DXF", bool mergeCoincidentEndpoints = true)
    {
        DxfDoc dxfDoc = DxfReader.Read(stream);
        double unitToMm = GetScaleToMm(dxfDoc.Header.InsUnits);

        var doc = CadDoc.CreateDefault(name);
        Guid defaultLayerId = doc.Layers[0].Id;
        var layersByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (Layer l in doc.Layers)
        {
            layersByName[l.Name] = l.Id;
        }

        var mergedPoints = new List<PointEntity>();

        PointEntity GetOrCreatePoint(Guid layerId, double x, double y)
        {
            if (mergeCoincidentEndpoints)
            {
                foreach (PointEntity existing in mergedPoints)
                {
                    if (Math.Abs(existing.X - x) <= Tolerances.MergePointEps &&
                        Math.Abs(existing.Y - y) <= Tolerances.MergePointEps)
                    {
                        return existing;
                    }
                }
            }
            var pt = new PointEntity { LayerId = layerId, X = x, Y = y };
            mergedPoints.Add(pt);
            doc.Entities.Add(pt);
            return pt;
        }

        Guid ResolveLayer(Entity entity)
        {
            string layerName = entity.Layer?.Name ?? "Geometry";
            if (layersByName.TryGetValue(layerName, out Guid id))
            {
                return id;
            }
            var newLayer = new Layer { Name = layerName };
            doc.Layers.Add(newLayer);
            layersByName[layerName] = newLayer.Id;
            return newLayer.Id;
        }

        foreach (Entity entity in dxfDoc.Entities)
        {
            Guid layerId = ResolveLayer(entity);
            switch (entity)
            {
                case Line line:
                {
                    PointEntity s = GetOrCreatePoint(layerId, line.StartPoint.X * unitToMm, line.StartPoint.Y * unitToMm);
                    PointEntity e = GetOrCreatePoint(layerId, line.EndPoint.X * unitToMm, line.EndPoint.Y * unitToMm);
                    doc.Entities.Add(new LineEntity { LayerId = layerId, StartPointId = s.Id, EndPointId = e.Id });
                    break;
                }

                case Arc arc:
                {
                    double cx = arc.Center.X * unitToMm;
                    double cy = arc.Center.Y * unitToMm;
                    double r = arc.Radius * unitToMm;
                    PointEntity c = GetOrCreatePoint(layerId, cx, cy);
                    PointEntity s = GetOrCreatePoint(layerId, cx + r * Math.Cos(arc.StartAngle), cy + r * Math.Sin(arc.StartAngle));
                    PointEntity e = GetOrCreatePoint(layerId, cx + r * Math.Cos(arc.EndAngle), cy + r * Math.Sin(arc.EndAngle));
                    doc.Entities.Add(new ArcEntity
                    {
                        LayerId = layerId,
                        CenterPointId = c.Id,
                        StartPointId = s.Id,
                        EndPointId = e.Id,
                        Radius = r,
                        IsCounterClockwise = true
                    });
                    break;
                }

                case Circle circle:
                {
                    PointEntity c = GetOrCreatePoint(layerId, circle.Center.X * unitToMm, circle.Center.Y * unitToMm);
                    doc.Entities.Add(new CircleEntity
                    {
                        LayerId = layerId,
                        CenterPointId = c.Id,
                        Radius = circle.Radius * unitToMm
                    });
                    break;
                }

                case LwPolyline lwPoly when lwPoly.Vertices.Count >= 2:
                    AddPolylineVertices(
                        lwPoly.Vertices.Select(v => (new Vec2(v.Location.X * unitToMm, v.Location.Y * unitToMm), v.Bulge)).ToList(),
                        lwPoly.IsClosed,
                        layerId,
                        doc,
                        GetOrCreatePoint);
                    break;

                case MText mtext:
                    doc.Annotations.Add(new TextNote
                    {
                        LayerId = layerId,
                        X = mtext.InsertPoint.X * unitToMm,
                        Y = mtext.InsertPoint.Y * unitToMm,
                        Text = mtext.Value,
                        FontSizeMm = Math.Max(1.0, mtext.Height * unitToMm)
                    });
                    break;
            }
        }

        return doc;
    }

    private static void AddPolylineVertices(
        List<(Vec2 Pos, double Bulge)> vertices,
        bool isClosed,
        Guid layerId,
        CadDoc doc,
        Func<Guid, double, double, PointEntity> getPoint)
    {
        int segCount = isClosed ? vertices.Count : vertices.Count - 1;
        for (int i = 0; i < segCount; i++)
        {
            var (p0, bulge) = vertices[i];
            Vec2 p1 = vertices[(i + 1) % vertices.Count].Pos;
            if (p0.DistanceTo(p1) <= Tolerances.GeoEps) continue;

            if (Math.Abs(bulge) <= 1e-6)
            {
                PointEntity s = getPoint(layerId, p0.X, p0.Y);
                PointEntity e = getPoint(layerId, p1.X, p1.Y);
                doc.Entities.Add(new LineEntity { LayerId = layerId, StartPointId = s.Id, EndPointId = e.Id });
            }
            else
            {
                // Convert bulge = tan(sweep / 4) to center & radius
                double theta = 4.0 * Math.Atan(bulge);
                Vec2 chord = p1 - p0;
                double d = chord.Length;
                double radius = Math.Abs(d / (2.0 * Math.Sin(theta * 0.5)));
                Vec2 mid = Vec2.Lerp(p0, p1, 0.5);
                Vec2 perp = chord.Normalized().Perpendicular();
                double h = radius * Math.Cos(theta * 0.5);
                Vec2 center = bulge > 0 ? mid + perp * h : mid - perp * h;

                PointEntity c = getPoint(layerId, center.X, center.Y);
                PointEntity s = getPoint(layerId, p0.X, p0.Y);
                PointEntity e = getPoint(layerId, p1.X, p1.Y);
                doc.Entities.Add(new ArcEntity
                {
                    LayerId = layerId,
                    CenterPointId = c.Id,
                    StartPointId = s.Id,
                    EndPointId = e.Id,
                    Radius = radius,
                    IsCounterClockwise = bulge > 0
                });
            }
        }
    }

    private static double GetScaleToMm(UnitsType units) => units switch
    {
        UnitsType.Inches => 25.4,
        UnitsType.Feet => 304.8,
        UnitsType.Centimeters => 10.0,
        UnitsType.Meters => 1000.0,
        _ => 1.0
    };
}
