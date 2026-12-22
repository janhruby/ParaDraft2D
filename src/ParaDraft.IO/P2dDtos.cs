using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.IO;

internal sealed class DocumentDto
{
    public int SchemaVersion { get; set; }
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DisplayUnit DefaultUnit { get; set; }
    public GridDto? Grid { get; set; }
    public List<LayerDto>? Layers { get; set; }
    public List<ParameterDto>? Parameters { get; set; }
    public List<EntityDto>? Entities { get; set; }
    public List<FeatureGroupDto>? FeatureGroups { get; set; }
    public List<ConstraintDto>? Constraints { get; set; }
    public List<AnnotationDto>? Annotations { get; set; }
    public List<ReferenceImageDto>? ReferenceImages { get; set; }
}

internal sealed class GridDto
{
    public double MajorStepMm { get; set; }
    public int Subdivisions { get; set; }
    public bool SnapEnabled { get; set; }
}

internal sealed class LayerDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsVisible { get; set; }
    public bool IsLocked { get; set; }
    public bool IsPrintable { get; set; }
    public bool IsCamExportable { get; set; }
    public string ColorHex { get; set; } = string.Empty;
    public double LineWidthMm { get; set; }
}

internal sealed class ParameterDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Expression { get; set; } = string.Empty;
    public double EvaluatedMm { get; set; }
    public string Comment { get; set; } = string.Empty;
}

internal sealed class EntityDto
{
    public string Type { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public Guid LayerId { get; set; }
    public bool IsConstruction { get; set; }
    public Guid? FeatureGroupId { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public bool? IsOrigin { get; set; }
    public Guid? StartPointId { get; set; }
    public Guid? EndPointId { get; set; }
    public Guid? CenterPointId { get; set; }
    public double? Radius { get; set; }
    public bool? IsCounterClockwise { get; set; }
}

internal sealed class FeatureGroupDto
{
    public string Type { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public List<Guid>? SourceEntityIds { get; set; }
    public List<Guid>? GeneratedEntityIds { get; set; }
    public Guid? MirrorLineId { get; set; }
    public double? DirectionX { get; set; }
    public double? DirectionY { get; set; }
    public int? Count { get; set; }
    public string? SpacingExpr { get; set; }
    public Guid? CenterPointId { get; set; }
    public string? TotalAngleExpr { get; set; }
    public bool? EqualSpacing { get; set; }
    public string? OffsetDistanceExpr { get; set; }
    public int? SideSign { get; set; }
}

internal sealed class DimensionFormatDto
{
    public DisplayUnit? DisplayUnitOverride { get; set; }
    public int DecimalPlaces { get; set; }
    public bool SuppressTrailingZeros { get; set; }
    public string Prefix { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public ToleranceMode ToleranceMode { get; set; }
    public double UpperToleranceMm { get; set; }
    public double LowerToleranceMm { get; set; }
    public bool ShowExpressionName { get; set; }
}

internal sealed class ConstraintDto
{
    public Guid Id { get; set; }
    public ConstraintKind Kind { get; set; }
    public List<Guid>? EntityIds { get; set; }
    public string? Expression { get; set; }
    public double Value { get; set; }
    public bool IsDriving { get; set; }
    public int? Sign { get; set; }
    public double? FixX { get; set; }
    public double? FixY { get; set; }
    public double LabelOffsetX { get; set; }
    public double LabelOffsetY { get; set; }
    public DimensionFormatDto? Format { get; set; }
}

internal sealed class Point2Dto
{
    public double X { get; set; }
    public double Y { get; set; }
}

internal sealed class AnnotationDto
{
    public string Type { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public Guid LayerId { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public string? Text { get; set; }
    public double? FontSizeMm { get; set; }
    public double? RotationDeg { get; set; }
    public TextAlignment? Alignment { get; set; }
    public bool? HasBorder { get; set; }
    public List<Point2Dto>? Points { get; set; }
    public Guid? TargetEntityId { get; set; }
    public bool? UseDotTerminator { get; set; }
    public Guid? TargetCurveId { get; set; }
    public double? GapMm { get; set; }
    public double? ExtensionMm { get; set; }
    public bool? ShowExtensionLines { get; set; }
    public Guid? FirstEntityId { get; set; }
    public Guid? SecondEntityId { get; set; }
    public List<Guid>? BoundaryEntityIds { get; set; }
    public HatchPattern? Pattern { get; set; }
    public double? Scale { get; set; }
    public double? AngleDeg { get; set; }
    public string? ColorHex { get; set; }
    public double? Opacity { get; set; }
}

internal sealed class ReferenceImageDto
{
    public Guid Id { get; set; }
    public Guid LayerId { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string? EmbeddedBase64 { get; set; }
    public double OriginX { get; set; }
    public double OriginY { get; set; }
    public double WidthMm { get; set; }
    public double HeightMm { get; set; }
    public double RotationDeg { get; set; }
    public double Opacity { get; set; }
    public bool IsLocked { get; set; }
}
