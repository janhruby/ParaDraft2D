namespace ParaDraft.Document;

public enum PaperStandardSize
{
    A4,
    A3,
    Letter,
    Tabloid,
    Custom
}

public enum SheetOrientation
{
    Portrait,
    Landscape
}

public sealed class TitleBlock
{
    public string Title { get; set; } = "Untitled";
    public string PartNumber { get; set; } = string.Empty;
    public string Revision { get; set; } = "A";
    public string Author { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public string Material { get; set; } = string.Empty;
    public string Units { get; set; } = "mm";
    public string SheetIndexText { get; set; } = "1 / 1";
}

public sealed class PaperSheet
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "Sheet 1";
    public PaperStandardSize StandardSize { get; set; } = PaperStandardSize.A4;
    public SheetOrientation Orientation { get; set; } = SheetOrientation.Landscape;
    public double WidthMm { get; set; } = 297.0;
    public double HeightMm { get; set; } = 210.0;
    public double OriginX { get; set; }
    public double OriginY { get; set; }
    public int ScaleNumerator { get; set; } = 1;
    public int ScaleDenominator { get; set; } = 1;
    public double MarginMm { get; set; } = 10.0;
    public TitleBlock TitleBlock { get; set; } = new();
}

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
