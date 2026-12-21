using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using CSMath;
using ParaDraft.Core;
using ParaDraft.Document;
using CadDoc = ParaDraft.Document.CadDocument;
using DxfDoc = ACadSharp.CadDocument;
using DxfLayer = ACadSharp.Tables.Layer;

namespace ParaDraft.IO;

/// <summary>
/// Exports CadDocument to native AutoCAD DXF (AC1024/AC1032) via ACadSharp with true arcs and circles (SPEC 9.2).
/// </summary>
public static class DxfExporter
{
    public static byte[] ExportBytes(CadDoc document, ExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new ExportOptions();

        var dxfDoc = new DxfDoc
        {
            Header =
            {
                Version = options.DxfVersion == DxfTargetVersion.AC1032
                    ? ACadVersion.AC1032
                    : ACadVersion.AC1024,
                InsUnits = MapUnits(document.DefaultUnit)
            }
        };

        var dxfLayers = new Dictionary<Guid, DxfLayer>();
        foreach (Layer layer in document.Layers)
        {
            if (options.Preset == ExportPreset.CamOnly && (!layer.IsVisible || !layer.IsCamExportable))
            {
                continue;
            }

            DxfLayer? existing = dxfDoc.Layers.FirstOrDefault(
                l => string.Equals(l.Name, layer.Name, StringComparison.OrdinalIgnoreCase));
            DxfLayer dxfLayer = existing ?? new DxfLayer(layer.Name);
            dxfLayer.Color = ParseAciOrTrueColor(layer.ColorHex);
            dxfLayer.IsOn = layer.IsVisible;
            if (existing is null)
            {
                dxfDoc.Layers.Add(dxfLayer);
            }
            dxfLayers[layer.Id] = dxfLayer;
        }

        List<SketchEntity> entities = ExportFilter.GetExportableEntities(document, options.Preset);
        foreach (SketchEntity entity in entities)
        {
            DxfLayer targetLayer = dxfLayers.TryGetValue(entity.LayerId, out DxfLayer? dl)
                ? dl
                : dxfDoc.Layers["0"];

            switch (entity)
            {
                case LineEntity l when document.GetPoint(l.StartPointId) is { } a && document.GetPoint(l.EndPointId) is { } b:
                    dxfDoc.Entities.Add(new ACadSharp.Entities.Line(new XYZ(a.X, a.Y, 0), new XYZ(b.X, b.Y, 0))
                    {
                        Layer = targetLayer
                    });
                    break;

                case CircleEntity c when document.GetPoint(c.CenterPointId) is { } cp:
                    dxfDoc.Entities.Add(new ACadSharp.Entities.Circle
                    {
                        Center = new XYZ(cp.X, cp.Y, 0),
                        Radius = c.Radius,
                        Layer = targetLayer
                    });
                    break;

                case ArcEntity arc when document.GetPoint(arc.CenterPointId) is { } cp &&
                                        document.GetPoint(arc.StartPointId) is { } sp &&
                                        document.GetPoint(arc.EndPointId) is { } ep:
                {
                    double startRad = UnitConverter.NormalizeAngleZeroToTwoPi(Math.Atan2(sp.Y - cp.Y, sp.X - cp.X));
                    double endRad = UnitConverter.NormalizeAngleZeroToTwoPi(Math.Atan2(ep.Y - cp.Y, ep.X - cp.X));
                    if (!arc.IsCounterClockwise)
                    {
                        (startRad, endRad) = (endRad, startRad);
                    }

                    dxfDoc.Entities.Add(new ACadSharp.Entities.Arc
                    {
                        Center = new XYZ(cp.X, cp.Y, 0),
                        Radius = arc.Radius,
                        StartAngle = startRad,
                        EndAngle = endRad,
                        Layer = targetLayer
                    });
                    break;
                }
            }
        }

        if (options.Preset == ExportPreset.FullDrawing)
        {
            ExportAnnotations(document, dxfDoc, dxfLayers);
        }

        using var ms = new MemoryStream();
        using (var writer = new DxfWriter(ms, dxfDoc, binary: false))
        {
            writer.Write();
        }
        return ms.ToArray();
    }

    public static void ExportToFile(CadDoc document, string filePath, ExportOptions? options = null)
    {
        byte[] bytes = ExportBytes(document, options);
        File.WriteAllBytes(filePath, bytes);
    }

    private static void ExportAnnotations(CadDoc doc, DxfDoc dxfDoc, Dictionary<Guid, DxfLayer> dxfLayers)
    {
        var layersById = doc.Layers.ToDictionary(l => l.Id);
        foreach (AnnotationEntity ann in doc.Annotations)
        {
            if (layersById.TryGetValue(ann.LayerId, out Layer? l) && (!l.IsVisible || !l.IsPrintable))
            {
                continue;
            }
            DxfLayer targetLayer = dxfLayers.TryGetValue(ann.LayerId, out DxfLayer? dl)
                ? dl
                : dxfDoc.Layers["0"];

            switch (ann)
            {
                case TextNote note:
                    dxfDoc.Entities.Add(new ACadSharp.Entities.MText
                    {
                        InsertPoint = new XYZ(note.X, note.Y, 0),
                        Value = note.Text,
                        Height = note.FontSizeMm,
                        Layer = targetLayer
                    });
                    break;

                case LeaderCallout leader when leader.Points.Count >= 2:
                    for (int i = 0; i < leader.Points.Count - 1; i++)
                    {
                        dxfDoc.Entities.Add(new ACadSharp.Entities.Line(
                            new XYZ(leader.Points[i].X, leader.Points[i].Y, 0),
                            new XYZ(leader.Points[i + 1].X, leader.Points[i + 1].Y, 0))
                        {
                            Layer = targetLayer
                        });
                    }
                    dxfDoc.Entities.Add(new ACadSharp.Entities.MText
                    {
                        InsertPoint = new XYZ(leader.Points[^1].X + 1.0, leader.Points[^1].Y, 0),
                        Value = leader.Text,
                        Height = leader.FontSizeMm,
                        Layer = targetLayer
                    });
                    break;

                case HatchRegion hatch:
                    HatchGeometry geom = HatchLoopResolver.Resolve(doc, hatch);
                    foreach (var (s, e) in geom.PatternLines)
                    {
                        dxfDoc.Entities.Add(new ACadSharp.Entities.Line(new XYZ(s.X, s.Y, 0), new XYZ(e.X, e.Y, 0))
                        {
                            Layer = targetLayer
                        });
                    }
                    break;
            }
        }
    }

    private static UnitsType MapUnits(DisplayUnit unit) => unit switch
    {
        DisplayUnit.Millimeters => UnitsType.Millimeters,
        DisplayUnit.Centimeters => UnitsType.Centimeters,
        DisplayUnit.Meters => UnitsType.Meters,
        DisplayUnit.Inches => UnitsType.Inches,
        DisplayUnit.Feet => UnitsType.Feet,
        _ => UnitsType.Millimeters
    };

    private static Color ParseAciOrTrueColor(string hex)
    {
        if (!string.IsNullOrWhiteSpace(hex) && hex.StartsWith('#') && hex.Length == 7 &&
            byte.TryParse(hex.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
            byte.TryParse(hex.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
            byte.TryParse(hex.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            return new Color(r, g, b);
        }
        return Color.ByLayer;
    }
}
