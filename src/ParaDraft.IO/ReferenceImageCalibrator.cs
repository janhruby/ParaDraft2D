using ParaDraft.Core;
using ParaDraft.Document;
using SkiaSharp;

namespace ParaDraft.IO;

/// <summary>
/// Loads PNG/JPG reference image metadata and computes 2-point real-world scale calibration (SPEC 9.5).
/// </summary>
public static class ReferenceImageCalibrator
{
    public static ReferenceImage CreateFromBytes(
        byte[] imageBytes,
        Guid layerId,
        string fileName = "reference.png",
        double initialMmPerPixel = 1.0,
        double opacity = 0.5)
    {
        using var data = SKData.CreateCopy(imageBytes);
        using var codec = SKCodec.Create(data) ?? throw new FormatException("Unsupported or corrupt image data.");
        SKImageInfo info = codec.Info;

        return new ReferenceImage
        {
            LayerId = layerId,
            FilePath = fileName,
            EmbeddedBase64 = Convert.ToBase64String(imageBytes),
            OriginX = 0.0,
            OriginY = 0.0,
            WidthMm = info.Width * initialMmPerPixel,
            HeightMm = info.Height * initialMmPerPixel,
            Opacity = Math.Clamp(opacity, 0.1, 1.0)
        };
    }

    public static ReferenceImage CreateFromFile(string filePath, Guid layerId, double initialMmPerPixel = 1.0, double opacity = 0.5) =>
        CreateFromBytes(File.ReadAllBytes(filePath), layerId, Path.GetFileName(filePath), initialMmPerPixel, opacity);

    public static double CalibrateTwoPointScale(
        ReferenceImage image,
        Vec2 pickedPointA,
        Vec2 pickedPointB,
        double realDistanceMm)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (realDistanceMm <= Tolerances.GeoEps)
        {
            throw new ArgumentOutOfRangeException(nameof(realDistanceMm), "Real distance must be positive.");
        }

        double currentDist = pickedPointA.DistanceTo(pickedPointB);
        if (currentDist <= Tolerances.GeoEps)
        {
            throw new ArgumentException("Picked calibration points must be distinct.");
        }

        double factor = realDistanceMm / currentDist;
        image.WidthMm *= factor;
        image.HeightMm *= factor;
        return factor;
    }
}
