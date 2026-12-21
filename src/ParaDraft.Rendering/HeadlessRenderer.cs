using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using SkiaSharp;

namespace ParaDraft.Rendering;

/// <summary>
/// Headless bitmap/PNG renderer for automated visual regression testing.
/// </summary>
public static class HeadlessRenderer
{
    public static SKBitmap RenderToBitmap(
        int width,
        int height,
        CadDocument document,
        SolveResult? solveResult,
        CameraState camera,
        RenderOptions options,
        Action<IRenderOverlay>? drawToolOverlay = null)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);
        using var canvas = new SKCanvas(bitmap);
        SkiaViewportRenderer.Render(canvas, width, height, document, solveResult, camera, options, drawToolOverlay);
        canvas.Flush();
        return bitmap;
    }

    public static byte[] RenderToPngBytes(
        int width,
        int height,
        CadDocument document,
        SolveResult? solveResult,
        CameraState camera,
        RenderOptions options,
        Action<IRenderOverlay>? drawToolOverlay = null)
    {
        using SKBitmap bitmap = RenderToBitmap(width, height, document, solveResult, camera, options, drawToolOverlay);
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
