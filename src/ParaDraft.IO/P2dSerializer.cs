using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.IO;

/// <summary>
/// Deterministic UTF-8 JSON serializer/deserializer for native .p2d (v1) CAD documents.
/// </summary>
public static class P2dSerializer
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var dto = ToDto(document);
        JsonNode? rootNode = JsonSerializer.SerializeToNode(dto, JsonOptions);
        if (rootNode is null)
        {
            throw new InvalidOperationException("Failed to serialize document.");
        }

        SortKeysRecursively(rootNode);

        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            rootNode.WriteTo(writer);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static CadDocument Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("Document JSON is empty.");
        }

        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Root JSON value must be an object.");
        }

        if (!root.TryGetProperty("schemaVersion", out JsonElement verEl) ||
            verEl.ValueKind != JsonValueKind.Number ||
            !verEl.TryGetInt32(out int schemaVersion))
        {
            throw new FormatException("Missing or invalid 'schemaVersion' property.");
        }

        if (schemaVersion != SupportedSchemaVersion)
        {
            throw new FormatException(
                $"Unsupported .p2d schemaVersion {schemaVersion}. Expected {SupportedSchemaVersion}.");
        }

        var dto = root.Deserialize<DocumentDto>(JsonOptions)
            ?? throw new FormatException("Failed to parse .p2d document.");

        return FromDto(dto);
    }

    public static void SaveToFile(CadDocument document, string filePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string json = Serialize(document);
        File.WriteAllText(filePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static CadDocument LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string json = File.ReadAllText(filePath, Encoding.UTF8);
        return Deserialize(json);
    }

    private static void SortKeysRecursively(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            var sorted = obj
                .Select(kvp => new KeyValuePair<string, JsonNode?>(kvp.Key, kvp.Value))
                .OrderBy(kvp => kvp.Key, StringComparer.Ordinal)
                .ToList();

            obj.Clear();
            foreach (var (key, val) in sorted)
            {
                if (val is not null)
                {
                    SortKeysRecursively(val);
                }
                obj[key] = val;
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (JsonNode? item in arr)
            {
                if (item is not null)
                {
                    SortKeysRecursively(item);
                }
            }
        }
    }

    private static DocumentDto ToDto(CadDocument d) => new()
    {
        SchemaVersion = d.SchemaVersion,
        Id = d.Id,
        Name = d.Name,
        DefaultUnit = d.DefaultUnit,
        Grid = new GridDto
        {
            MajorStepMm = d.Grid.MajorStepMm,
            Subdivisions = d.Grid.Subdivisions,
            SnapEnabled = d.Grid.SnapEnabled
        },
        Layers = d.Layers.Select(l => new LayerDto
        {
            Id = l.Id,
            Name = l.Name,
            IsVisible = l.IsVisible,
            IsLocked = l.IsLocked,
            IsPrintable = l.IsPrintable,
            IsCamExportable = l.IsCamExportable,
            ColorHex = l.ColorHex,
            LineWidthMm = l.LineWidthMm
        }).ToList(),
        Parameters = d.Parameters.Select(p => new ParameterDto
        {
            Id = p.Id,
            Name = p.Name,
            Expression = p.Expression,
            EvaluatedMm = p.EvaluatedMm,
            Comment = p.Comment
        }).ToList(),
        Entities = d.Entities.Select(ToEntityDto).ToList(),
        FeatureGroups = d.FeatureGroups.Select(ToFeatureGroupDto).ToList(),
        Constraints = d.Constraints.Select(c => new ConstraintDto
        {
            Id = c.Id,
            Kind = c.Kind,
            EntityIds = [.. c.EntityIds],
            Expression = c.Expression,
            Value = c.Value,
            IsDriving = c.IsDriving,
            Sign = c.Sign,
            FixX = c.FixX,
            FixY = c.FixY,
            LabelOffsetX = c.LabelOffsetX,
            LabelOffsetY = c.LabelOffsetY,
            Format = new DimensionFormatDto
            {
                DisplayUnitOverride = c.Format.DisplayUnitOverride,
                DecimalPlaces = c.Format.DecimalPlaces,
                SuppressTrailingZeros = c.Format.SuppressTrailingZeros,
                Prefix = c.Format.Prefix,
                Suffix = c.Format.Suffix,
                ToleranceMode = c.Format.ToleranceMode,
                UpperToleranceMm = c.Format.UpperToleranceMm,
                LowerToleranceMm = c.Format.LowerToleranceMm,
                ShowExpressionName = c.Format.ShowExpressionName
            }
        }).ToList(),
        Annotations = d.Annotations.Select(ToAnnotationDto).ToList(),
        Sheets = d.Sheets.Select(s => new SheetDto
        {
            Id = s.Id,
            Name = s.Name,
            StandardSize = s.StandardSize,
            Orientation = s.Orientation,
            WidthMm = s.WidthMm,
            HeightMm = s.HeightMm,
            OriginX = s.OriginX,
            OriginY = s.OriginY,
            ScaleNumerator = s.ScaleNumerator,
            ScaleDenominator = s.ScaleDenominator,
            MarginMm = s.MarginMm,
            TitleBlock = new TitleBlockDto
            {
                Title = s.TitleBlock.Title,
                PartNumber = s.TitleBlock.PartNumber,
                Revision = s.TitleBlock.Revision,
                Author = s.TitleBlock.Author,
                Date = s.TitleBlock.Date,
                Material = s.TitleBlock.Material,
                Units = s.TitleBlock.Units,
                SheetIndexText = s.TitleBlock.SheetIndexText
            }
        }).ToList(),
        ReferenceImages = d.ReferenceImages.Select(r => new ReferenceImageDto
        {
            Id = r.Id,
            LayerId = r.LayerId,
            FilePath = r.FilePath,
            EmbeddedBase64 = r.EmbeddedBase64,
            OriginX = r.OriginX,
            OriginY = r.OriginY,
            WidthMm = r.WidthMm,
            HeightMm = r.HeightMm,
            RotationDeg = r.RotationDeg,
            Opacity = r.Opacity,
            IsLocked = r.IsLocked
        }).ToList()
    };

    private static EntityDto ToEntityDto(SketchEntity entity) => entity switch
    {
        PointEntity p => new EntityDto
        {
            Type = "point",
            Id = p.Id,
            LayerId = p.LayerId,
            IsConstruction = p.IsConstruction,
            FeatureGroupId = p.FeatureGroupId,
            X = p.X,
            Y = p.Y,
            IsOrigin = p.IsOrigin
        },
        LineEntity l => new EntityDto
        {
            Type = "line",
            Id = l.Id,
            LayerId = l.LayerId,
            IsConstruction = l.IsConstruction,
            FeatureGroupId = l.FeatureGroupId,
            StartPointId = l.StartPointId,
            EndPointId = l.EndPointId
        },
        CircleEntity c => new EntityDto
        {
            Type = "circle",
            Id = c.Id,
            LayerId = c.LayerId,
            IsConstruction = c.IsConstruction,
            FeatureGroupId = c.FeatureGroupId,
            CenterPointId = c.CenterPointId,
            Radius = c.Radius
        },
        ArcEntity a => new EntityDto
        {
            Type = "arc",
            Id = a.Id,
            LayerId = a.LayerId,
            IsConstruction = a.IsConstruction,
            FeatureGroupId = a.FeatureGroupId,
            CenterPointId = a.CenterPointId,
            StartPointId = a.StartPointId,
            EndPointId = a.EndPointId,
            Radius = a.Radius,
            IsCounterClockwise = a.IsCounterClockwise
        },
        _ => throw new NotSupportedException($"Unsupported entity type '{entity.GetType().Name}'.")
    };

    private static FeatureGroupDto ToFeatureGroupDto(FeatureGroup group) => group switch
    {
        MirrorGroup m => new FeatureGroupDto
        {
            Type = "mirror",
            Id = m.Id,
            SourceEntityIds = [.. m.SourceEntityIds],
            GeneratedEntityIds = [.. m.GeneratedEntityIds],
            MirrorLineId = m.MirrorLineId
        },
        LinearPatternGroup lp => new FeatureGroupDto
        {
            Type = "linearPattern",
            Id = lp.Id,
            SourceEntityIds = [.. lp.SourceEntityIds],
            GeneratedEntityIds = [.. lp.GeneratedEntityIds],
            DirectionX = lp.DirectionX,
            DirectionY = lp.DirectionY,
            Count = lp.Count,
            SpacingExpr = lp.SpacingExpr
        },
        CircularPatternGroup cp => new FeatureGroupDto
        {
            Type = "circularPattern",
            Id = cp.Id,
            SourceEntityIds = [.. cp.SourceEntityIds],
            GeneratedEntityIds = [.. cp.GeneratedEntityIds],
            CenterPointId = cp.CenterPointId,
            Count = cp.Count,
            TotalAngleExpr = cp.TotalAngleExpr,
            EqualSpacing = cp.EqualSpacing
        },
        OffsetGroup og => new FeatureGroupDto
        {
            Type = "offset",
            Id = og.Id,
            SourceEntityIds = [.. og.SourceEntityIds],
            GeneratedEntityIds = [.. og.GeneratedEntityIds],
            OffsetDistanceExpr = og.OffsetDistanceExpr,
            SideSign = og.SideSign
        },
        _ => throw new NotSupportedException($"Unsupported feature group type '{group.GetType().Name}'.")
    };

    private static AnnotationDto ToAnnotationDto(AnnotationEntity annotation) => annotation switch
    {
        TextNote tn => new AnnotationDto
        {
            Type = "textNote",
            Id = tn.Id,
            LayerId = tn.LayerId,
            X = tn.X,
            Y = tn.Y,
            Text = tn.Text,
            FontSizeMm = tn.FontSizeMm,
            RotationDeg = tn.RotationDeg,
            Alignment = tn.Alignment,
            HasBorder = tn.HasBorder
        },
        LeaderCallout lc => new AnnotationDto
        {
            Type = "leaderCallout",
            Id = lc.Id,
            LayerId = lc.LayerId,
            Points = lc.Points.Select(p => new Point2Dto { X = p.X, Y = p.Y }).ToList(),
            TargetEntityId = lc.TargetEntityId,
            Text = lc.Text,
            FontSizeMm = lc.FontSizeMm,
            UseDotTerminator = lc.UseDotTerminator
        },
        CenterMark cm => new AnnotationDto
        {
            Type = "centerMark",
            Id = cm.Id,
            LayerId = cm.LayerId,
            TargetCurveId = cm.TargetCurveId,
            GapMm = cm.GapMm,
            ExtensionMm = cm.ExtensionMm,
            ShowExtensionLines = cm.ShowExtensionLines
        },
        CenterLine cl => new AnnotationDto
        {
            Type = "centerLine",
            Id = cl.Id,
            LayerId = cl.LayerId,
            FirstEntityId = cl.FirstEntityId,
            SecondEntityId = cl.SecondEntityId,
            ExtensionMm = cl.ExtensionMm
        },
        HatchRegion hr => new AnnotationDto
        {
            Type = "hatchRegion",
            Id = hr.Id,
            LayerId = hr.LayerId,
            BoundaryEntityIds = [.. hr.BoundaryEntityIds],
            Pattern = hr.Pattern,
            Scale = hr.Scale,
            AngleDeg = hr.AngleDeg,
            ColorHex = hr.ColorHex,
            Opacity = hr.Opacity
        },
        _ => throw new NotSupportedException($"Unsupported annotation type '{annotation.GetType().Name}'.")
    };

    private static CadDocument FromDto(DocumentDto dto)
    {
        var doc = new CadDocument
        {
            SchemaVersion = dto.SchemaVersion,
            Id = dto.Id,
            Name = dto.Name,
            DefaultUnit = dto.DefaultUnit,
            Grid = dto.Grid is null
                ? new GridSettings()
                : new GridSettings
                {
                    MajorStepMm = dto.Grid.MajorStepMm,
                    Subdivisions = dto.Grid.Subdivisions,
                    SnapEnabled = dto.Grid.SnapEnabled
                }
        };

        foreach (LayerDto l in dto.Layers ?? [])
        {
            doc.Layers.Add(new Layer
            {
                Id = l.Id,
                Name = l.Name,
                IsVisible = l.IsVisible,
                IsLocked = l.IsLocked,
                IsPrintable = l.IsPrintable,
                IsCamExportable = l.IsCamExportable,
                ColorHex = l.ColorHex,
                LineWidthMm = l.LineWidthMm
            });
        }

        foreach (ParameterDto p in dto.Parameters ?? [])
        {
            doc.Parameters.Add(new ParameterDefinition
            {
                Id = p.Id,
                Name = p.Name,
                Expression = p.Expression,
                EvaluatedMm = p.EvaluatedMm,
                Comment = p.Comment
            });
        }

        foreach (EntityDto e in dto.Entities ?? [])
        {
            doc.Entities.Add(FromEntityDto(e));
        }

        foreach (FeatureGroupDto fg in dto.FeatureGroups ?? [])
        {
            doc.FeatureGroups.Add(FromFeatureGroupDto(fg));
        }

        foreach (ConstraintDto c in dto.Constraints ?? [])
        {
            var cd = new ConstraintDefinition
            {
                Id = c.Id,
                Kind = c.Kind,
                Expression = c.Expression,
                Value = c.Value,
                IsDriving = c.IsDriving,
                Sign = c.Sign,
                FixX = c.FixX,
                FixY = c.FixY,
                LabelOffsetX = c.LabelOffsetX,
                LabelOffsetY = c.LabelOffsetY,
                Format = c.Format is null
                    ? new DimensionFormatSettings()
                    : new DimensionFormatSettings
                    {
                        DisplayUnitOverride = c.Format.DisplayUnitOverride,
                        DecimalPlaces = c.Format.DecimalPlaces,
                        SuppressTrailingZeros = c.Format.SuppressTrailingZeros,
                        Prefix = c.Format.Prefix,
                        Suffix = c.Format.Suffix,
                        ToleranceMode = c.Format.ToleranceMode,
                        UpperToleranceMm = c.Format.UpperToleranceMm,
                        LowerToleranceMm = c.Format.LowerToleranceMm,
                        ShowExpressionName = c.Format.ShowExpressionName
                    }
            };
            cd.EntityIds.AddRange(c.EntityIds ?? []);
            doc.Constraints.Add(cd);
        }

        foreach (AnnotationDto a in dto.Annotations ?? [])
        {
            doc.Annotations.Add(FromAnnotationDto(a));
        }

        foreach (SheetDto s in dto.Sheets ?? [])
        {
            doc.Sheets.Add(new PaperSheet
            {
                Id = s.Id,
                Name = s.Name,
                StandardSize = s.StandardSize,
                Orientation = s.Orientation,
                WidthMm = s.WidthMm,
                HeightMm = s.HeightMm,
                OriginX = s.OriginX,
                OriginY = s.OriginY,
                ScaleNumerator = s.ScaleNumerator,
                ScaleDenominator = s.ScaleDenominator,
                MarginMm = s.MarginMm,
                TitleBlock = s.TitleBlock is null
                    ? new TitleBlock()
                    : new TitleBlock
                    {
                        Title = s.TitleBlock.Title,
                        PartNumber = s.TitleBlock.PartNumber,
                        Revision = s.TitleBlock.Revision,
                        Author = s.TitleBlock.Author,
                        Date = s.TitleBlock.Date,
                        Material = s.TitleBlock.Material,
                        Units = s.TitleBlock.Units,
                        SheetIndexText = s.TitleBlock.SheetIndexText
                    }
            });
        }

        foreach (ReferenceImageDto r in dto.ReferenceImages ?? [])
        {
            doc.ReferenceImages.Add(new ReferenceImage
            {
                Id = r.Id,
                LayerId = r.LayerId,
                FilePath = r.FilePath,
                EmbeddedBase64 = r.EmbeddedBase64,
                OriginX = r.OriginX,
                OriginY = r.OriginY,
                WidthMm = r.WidthMm,
                HeightMm = r.HeightMm,
                RotationDeg = r.RotationDeg,
                Opacity = r.Opacity,
                IsLocked = r.IsLocked
            });
        }

        return doc;
    }

    private static SketchEntity FromEntityDto(EntityDto e) => e.Type switch
    {
        "point" => new PointEntity
        {
            Id = e.Id,
            LayerId = e.LayerId,
            IsConstruction = e.IsConstruction,
            FeatureGroupId = e.FeatureGroupId,
            X = e.X ?? 0.0,
            Y = e.Y ?? 0.0,
            IsOrigin = e.IsOrigin ?? false
        },
        "line" => new LineEntity
        {
            Id = e.Id,
            LayerId = e.LayerId,
            IsConstruction = e.IsConstruction,
            FeatureGroupId = e.FeatureGroupId,
            StartPointId = e.StartPointId ?? Guid.Empty,
            EndPointId = e.EndPointId ?? Guid.Empty
        },
        "circle" => new CircleEntity
        {
            Id = e.Id,
            LayerId = e.LayerId,
            IsConstruction = e.IsConstruction,
            FeatureGroupId = e.FeatureGroupId,
            CenterPointId = e.CenterPointId ?? Guid.Empty,
            Radius = e.Radius ?? 1.0
        },
        "arc" => new ArcEntity
        {
            Id = e.Id,
            LayerId = e.LayerId,
            IsConstruction = e.IsConstruction,
            FeatureGroupId = e.FeatureGroupId,
            CenterPointId = e.CenterPointId ?? Guid.Empty,
            StartPointId = e.StartPointId ?? Guid.Empty,
            EndPointId = e.EndPointId ?? Guid.Empty,
            Radius = e.Radius ?? 1.0,
            IsCounterClockwise = e.IsCounterClockwise ?? true
        },
        _ => throw new FormatException($"Unknown entity type '{e.Type}'.")
    };

    private static FeatureGroup FromFeatureGroupDto(FeatureGroupDto fg)
    {
        FeatureGroup group = fg.Type switch
        {
            "mirror" => new MirrorGroup
            {
                Id = fg.Id,
                MirrorLineId = fg.MirrorLineId ?? Guid.Empty
            },
            "linearPattern" => new LinearPatternGroup
            {
                Id = fg.Id,
                DirectionX = fg.DirectionX ?? 1.0,
                DirectionY = fg.DirectionY ?? 0.0,
                Count = fg.Count ?? 2,
                SpacingExpr = fg.SpacingExpr ?? "10 mm"
            },
            "circularPattern" => new CircularPatternGroup
            {
                Id = fg.Id,
                CenterPointId = fg.CenterPointId ?? Guid.Empty,
                Count = fg.Count ?? 4,
                TotalAngleExpr = fg.TotalAngleExpr ?? "360 deg",
                EqualSpacing = fg.EqualSpacing ?? true
            },
            "offset" => new OffsetGroup
            {
                Id = fg.Id,
                OffsetDistanceExpr = fg.OffsetDistanceExpr ?? "5 mm",
                SideSign = fg.SideSign ?? 1
            },
            _ => throw new FormatException($"Unknown featureGroup type '{fg.Type}'.")
        };

        group.SourceEntityIds.AddRange(fg.SourceEntityIds ?? []);
        group.GeneratedEntityIds.AddRange(fg.GeneratedEntityIds ?? []);
        return group;
    }

    private static AnnotationEntity FromAnnotationDto(AnnotationDto a)
    {
        switch (a.Type)
        {
            case "textNote":
                return new TextNote
                {
                    Id = a.Id,
                    LayerId = a.LayerId,
                    X = a.X ?? 0.0,
                    Y = a.Y ?? 0.0,
                    Text = a.Text ?? string.Empty,
                    FontSizeMm = a.FontSizeMm ?? 3.5,
                    RotationDeg = a.RotationDeg ?? 0.0,
                    Alignment = a.Alignment ?? TextAlignment.Left,
                    HasBorder = a.HasBorder ?? false
                };

            case "leaderCallout":
            {
                var lc = new LeaderCallout
                {
                    Id = a.Id,
                    LayerId = a.LayerId,
                    TargetEntityId = a.TargetEntityId,
                    Text = a.Text ?? string.Empty,
                    FontSizeMm = a.FontSizeMm ?? 3.5,
                    UseDotTerminator = a.UseDotTerminator ?? false
                };
                if (a.Points is not null)
                {
                    foreach (Point2Dto pt in a.Points)
                    {
                        lc.Points.Add((pt.X, pt.Y));
                    }
                }
                return lc;
            }

            case "centerMark":
                return new CenterMark
                {
                    Id = a.Id,
                    LayerId = a.LayerId,
                    TargetCurveId = a.TargetCurveId ?? Guid.Empty,
                    GapMm = a.GapMm ?? 1.0,
                    ExtensionMm = a.ExtensionMm ?? 2.5,
                    ShowExtensionLines = a.ShowExtensionLines ?? true
                };

            case "centerLine":
                return new CenterLine
                {
                    Id = a.Id,
                    LayerId = a.LayerId,
                    FirstEntityId = a.FirstEntityId ?? Guid.Empty,
                    SecondEntityId = a.SecondEntityId ?? Guid.Empty,
                    ExtensionMm = a.ExtensionMm ?? 2.5
                };

            case "hatchRegion":
            {
                var hr = new HatchRegion
                {
                    Id = a.Id,
                    LayerId = a.LayerId,
                    Pattern = a.Pattern ?? HatchPattern.Ansi31,
                    Scale = a.Scale ?? 1.0,
                    AngleDeg = a.AngleDeg ?? 45.0,
                    ColorHex = a.ColorHex ?? "#94A3B8",
                    Opacity = a.Opacity ?? 0.4
                };
                hr.BoundaryEntityIds.AddRange(a.BoundaryEntityIds ?? []);
                return hr;
            }

            default:
                throw new FormatException($"Unknown annotation type '{a.Type}'.");
        }
    }

    private sealed class DocumentDto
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
        public List<SheetDto>? Sheets { get; set; }
        public List<ReferenceImageDto>? ReferenceImages { get; set; }
    }

    private sealed class GridDto
    {
        public double MajorStepMm { get; set; }
        public int Subdivisions { get; set; }
        public bool SnapEnabled { get; set; }
    }

    private sealed class LayerDto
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

    private sealed class ParameterDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Expression { get; set; } = string.Empty;
        public double EvaluatedMm { get; set; }
        public string Comment { get; set; } = string.Empty;
    }

    private sealed class EntityDto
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

    private sealed class FeatureGroupDto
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

    private sealed class DimensionFormatDto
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

    private sealed class ConstraintDto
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

    private sealed class Point2Dto
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    private sealed class AnnotationDto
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

    private sealed class TitleBlockDto
    {
        public string Title { get; set; } = string.Empty;
        public string PartNumber { get; set; } = string.Empty;
        public string Revision { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string Material { get; set; } = string.Empty;
        public string Units { get; set; } = string.Empty;
        public string SheetIndexText { get; set; } = string.Empty;
    }

    private sealed class SheetDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public PaperStandardSize StandardSize { get; set; }
        public SheetOrientation Orientation { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public double OriginX { get; set; }
        public double OriginY { get; set; }
        public int ScaleNumerator { get; set; }
        public int ScaleDenominator { get; set; }
        public double MarginMm { get; set; }
        public TitleBlockDto? TitleBlock { get; set; }
    }

    private sealed class ReferenceImageDto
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
}
