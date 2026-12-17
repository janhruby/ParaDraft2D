using System.Diagnostics;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using Shouldly;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace ParaDraft.Rendering.Tests;

public class SkiaRenderingAndHitTestTests(ITestOutputHelper output)
{
    [Fact]
    public void HeadlessRender_DarkAndLightThemes_MatchSpecBackgroundPixels()
    {
        var doc = CadDocument.CreateDefault();
        var camera = new CameraState(0, 0, 2.0);

        using SKBitmap darkBmp = HeadlessRenderer.RenderToBitmap(200, 150, doc, null, camera,
            new RenderOptions { Theme = RenderTheme.Dark, ShowGrid = false, ShowPoints = false });
        darkBmp.GetPixel(5, 5).ShouldBe(SKColor.Parse("#121418"));

        using SKBitmap lightBmp = HeadlessRenderer.RenderToBitmap(200, 150, doc, null, camera,
            new RenderOptions { Theme = RenderTheme.Light, ShowGrid = false, ShowPoints = false });
        lightBmp.GetPixel(5, 5).ShouldBe(SKColor.Parse("#F8FAFC"));
    }

    [Fact]
    public void HeadlessRender_CcwUpperSemicircleArc_DrawsAboveCenterInScreenSpace()
    {
        var doc = CadDocument.CreateDefault();
        Guid geomLayer = doc.Layers[0].Id;

        var cPt = new PointEntity { LayerId = geomLayer, X = 0, Y = 0 };
        var sPt = new PointEntity { LayerId = geomLayer, X = 20, Y = 0 };
        var ePt = new PointEntity { LayerId = geomLayer, X = -20, Y = 0 };
        var arc = new ArcEntity
        {
            LayerId = geomLayer,
            CenterPointId = cPt.Id,
            StartPointId = sPt.Id,
            EndPointId = ePt.Id,
            Radius = 20.0,
            IsCounterClockwise = true
        };
        doc.Entities.AddRange([cPt, sPt, ePt, arc]);

        var camera = new CameraState(0, 0, 4.0); // 20 mm = 80 px
        // Bitmap 300x300 -> center at (150, 150); upper arc apex (0, +20) -> screen (150, 70)
        using SKBitmap bmp = HeadlessRenderer.RenderToBitmap(300, 300, doc, null, camera,
            new RenderOptions { Theme = RenderTheme.Dark, ShowGrid = false, ShowPoints = false });

        SKColor bg = RenderTheme.Dark.CanvasBackground;
        // Upper apex (0, +20) -> (150, 70) is drawn in UnderConstrained blue (#60A5FA, high blue channel)
        bmp.GetPixel(150, 70).Blue.ShouldBeGreaterThan((byte)(bg.Blue + 80));
        // Lower arc point away from Y-axis (x=10mm -> sx=190, y=-sqrt(300)=-17.32mm -> sy=219) must be background
        bmp.GetPixel(190, 219).ShouldBe(bg);
        // Symmetric upper arc point (x=10mm -> sx=190, y=+17.32mm -> sy=81) must be drawn
        bmp.GetPixel(190, 81).Blue.ShouldBeGreaterThan((byte)(bg.Blue + 40));
    }

    [Fact]
    public void HeadlessRender_CamView_HidesConstructionAndNonCamLayers()
    {
        var doc = CadDocument.CreateDefault();
        Guid geomLayer = doc.Layers[0].Id;
        var constructionLayer = new Layer { Name = "Construction", ColorHex = "#F59E0B", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = false };
        doc.Layers.Add(constructionLayer);
        Guid constrLayer = constructionLayer.Id;

        var a = new PointEntity { LayerId = geomLayer, X = -20, Y = 10 };
        var b = new PointEntity { LayerId = geomLayer, X = 20, Y = 10 };
        var solidLine = new LineEntity { LayerId = geomLayer, StartPointId = a.Id, EndPointId = b.Id };

        var c = new PointEntity { LayerId = constrLayer, X = -20, Y = -10 };
        var d = new PointEntity { LayerId = constrLayer, X = 20, Y = -10 };
        var constrLine = new LineEntity
        {
            LayerId = constrLayer,
            StartPointId = c.Id,
            EndPointId = d.Id,
            IsConstruction = true
        };

        doc.Entities.AddRange([a, b, solidLine, c, d, constrLine]);
        var camera = new CameraState(0, 0, 4.0);

        SKColor bg = RenderTheme.Dark.CanvasBackground;
        using SKBitmap designBmp = HeadlessRenderer.RenderToBitmap(300, 300, doc, null, camera,
            new RenderOptions { IsCamView = false, ShowGrid = false, ShowPoints = false });
        designBmp.GetPixel(170, 110).Blue.ShouldBeGreaterThan((byte)(bg.Blue + 80)); // y=+10 -> sy=110 (blue solid)
        designBmp.GetPixel(170, 190).Red.ShouldBeGreaterThan((byte)(bg.Red + 60));   // y=-10 -> sy=190 (amber construction)

        using SKBitmap camBmp = HeadlessRenderer.RenderToBitmap(300, 300, doc, null, camera,
            new RenderOptions { IsCamView = true, ShowGrid = false, ShowPoints = false });
        camBmp.GetPixel(170, 110).Blue.ShouldBeGreaterThan((byte)(bg.Blue + 80));
        camBmp.GetPixel(170, 190).ShouldBe(bg);
    }

