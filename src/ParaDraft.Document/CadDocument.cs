using ParaDraft.Core;

namespace ParaDraft.Document;

public sealed class CadDocument
{
    public int SchemaVersion { get; init; } = 1;
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled";
    public DisplayUnit DefaultUnit { get; set; } = DisplayUnit.Millimeters;
    public GridSettings Grid { get; set; } = new();
    public List<Layer> Layers { get; } = [];
    public List<ParameterDefinition> Parameters { get; } = [];
    public List<SketchEntity> Entities { get; } = [];
    public List<FeatureGroup> FeatureGroups { get; } = [];
    public List<ConstraintDefinition> Constraints { get; } = [];
    public List<AnnotationEntity> Annotations { get; } = [];
    public List<PaperSheet> Sheets { get; } = [];
    public List<ReferenceImage> ReferenceImages { get; } = [];

    public static CadDocument CreateDefault(string name = "Untitled")
    {
        var doc = new CadDocument { Name = name };
        var geometryLayer = new Layer
        {
            Name = "Geometry",
            ColorHex = "#E5E7EB",
            LineWidthMm = 0.25,
            IsCamExportable = true,
            IsPrintable = true
        };
        var dimensionsLayer = new Layer
        {
            Name = "Dimensions",
            ColorHex = "#60A5FA",
            LineWidthMm = 0.18,
            IsCamExportable = false,
            IsPrintable = true
        };
        var constructionLayer = new Layer
        {
            Name = "Construction",
            ColorHex = "#F59E0B",
            LineWidthMm = 0.18,
            IsCamExportable = false,
            IsPrintable = false
        };

        doc.Layers.Add(geometryLayer);
        doc.Layers.Add(dimensionsLayer);
        doc.Layers.Add(constructionLayer);

        doc.Entities.Add(new PointEntity
        {
            LayerId = geometryLayer.Id,
            X = 0.0,
            Y = 0.0,
            IsOrigin = true
        });

        return doc;
    }

    public PointEntity? GetPoint(Guid id) =>
        Entities.OfType<PointEntity>().FirstOrDefault(p => p.Id == id);

    public SketchEntity? GetEntity(Guid id) =>
        Entities.FirstOrDefault(e => e.Id == id);

    public Layer? GetLayer(Guid id) =>
        Layers.FirstOrDefault(l => l.Id == id);

    public ParameterDefinition? GetParameter(Guid id) =>
        Parameters.FirstOrDefault(p => p.Id == id);

    public ParameterDefinition? GetParameterByName(string name) =>
        Parameters.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
