namespace ParaDraft.Document;

public sealed class ReferenceImage
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LayerId { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string? EmbeddedBase64 { get; set; }
    public double OriginX { get; set; }
    public double OriginY { get; set; }
    public double WidthMm { get; set; } = 100.0;
    public double HeightMm { get; set; } = 100.0;
    public double RotationDeg { get; set; }
    public double Opacity { get; set; } = 0.5;
    public bool IsLocked { get; set; }
}
