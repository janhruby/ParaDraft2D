using ParaDraft.Document;
using ParaDraft.Solver;
using Shouldly;
using Xunit;

namespace ParaDraft.IO.Tests;

public class P2dSerializerTests
{
    [Fact]
    public void SaveLoadAndResolve_FullParametricDocument_ProducesIdenticalCoordinatesWithin1e12()
    {
        var doc = CadDocument.CreateDefault("FlangePlate");
        Guid geomLayer = doc.Layers[0].Id;
        var dimensionsLayer = new Layer { Name = "Dimensions", ColorHex = "#60A5FA", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = true };
        doc.Layers.Add(dimensionsLayer);
        Guid dimLayer = dimensionsLayer.Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        var pW = new ParameterDefinition { Name = "plate_w", Expression = "100 mm", Comment = "Width" };
        var pR = new ParameterDefinition { Name = "hole_r", Expression = "plate_w / 10", Comment = "Center hole" };
        doc.Parameters.AddRange([pW, pR]);

        var p1 = new PointEntity { LayerId = geomLayer, X = 100.0, Y = 0.0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 100.0, Y = 50.0 };
        var p3 = new PointEntity { LayerId = geomLayer, X = 0.0, Y = 50.0 };
        var pCenter = new PointEntity { LayerId = geomLayer, X = 50.0, Y = 25.0 };
        var pArcS = new PointEntity { LayerId = geomLayer, X = 60.0, Y = 25.0 };
        var pArcE = new PointEntity { LayerId = geomLayer, X = 50.0, Y = 35.0 };

        var l0 = new LineEntity { LayerId = geomLayer, StartPointId = origin.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = geomLayer, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = geomLayer, StartPointId = p3.Id, EndPointId = origin.Id };
        var circle = new CircleEntity { LayerId = geomLayer, CenterPointId = pCenter.Id, Radius = 10.0 };
        var arc = new ArcEntity
        {
            LayerId = geomLayer,
            CenterPointId = pCenter.Id,
            StartPointId = pArcS.Id,
            EndPointId = pArcE.Id,
            Radius = 10.0,
            IsCounterClockwise = true
        };
        doc.Entities.AddRange([p1, p2, p3, pCenter, pArcS, pArcE, l0, l1, l2, l3, circle, arc]);

        doc.Constraints.AddRange([
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } },
            new ConstraintDefinition
            {
                Kind = ConstraintKind.Distance,
                EntityIds = { origin.Id, p1.Id },
                Expression = "plate_w",
                IsDriving = true,
                Format = new DimensionFormatSettings { DecimalPlaces = 2, ToleranceMode = ToleranceMode.Symmetric, UpperToleranceMm = 0.05 }
            },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { p1.Id, p2.Id }, Expression = "50 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, pCenter.Id }, Expression = "plate_w / 2", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, pCenter.Id }, Expression = "25 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Radius, EntityIds = { circle.Id }, Expression = "hole_r", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Equal, EntityIds = { circle.Id, arc.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { pCenter.Id, pArcS.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { pCenter.Id, pArcE.Id } }
        ]);

        doc.FeatureGroups.Add(new OffsetGroup
        {
            SourceEntityIds = { l0.Id },
            GeneratedEntityIds = { l2.Id },
            OffsetDistanceExpr = "50 mm",
            SideSign = 1
        });

        doc.Annotations.AddRange([
            new TextNote { LayerId = dimLayer, X = 10, Y = 60, Text = "NOTE 1", Alignment = TextAlignment.Center, HasBorder = true },
            new LeaderCallout { LayerId = dimLayer, Points = { (50, 25), (70, 40) }, TargetEntityId = circle.Id, Text = "THRU HOLE" },
            new CenterMark { LayerId = dimLayer, TargetCurveId = circle.Id },
            new CenterLine { LayerId = dimLayer, FirstEntityId = l0.Id, SecondEntityId = l2.Id },
            new HatchRegion { LayerId = dimLayer, BoundaryEntityIds = { l0.Id, l1.Id, l2.Id, l3.Id }, Pattern = HatchPattern.Ansi31 }
        ]);

        doc.Sheets.Add(new PaperSheet
        {
            Name = "Sheet 1",
            StandardSize = PaperStandardSize.A4,
            Orientation = SheetOrientation.Landscape,
            TitleBlock = new TitleBlock { Title = "FlangePlate", PartNumber = "PD-001", Revision = "B" }
        });

        doc.ReferenceImages.Add(new ReferenceImage
        {
            LayerId = geomLayer,
            FilePath = "scan.png",
            WidthMm = 120.0,
            HeightMm = 80.0,
            Opacity = 0.35
        });

        var sessionBefore = new DocumentSession(doc);
        sessionBefore.LastSolveResult!.Status.ShouldBe(SolveStatus.FullyConstrained);

        string json1 = P2dSerializer.Serialize(doc);
        string json2 = P2dSerializer.Serialize(doc);
        json1.ShouldBe(json2); // Deterministic output

        string tempFile = Path.Combine(Path.GetTempPath(), $"paradraft_test_{Guid.NewGuid():N}.p2d");
        try
        {
            P2dSerializer.SaveToFile(doc, tempFile);
            CadDocument loaded = P2dSerializer.LoadFromFile(tempFile);
            var sessionAfter = new DocumentSession(loaded);

            sessionAfter.LastSolveResult!.Status.ShouldBe(SolveStatus.FullyConstrained);
            sessionAfter.LastSolveResult.DegreesOfFreedom.ShouldBe(0);
            loaded.Entities.Count.ShouldBe(doc.Entities.Count);
            loaded.Constraints.Count.ShouldBe(doc.Constraints.Count);
            loaded.FeatureGroups.Count.ShouldBe(1);
            loaded.Annotations.Count.ShouldBe(5);
            loaded.Sheets.Count.ShouldBe(1);
            loaded.ReferenceImages.Count.ShouldBe(1);

            foreach (PointEntity beforePt in doc.Entities.OfType<PointEntity>())
            {
                PointEntity afterPt = loaded.GetPoint(beforePt.Id)!;
                afterPt.X.ShouldBe(beforePt.X, 1e-12);
                afterPt.Y.ShouldBe(beforePt.Y, 1e-12);
            }
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void Deserialize_UnsupportedSchemaVersion_ThrowsFormatException()
    {
        const string badJson = """{"schemaVersion": 99, "id": "11111111-1111-1111-1111-111111111111", "name": "Bad"}""";
        Should.Throw<FormatException>(() => P2dSerializer.Deserialize(badJson));
    }
}
