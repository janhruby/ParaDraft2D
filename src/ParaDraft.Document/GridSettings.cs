namespace ParaDraft.Document;

public sealed class GridSettings
{
    public double MajorStepMm { get; set; } = 10.0;
    public int Subdivisions { get; set; } = 5;
    public bool SnapEnabled { get; set; } = true;
}
