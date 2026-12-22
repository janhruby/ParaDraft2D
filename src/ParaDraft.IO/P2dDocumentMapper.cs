using ParaDraft.Document;

namespace ParaDraft.IO;

internal static class P2dDocumentMapper
{
    internal static DocumentDto ToDto(CadDocument d) => new()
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

    internal static CadDocument FromDto(DocumentDto dto)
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
}
