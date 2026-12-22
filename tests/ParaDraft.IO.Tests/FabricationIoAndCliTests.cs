using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using ParaDraft.Cli;
using ParaDraft.Core;
using ParaDraft.Document;
using Shouldly;
using SkiaSharp;
using Xunit;
using CadDoc = ParaDraft.Document.CadDocument;
using DxfDoc = ACadSharp.CadDocument;

namespace ParaDraft.IO.Tests;

public class FabricationIoAndCliTests
{
    private static CadDoc CreateBracketWithArcsAndAnnotations()
    {
        var doc = CadDoc.CreateDefault("TestBracket");
        Guid geomLayer = doc.Layers[0].Id;
        var dimensionsLayer = new Layer { Name = "Dimensions", ColorHex = "#60A5FA", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = true };
        var constructionLayer = new Layer { Name = "Construction", ColorHex = "#F59E0B", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = false };
        doc.Layers.Add(dimensionsLayer);
        doc.Layers.Add(constructionLayer);
        Guid dimLayer = dimensionsLayer.Id;
        Guid constrLayer = constructionLayer.Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        doc.Parameters.Add(new ParameterDefinition { Name = "plate_w", Expression = "60 mm" });

        var p1 = new PointEntity { LayerId = geomLayer, X = 60, Y = 0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 60, Y = 20 };
        var p3 = new PointEntity { LayerId = geomLayer, X = 0, Y = 20 };
        var pArcC = new PointEntity { LayerId = geomLayer, X = 30, Y = 20 };
        var pCircleC = new PointEntity { LayerId = geomLayer, X = 15, Y = 10 };
        var pC1 = new PointEntity { LayerId = constrLayer, X = 0, Y = 10 };
        var pC2 = new PointEntity { LayerId = constrLayer, X = 60, Y = 10 };

        var l0 = new LineEntity { LayerId = geomLayer, StartPointId = origin.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        var l3 = new LineEntity { LayerId = geomLayer, StartPointId = p3.Id, EndPointId = origin.Id };
        // Upper CCW arc from (60,20) to (0,20) centered at (30,20) with r=30
        var arcCcw = new ArcEntity { LayerId = geomLayer, CenterPointId = pArcC.Id, StartPointId = p2.Id, EndPointId = p3.Id, Radius = 30.0, IsCounterClockwise = true };
        var circle = new CircleEntity { LayerId = geomLayer, CenterPointId = pCircleC.Id, Radius = 5.0 };
        var constrLine = new LineEntity { LayerId = constrLayer, StartPointId = pC1.Id, EndPointId = pC2.Id, IsConstruction = true };

        doc.Entities.AddRange([p1, p2, p3, pArcC, pCircleC, pC1, pC2, l0, l1, l3, arcCcw, circle, constrLine]);
        doc.Constraints.AddRange([
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { origin.Id, p1.Id }, Expression = "plate_w", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { p1.Id, p2.Id }, Expression = "20 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, pArcC.Id }, Expression = "plate_w / 2", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, pArcC.Id }, Expression = "20 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { pArcC.Id, p3.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, pCircleC.Id }, Expression = "15 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, pCircleC.Id }, Expression = "10 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Radius, EntityIds = { circle.Id }, Expression = "5 mm", IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Fix, EntityIds = { pC1.Id }, FixX = 0, FixY = 10 },
            new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { constrLine.Id } },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { pC1.Id, pC2.Id }, Expression = "plate_w", IsDriving = true }
        ]);
        doc.Annotations.Add(new TextNote { LayerId = dimLayer, X = 10, Y = 30, Text = "BRACKET NOTE" });
        return doc;
    }

    [Fact]
    public void SvgExportAndImport_CamOnly_PreservesExactMmViewBoxTrueArcsAndZeroText()
    {
        CadDoc doc = CreateBracketWithArcsAndAnnotations();
        _ = new DocumentSession(doc);

        string camSvg = SvgExporter.Export(doc, new ExportOptions(Preset: ExportPreset.CamOnly));
        camSvg.ShouldContain("width=\"60mm\"");
        camSvg.ShouldContain("height=\"50mm\"");
        camSvg.ShouldContain("viewBox=\"0 0 60 50\"");
        camSvg.ShouldNotContain("<text");
        camSvg.ShouldContain("<path d=\"M ");
        camSvg.ShouldContain(" A 30 30 0 0 0 ");

        string drawingSvg = SvgExporter.Export(doc, new ExportOptions(Preset: ExportPreset.FullDrawing));
        drawingSvg.ShouldContain("<text");
        drawingSvg.ShouldContain("BRACKET NOTE");

        // SVG round-trip import recovers 3 lines, 1 circle, 1 arc
        CadDoc imported = SvgImporter.Import(camSvg);
        imported.Entities.OfType<LineEntity>().Count().ShouldBe(3);
        imported.Entities.OfType<CircleEntity>().Single().Radius.ShouldBe(5.0, 1e-6);
        ArcEntity impArc = imported.Entities.OfType<ArcEntity>().Single();
        impArc.Radius.ShouldBe(30.0, 1e-6);
        impArc.IsCounterClockwise.ShouldBeTrue();
    }

    [Fact]
    public void DxfExportAndImport_AC1024_PreservesInsUnitsTrueArcsAndEndpointsWithin1e9()
    {
        CadDoc doc = CreateBracketWithArcsAndAnnotations();
        // Add a CW arc on Geometry layer as well to verify both CCW & CW export/import
        Guid geomLayer = doc.Layers[0].Id;
        var cwC = new PointEntity { LayerId = geomLayer, X = 10, Y = -20 };
        var cwS = new PointEntity { LayerId = geomLayer, X = 10, Y = -10 };
        var cwE = new PointEntity { LayerId = geomLayer, X = 20, Y = -20 };
        doc.Entities.AddRange([cwC, cwS, cwE, new ArcEntity
        {
            LayerId = geomLayer, CenterPointId = cwC.Id, StartPointId = cwS.Id, EndPointId = cwE.Id,
            Radius = 10.0, IsCounterClockwise = false
        }]);

        byte[] dxfBytes = DxfExporter.ExportBytes(doc, new ExportOptions(Preset: ExportPreset.CamOnly));
        using var ms = new MemoryStream(dxfBytes);
        DxfDoc rawDxf = DxfReader.Read(ms);

        rawDxf.Header.Version.ShouldBe(ACadVersion.AC1024);
        rawDxf.Header.InsUnits.ShouldBe(UnitsType.Millimeters);
        rawDxf.Entities.OfType<ACadSharp.Entities.Line>().Count().ShouldBe(3); // Construction excluded
        rawDxf.Entities.Count(e => e.GetType() == typeof(ACadSharp.Entities.Circle)).ShouldBe(1);
        rawDxf.Entities.OfType<ACadSharp.Entities.Arc>().Count().ShouldBe(2);

        CadDoc imported = DxfImporter.ImportFromBytes(dxfBytes);
        imported.Entities.OfType<LineEntity>().Count().ShouldBe(3);
        CircleEntity impCircle = imported.Entities.OfType<CircleEntity>().Single();
        impCircle.Radius.ShouldBe(5.0, 1e-9);
        PointEntity impCenter = imported.GetPoint(impCircle.CenterPointId)!;
        impCenter.X.ShouldBe(15.0, 1e-9);
        impCenter.Y.ShouldBe(10.0, 1e-9);

        var impArcs = imported.Entities.OfType<ArcEntity>().OrderByDescending(a => a.Radius).ToList();
        impArcs[0].Radius.ShouldBe(30.0, 1e-9);
        impArcs[1].Radius.ShouldBe(10.0, 1e-9);
    }

    [Fact]
    public void PdfExport_FullDrawing_ProducesValidPdfWithExactAutoFitPointDimensions()
    {
        CadDoc doc = CreateBracketWithArcsAndAnnotations();

        byte[] pdfBytes = PdfExporter.ExportBytes(doc, new ExportOptions(Preset: ExportPreset.FullDrawing));
        string header = Encoding.ASCII.GetString(pdfBytes, 0, Math.Min(16, pdfBytes.Length));
        header.ShouldStartWith("%PDF-");

        string pdfAscii = Encoding.Latin1.GetString(pdfBytes);
        // Bracket geometry is 60x50 mm + default 10 mm margin on each side => 80x70 mm
        // 80 mm * 72 / 25.4 = 226.772 pt, 70 mm * 72 / 25.4 = 198.425 pt
        Match match = Regex.Match(pdfAscii, @"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]");
        match.Success.ShouldBeTrue();
        double widthPt = double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        double heightPt = double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        widthPt.ShouldBe(226.772, 0.5);
        heightPt.ShouldBe(198.425, 0.5);
    }

    [Fact]
    public void ReferenceImageCalibrator_TwoPointCalibration_ScalesExactWorldMm()
    {
        using var bmp = new SKBitmap(200, 100);
        using var img = SKImage.FromBitmap(bmp);
        using var pngData = img.Encode(SKEncodedImageFormat.Png, 100);

        var doc = CadDoc.CreateDefault();
        ReferenceImage refImg = ReferenceImageCalibrator.CreateFromBytes(pngData.ToArray(), doc.Layers[0].Id, "calib.png", initialMmPerPixel: 1.0);
        refImg.WidthMm.ShouldBe(200.0, 1e-9);
        refImg.HeightMm.ShouldBe(100.0, 1e-9);

        // Two picked points 50 mm apart on image actually represent 125 mm in real world => 2.5x scale
        double factor = ReferenceImageCalibrator.CalibrateTwoPointScale(refImg, new Vec2(0, 0), new Vec2(50, 0), 125.0);
        factor.ShouldBe(2.5, 1e-9);
        refImg.WidthMm.ShouldBe(500.0, 1e-9);
        refImg.HeightMm.ShouldBe(250.0, 1e-9);
    }

    [Fact]
    public void CliApplication_SetParamValidateAndExport_EndToEndSucceedsWithExitCodeZero()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"paradraft_cli_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string p2dIn = Path.Combine(tempDir, "in.p2d");
            string p2dOut = Path.Combine(tempDir, "out.p2d");
            string dxfOut = Path.Combine(tempDir, "out.dxf");
            string svgOut = Path.Combine(tempDir, "out.svg");
            string pdfOut = Path.Combine(tempDir, "out.pdf");

            CadDoc doc = CreateBracketWithArcsAndAnnotations();
            _ = new DocumentSession(doc);
            P2dSerializer.SaveToFile(doc, p2dIn);

            var stdout = new StringWriter();
            var stderr = new StringWriter();

            // 1. set-param plate_w=100 mm
            int rc1 = CliApplication.Run(["set-param", p2dIn, "plate_w=100 mm", "--save", p2dOut], stdout, stderr);
            rc1.ShouldBe(0, stderr.ToString());

            // 2. validate
            stdout.GetStringBuilder().Clear();
            int rc2 = CliApplication.Run(["validate", p2dOut], stdout, stderr);
            rc2.ShouldBe(0, stderr.ToString());
            using var json = JsonDocument.Parse(stdout.ToString());
            json.RootElement.GetProperty("dof").GetInt32().ShouldBe(0);
            json.RootElement.GetProperty("status").GetString().ShouldBe("FullyConstrained");

            // 3. export dxf, svg, pdf
            CliApplication.Run(["export", p2dOut, "--format", "dxf", "--preset", "cam", "--out", dxfOut], stdout, stderr).ShouldBe(0);
            CliApplication.Run(["export", p2dOut, "--format", "svg", "--preset", "cam", "--out", svgOut], stdout, stderr).ShouldBe(0);
            CliApplication.Run(["export", p2dOut, "--format", "pdf", "--preset", "drawing", "--out", pdfOut], stdout, stderr).ShouldBe(0);

            File.Exists(dxfOut).ShouldBeTrue();
            File.ReadAllText(svgOut).ShouldContain("width=\"100mm\"");
            File.ReadAllBytes(pdfOut).Length.ShouldBeGreaterThan(200);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed class StubExporter(string formatId) : IDocumentExporter
    {
        public string FormatId { get; } = formatId;
        public string? LastFilePath { get; private set; }
        public byte[] ExportBytes(CadDoc document, ExportOptions? options = null, Solver.SolveResult? solveResult = null) => [];
        public void ExportToFile(CadDoc document, string filePath, ExportOptions? options = null, Solver.SolveResult? solveResult = null) =>
            LastFilePath = filePath;
    }

    [Fact]
    public void DocumentExporterRegistry_SupportsRegisteringCustomExporter()
    {
        var registry = DocumentExporterRegistry.CreateDefault();
        var stub = new StubExporter("gcode");
        registry.Register(stub);

        var doc = CadDoc.CreateDefault();
        registry.TryGet("GCODE", out IDocumentExporter resolved).ShouldBeTrue();
        resolved.ShouldBeSameAs(stub);
        resolved.ExportToFile(doc, "part.nc");
        stub.LastFilePath.ShouldBe("part.nc");
    }
}