    [Fact]
    public void ViewportHitTester_PointPriorityAndWindowVsCrossingSelection_WorkCorrectly()
    {
        var doc = CadDocument.CreateDefault();
        Guid geomLayer = doc.Layers[0].Id;

        var p1 = new PointEntity { LayerId = geomLayer, X = 10, Y = 0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 50, Y = 0 };
        var line = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        doc.Entities.AddRange([p1, p2, line]);

        var camera = new CameraState(25, 0, 4.0);
        var hitTester = new ViewportHitTester();
        hitTester.RebuildIndex(doc);

        // Hit near p1 -> prioritizes point over line
        Vec2 p1Screen = camera.WorldToScreen(new Vec2(10.5, 0), 400, 300);
        hitTester.HitTest(p1Screen, camera, 400, 300, doc).ShouldBe(p1.Id);

        // Hit middle of line -> hits line
        Vec2 midScreen = camera.WorldToScreen(new Vec2(30, 0.5), 400, 300);
        hitTester.HitTest(midScreen, camera, 400, 300, doc).ShouldBe(line.Id);

        // Window selection (L->R) covering x=[20..40]: neither p1, p2, nor full line is inside
        Vec2 winStart = camera.WorldToScreen(new Vec2(20, 10), 400, 300);
        Vec2 winEnd = camera.WorldToScreen(new Vec2(40, -10), 400, 300);
        winEnd.X.ShouldBeGreaterThan(winStart.X);
        hitTester.SelectByBox(winStart, winEnd, camera, 400, 300, doc).ShouldBeEmpty();

        // Crossing selection (R->L) covering x=[40..20]: touches line!
        var crossed = hitTester.SelectByBox(winEnd, winStart, camera, 400, 300, doc);
        crossed.ShouldContain(line.Id);
    }

    [Fact]
    public void HeadlessRender_AnnotationsHatchAndPaperSheet_RenderInDesignAndHideInCamView()
    {
        var doc = CadDocument.CreateDefault();
        Guid geomLayer = doc.Layers[0].Id;
        var dimensionsLayer = new Layer { Name = "Dimensions", ColorHex = "#60A5FA", LineWidthMm = 0.18, IsCamExportable = false, IsPrintable = true };
        doc.Layers.Add(dimensionsLayer);
        Guid dimLayer = dimensionsLayer.Id;

        var p0 = new PointEntity { LayerId = geomLayer, X = 0, Y = 0 };
        var p1 = new PointEntity { LayerId = geomLayer, X = 40, Y = 0 };
        var p2 = new PointEntity { LayerId = geomLayer, X = 40, Y = 30 };
        var p3 = new PointEntity { LayerId = geomLayer, X = 0, Y = 30 };
        var l0 = new LineEntity { LayerId = geomLayer, StartPointId = p0.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayer, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = geomLayer, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = geomLayer, StartPointId = p3.Id, EndPointId = p0.Id };
        var cPt = new PointEntity { LayerId = geomLayer, X = 20, Y = 15 };
        var circle = new CircleEntity { LayerId = geomLayer, CenterPointId = cPt.Id, Radius = 5.0 };

        doc.Entities.AddRange([p0, p1, p2, p3, l0, l1, l2, l3, cPt, circle]);
        doc.Annotations.AddRange([
            new HatchRegion { LayerId = dimLayer, BoundaryEntityIds = { l0.Id, l1.Id, l2.Id, l3.Id, circle.Id }, Pattern = HatchPattern.Ansi31, ColorHex = "#38BDF8", Opacity = 0.8 },
            new CenterMark { LayerId = dimLayer, TargetCurveId = circle.Id },
            new CenterLine { LayerId = dimLayer, FirstEntityId = l0.Id, SecondEntityId = l2.Id },
            new LeaderCallout { LayerId = dimLayer, Points = { (20, 15), (45, 35) }, Text = "Ø10" },
            new TextNote { LayerId = dimLayer, X = 0, Y = -10, Text = "NOTE A", HasBorder = true }
        ]);
        doc.Sheets.Add(PaperSheetService.CreateSheet("Sheet 1", PaperStandardSize.A4, SheetOrientation.Landscape, 1, 1, -20, -20));

        var camera = new CameraState(20, 15, 4.0);
        using SKBitmap designBmp = HeadlessRenderer.RenderToBitmap(400, 300, doc, null, camera,
            new RenderOptions { IsCamView = false, ShowGrid = false });
        using SKBitmap camBmp = HeadlessRenderer.RenderToBitmap(400, 300, doc, null, camera,
            new RenderOptions { IsCamView = true, ShowGrid = false });

        // Design view includes sheet/hatch/annotations -> differs substantially from CAM view
        int diffPixels = 0;
        for (int y = 0; y < 300; y += 5)
        {
            for (int x = 0; x < 400; x += 5)
            {
                if (designBmp.GetPixel(x, y) != camBmp.GetPixel(x, y))
                {
                    diffPixels++;
                }
            }
        }
        diffPixels.ShouldBeGreaterThan(50);
    }

