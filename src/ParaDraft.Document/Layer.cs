namespace ParaDraft.Document;

public sealed class Layer
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "0";
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; } = false;
    public bool IsPrintable { get; set; } = true;
    public bool IsCamExportable { get; set; } = true;
    public string ColorHex { get; set; } = "#E5E7EB";
    public double LineWidthMm { get; set; } = 0.25;
}
