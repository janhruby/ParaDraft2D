using ParaDraft.Core;
using ParaDraft.Solver;
using Shouldly;
using Xunit;

namespace ParaDraft.Document.Tests;

public class AnnotationsAndSheetsTests
{
    [Fact]
    public void DimensionFormatter_AllToleranceModesUnitOverrideAndDrivenParens_FormatAccurately()
    {
        var doc = CadDocument.CreateDefault();

        var sym = new ConstraintDefinition
        {
            Kind = ConstraintKind.Distance,
            Expression = "plate_w",
            Value = 80.0,
            IsDriving = true,
            Format = new DimensionFormatSettings
            {
                DecimalPlaces = 2,
                Prefix = "2x ",
                Suffix = " mm",
                ToleranceMode = ToleranceMode.Symmetric,
                UpperToleranceMm = 0.05,
                ShowExpressionName = true
            }
        };
        DimensionFormatter.Format(sym, doc).ShouldBe("plate_w = 2x 80.00 ±0.05 mm");

        var dev = new ConstraintDefinition
        {
            Kind = ConstraintKind.Diameter,
            Value = 25.4,
            IsDriving = true,
            Format = new DimensionFormatSettings
            {
                DisplayUnitOverride = DisplayUnit.Inches,
                DecimalPlaces = 3,
                SuppressTrailingZeros = true,
                Prefix = "Ø",
                ToleranceMode = ToleranceMode.Deviation,
                UpperToleranceMm = 2.54,
                LowerToleranceMm = 0.254
            }
        };
        DimensionFormatter.Format(dev, doc).ShouldBe("Ø1 +0.1 / -0.01");

        var lim = new ConstraintDefinition
        {
            Kind = ConstraintKind.Distance,
            Value = 50.0,
            IsDriving = false,
            Format = new DimensionFormatSettings
            {
                DecimalPlaces = 2,
                ToleranceMode = ToleranceMode.Limits,
                UpperToleranceMm = 0.10,
                LowerToleranceMm = 0.02
            }
        };
        var drivenMap = new Dictionary<Guid, double> { [lim.Id] = 50.0 };
        var fakeSolve = new SolveResult(
            SolveStatus.FullyConstrained, 0, 1, 0,
            new Dictionary<Guid, (double, double)>(),
            new Dictionary<Guid, double>(),
            new Dictionary<Guid, EntityConstraintState>(),
            [], [], drivenMap);
        DimensionFormatter.Format(lim, doc, fakeSolve).ShouldBe("(49.98 – 50.10)");
    }

    [Fact]
    public void HatchLoopResolver_UpdatesAreaAndLinesWhenParameterChanges()
    {
        var doc = CadDocument.CreateDefault();
        var session = new DocumentSession(doc);
        Guid geomLayer = doc.Layers[0].Id;
        var dimensionsLayer = new Layer { Name = "Dimensions", ColorHex = "#60A5FA", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = true };
        doc.Layers.Add(dimensionsLayer);
        Guid dimLayer = dimensionsLayer.Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        var pW = new ParameterDefinition { Name = "plate_w", Expression = "40 mm" };
        session.History.Execute(new AddParameterCommand(pW));

        var p1 = new PointEntity { LayerId = geomLayer, X = 40, Y = 0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 40, Y = 20 };
        var p3 = new PointEntity { LayerId = geomLayer, X = 0, Y = 20 };
        var pHole = new PointEntity { LayerId = geomLayer, X = 20, Y = 10 };

        var l0 = new LineEntity { LayerId = geomLayer, StartPointId = origin.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = geomLayer, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = geomLayer, StartPointId = p3.Id, EndPointId = origin.Id };
        var hole = new CircleEntity { LayerId = geomLayer, CenterPointId = pHole.Id, Radius = 5.0 };

        var hatch = new HatchRegion
        {
            LayerId = dimLayer,
            BoundaryEntityIds = { l0.Id, l1.Id, l2.Id, l3.Id, hole.Id },
            Pattern = HatchPattern.Ansi31,
            Scale = 1.0,
            AngleDeg = 45.0
        };

        session.History.BeginTransaction("Plate With Hatched Face");
        session.History.Execute(new AddEntitiesCommand([p1, p2, p3, pHole, l0, l1, l2, l3, hole]));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { origin.Id, p1.Id }, Expression = "plate_w", IsDriving = true }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { p1.Id, p2.Id }, Expression = "20 mm", IsDriving = true }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, pHole.Id }, Expression = "plate_w / 2", IsDriving = true }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, pHole.Id }, Expression = "10 mm", IsDriving = true }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Radius, EntityIds = { hole.Id }, Expression = "5 mm", IsDriving = true }));
        session.History.Execute(new AddAnnotationCommand(hatch));
        session.History.Commit();

        HatchGeometry g1 = HatchLoopResolver.Resolve(doc, hatch);
        double expectedArea1 = 40.0 * 20.0 - Math.PI * 25.0;
        g1.NetAreaMm2.ShouldBe(expectedArea1, 1e-6);
        g1.PatternLines.Count.ShouldBeGreaterThan(5);

        // Update plate_w: 40 -> 80 => hatched net area updates to 80*20 - pi*25
        session.History.Execute(new UpdateParameterCommand(pW.Id, "plate_w", "80 mm", string.Empty));
        HatchGeometry g2 = HatchLoopResolver.Resolve(doc, hatch);
        double expectedArea2 = 80.0 * 20.0 - Math.PI * 25.0;
        g2.NetAreaMm2.ShouldBe(expectedArea2, 1e-6);
        g2.PatternLines.Count.ShouldBeGreaterThan(g1.PatternLines.Count);
    }

    [Fact]
    public void PaperSheetService_StandardSizesScaleAndTransforms_AreExact()
    {
        var doc = CadDocument.CreateDefault();
        PaperSheet a4 = PaperSheetService.CreateSheet("Sheet 1", PaperStandardSize.A4, SheetOrientation.Landscape, 1, 2, -50, -50);
        doc.Sheets.Add(a4);

        a4.WidthMm.ShouldBe(297.0, 1e-9);
        a4.HeightMm.ShouldBe(210.0, 1e-9);
        PaperSheetService.GetScaleText(a4).ShouldBe("1:2");
        PaperSheetService.GetSheetIndexText(doc, a4).ShouldBe("1 / 1");

        BoundingBox2D wb = PaperSheetService.GetWorldBounds(a4);
        wb.Width.ShouldBe(594.0, 1e-9);
        wb.Height.ShouldBe(420.0, 1e-9);

        Vec2 paperPt = PaperSheetService.WorldToPaper(a4, new Vec2(50, 50));
        paperPt.X.ShouldBe(50.0, 1e-9);
        paperPt.Y.ShouldBe(50.0, 1e-9);
        PaperSheetService.PaperToWorld(a4, paperPt).AlmostEquals(new Vec2(50, 50)).ShouldBeTrue();
    }
}