    [Fact]
    public void DragFrameBudget_SolveSpatialRebuildAndSkiaRender_CompletesWithin16MsInRelease()
    {
        var doc = CadDocument.CreateDefault("DragPerf");
        Guid geomLayer = doc.Layers[0].Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        // Build 4-bar linkage + 10 circles/lines (~30 entities)
        var pGroundB = new PointEntity { LayerId = geomLayer, X = 100, Y = 0 };
        var pCrank = new PointEntity { LayerId = geomLayer, X = 30, Y = 0 };
        var pRocker = new PointEntity { LayerId = geomLayer, X = 75, Y = 65 };
        doc.Entities.AddRange([
            pGroundB, pCrank, pRocker,
            new LineEntity { LayerId = geomLayer, StartPointId = origin.Id, EndPointId = pCrank.Id },
            new LineEntity { LayerId = geomLayer, StartPointId = pCrank.Id, EndPointId = pRocker.Id },
            new LineEntity { LayerId = geomLayer, StartPointId = pRocker.Id, EndPointId = pGroundB.Id }
        ]);
        doc.Constraints.AddRange([
            new ConstraintDefinition { Kind = ConstraintKind.Fix, EntityIds = { pGroundB.Id }, FixX = 100, FixY = 0 },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { origin.Id, pCrank.Id }, Value = 30.0, IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { pCrank.Id, pRocker.Id }, Value = 90.0, IsDriving = true },
            new ConstraintDefinition { Kind = ConstraintKind.Distance, EntityIds = { pGroundB.Id, pRocker.Id }, Value = 70.0, IsDriving = true }
        ]);

        var session = new DocumentSession(doc);
        var hitTester = new ViewportHitTester();
        var camera = new CameraState(50, 30, 4.0);
        var options = new RenderOptions { Theme = RenderTheme.Dark };

        // Warmup JIT & Skia
        session.PreviewDrag(new DragTarget(pCrank.Id, 25.0, 15.0));
        hitTester.RebuildIndex(doc);
        using (HeadlessRenderer.RenderToBitmap(800, 600, doc, session.LastSolveResult, camera, options)) { }

        const int frames = 10;
        var sw = Stopwatch.StartNew();
        for (int i = 1; i <= frames; i++)
        {
            double ang = i * 0.15;
            SolveResult res = session.PreviewDrag(new DragTarget(pCrank.Id, 30.0 * Math.Cos(ang), 30.0 * Math.Sin(ang)));
            hitTester.RebuildIndex(doc);
            using SKBitmap bmp = HeadlessRenderer.RenderToBitmap(800, 600, doc, res, camera, options);
            bmp.Width.ShouldBe(800);
        }
        sw.Stop();

        double avgMs = sw.Elapsed.TotalMilliseconds / frames;
        output.WriteLine($"Average interactive drag+index+render frame (800x600): {avgMs:F2} ms");

#if DEBUG
        avgMs.ShouldBeLessThan(60.0);
#else
        avgMs.ShouldBeLessThan(16.0);
#endif
    }
}
