using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Solver;
using ParaDraft.Tools;
using Shouldly;
using Xunit;

namespace ParaDraft.Tools.Tests;

public class SketchToolsAndSnapTests
{
    private static (DocumentSession Session, ToolContext Ctx, ToolManager Manager) CreateHarness()
    {
        var doc = CadDocument.CreateDefault();
        var session = new DocumentSession(doc);
        var ctx = new ToolContext(session)
        {
            Camera = new CameraState(0, 0, 4.0),
            ViewportWidth = 1000,
            ViewportHeight = 800
        };
        var manager = ToolRegistry.CreateDefaultManager(ctx);
        return (session, ctx, manager);
    }

    private static ToolPointerEvent Pt(ToolContext ctx, double wx, double wy, ToolMouseButton btn = ToolMouseButton.Left, ToolModifiers mods = ToolModifiers.None)
    {
        Vec2 s = ctx.Camera.WorldToScreen(new Vec2(wx, wy), ctx.ViewportWidth, ctx.ViewportHeight);
        return new ToolPointerEvent(s, new Vec2(wx, wy), btn, mods);
    }

    [Fact]
    public void SnapEngine_RespectsPriorityEndpointOverMidpointOverGrid_AndCtrlSuppresses()
    {
        var (session, ctx, _) = CreateHarness();
        Guid layerId = session.Document.Layers[0].Id;

        var pA = new PointEntity { LayerId = layerId, X = 0, Y = 0 };
        var pB = new PointEntity { LayerId = layerId, X = 20, Y = 0 };
        var line = new LineEntity { LayerId = layerId, StartPointId = pA.Id, EndPointId = pB.Id };
        session.History.Execute(new AddEntitiesCommand([pA, pB, line]));

        // Near endpoint (20, 0) -> Endpoint wins over grid
        SnapResult s1 = ctx.SnapEngine.Evaluate(new Vec2(20.5, 0.3), ctx.Camera, session.Document);
        s1.Kind.ShouldBe(SnapGlyphKind.Endpoint);
        s1.Position.X.ShouldBe(20.0, 1e-9);

        // Near midpoint (10, 0) -> Midpoint wins over PointOnCurve & grid
        SnapResult s2 = ctx.SnapEngine.Evaluate(new Vec2(10.2, 0.4), ctx.Camera, session.Document);
        s2.Kind.ShouldBe(SnapGlyphKind.Midpoint);
        s2.Position.X.ShouldBe(10.0, 1e-9);

        // Suppress snaps with Ctrl -> returns raw pos
        SnapResult s3 = ctx.SnapEngine.Evaluate(new Vec2(20.5, 0.3), ctx.Camera, session.Document, suppressSnaps: true);
        s3.Kind.ShouldBe(SnapGlyphKind.None);
        s3.Position.X.ShouldBe(20.5, 1e-9);
    }

    [Fact]
    public void LineTool_WithHudLengthAndAngle_CreatesFullyConstrainedLineAndUndoesInOneStep()
    {
        var (session, ctx, mgr) = CreateHarness();
        mgr.Activate("line");

        // Click at Origin (0,0) -> snaps Endpoint
        mgr.OnPointerDown(Pt(ctx, 0.1, 0.1));
        mgr.OnPointerMove(Pt(ctx, 35.0, 0.2));

        // Type "80 mm" Tab "0 deg" Enter
        foreach (char ch in "80 mm")
        {
            mgr.OnKeyDown(new ToolKeyEvent(ch.ToString(), ch.ToString()));
        }
        mgr.OnKeyDown(new ToolKeyEvent("Tab"));
        foreach (char ch in "0 deg")
        {
            mgr.OnKeyDown(new ToolKeyEvent(ch.ToString(), ch.ToString()));
        }
        mgr.OnKeyDown(new ToolKeyEvent("Enter"));

        session.Document.Entities.OfType<LineEntity>().Count().ShouldBe(1);
        LineEntity line = session.Document.Entities.OfType<LineEntity>().Single();
        PointEntity endPt = session.Document.GetPoint(line.EndPointId)!;
        endPt.X.ShouldBe(80.0, 1e-9);
        endPt.Y.ShouldBe(0.0, 1e-9);
        session.LastSolveResult!.Status.ShouldBe(SolveStatus.FullyConstrained);
        session.LastSolveResult.DegreesOfFreedom.ShouldBe(0);

        // Single undo removes line + points + constraints
        session.History.Undo().ShouldBeTrue();
        session.Document.Entities.OfType<LineEntity>().ShouldBeEmpty();
        session.Document.Constraints.ShouldBeEmpty();
    }

    [Fact]
    public void TwoPointRectangleTool_WithParameterExpressionsInHud_CreatesParametricRectangle()
    {
        var (session, ctx, mgr) = CreateHarness();
        session.History.Execute(new AddParameterCommand(new ParameterDefinition { Name = "plate_w", Expression = "80 mm" }));
        mgr.Activate("rect2pt");

        mgr.OnPointerDown(Pt(ctx, 0.0, 0.0)); // Snaps to origin
        mgr.OnPointerMove(Pt(ctx, 50.0, 30.0));

        foreach (char ch in "plate_w")
        {
            mgr.OnKeyDown(new ToolKeyEvent(ch.ToString(), ch.ToString()));
        }
        mgr.OnKeyDown(new ToolKeyEvent("Tab"));
        foreach (char ch in "plate_w / 2")
        {
            mgr.OnKeyDown(new ToolKeyEvent(ch.ToString(), ch.ToString()));
        }
        mgr.OnKeyDown(new ToolKeyEvent("Enter"));

        session.Document.Entities.OfType<LineEntity>().Count().ShouldBe(4);
        session.LastSolveResult!.Status.ShouldBe(SolveStatus.FullyConstrained);
        session.LastSolveResult.DegreesOfFreedom.ShouldBe(0);

        var maxPt = session.Document.Entities.OfType<PointEntity>().OrderByDescending(p => p.X + p.Y).First();
        maxPt.X.ShouldBe(80.0, 1e-9);
        maxPt.Y.ShouldBe(40.0, 1e-9);

        session.History.Undo().ShouldBeTrue();
        session.Document.Entities.OfType<LineEntity>().ShouldBeEmpty();
    }

    [Fact]
    public void CircleArcSlotPolygonAndCenterRectTools_CreateValidGeometry()
    {
        var (session, ctx, mgr) = CreateHarness();

        // Center-Radius Circle with HUD Diameter "30 mm"
        mgr.Activate("circle");
        mgr.OnPointerDown(Pt(ctx, 0.0, 0.0));
        mgr.OnPointerMove(Pt(ctx, 10.0, 0.0));
        foreach (char ch in "30 mm") mgr.OnKeyDown(new ToolKeyEvent(ch.ToString(), ch.ToString()));
        mgr.OnKeyDown(new ToolKeyEvent("Enter"));
        session.Document.Entities.OfType<CircleEntity>().Single().Radius.ShouldBe(15.0, 1e-9);

        // 3-Point Circle
        mgr.Activate("circle3pt");
        mgr.OnPointerDown(Pt(ctx, 100, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 120, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 110, 10, mods: ToolModifiers.Control));
        session.Document.Entities.OfType<CircleEntity>().Count().ShouldBe(2);
        session.Document.Entities.OfType<CircleEntity>().Last().Radius.ShouldBe(10.0, 1e-6);

        // 3-Point Arc (upper semicircle)
        mgr.Activate("arc3pt");
        mgr.OnPointerDown(Pt(ctx, 210, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 190, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 200, 10, mods: ToolModifiers.Control));
        ArcEntity arc3 = session.Document.Entities.OfType<ArcEntity>().Single();
        arc3.Radius.ShouldBe(10.0, 1e-6);
        arc3.IsCounterClockwise.ShouldBeTrue();

        // Center-Start-End Arc
        mgr.Activate("arccse");
        mgr.OnPointerDown(Pt(ctx, 300, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 315, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 300, 15, mods: ToolModifiers.Control));
        session.Document.Entities.OfType<ArcEntity>().Count().ShouldBe(2);

        // Slot
        mgr.Activate("slot");
        mgr.OnPointerDown(Pt(ctx, 400, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 440, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 420, 10, mods: ToolModifiers.Control));
        session.Document.Entities.OfType<ArcEntity>().Count().ShouldBe(4);

        // Regular Polygon (Hexagon)
        mgr.Activate("polygon");
        mgr.OnPointerDown(Pt(ctx, 500, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 520, 0, mods: ToolModifiers.Control));
        session.Document.Entities.OfType<LineEntity>().Count(l => !l.IsConstruction).ShouldBeGreaterThanOrEqualTo(8);

        // Center Rectangle
        mgr.Activate("rectcenter");
        mgr.OnPointerDown(Pt(ctx, 600, 0, mods: ToolModifiers.Control));
        mgr.OnPointerDown(Pt(ctx, 620, 15, mods: ToolModifiers.Control));
        session.Document.Entities.OfType<LineEntity>().Count(l => l.IsConstruction).ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void SelectTool_WindowCrossingDragToggleConstructionAndDelete_WorkEndToEnd()
    {
        var (session, ctx, mgr) = CreateHarness();
        Guid layerId = session.Document.Layers[0].Id;

        var p1 = new PointEntity { LayerId = layerId, X = 10, Y = 0 };
        var p2 = new PointEntity { LayerId = layerId, X = 50, Y = 0 };
        var line = new LineEntity { LayerId = layerId, StartPointId = p1.Id, EndPointId = p2.Id };
        session.History.Execute(new AddEntitiesCommand([p1, p2, line]));

        mgr.Activate("select");

        // Drag p2 from (50,0) to (70,10)
        mgr.OnPointerDown(Pt(ctx, 50, 0));
        mgr.OnPointerMove(Pt(ctx, 70, 10));
        mgr.OnPointerUp(Pt(ctx, 70, 10));
        p2.X.ShouldBe(70.0, 1e-6);
        p2.Y.ShouldBe(10.0, 1e-6);

        // Window select (L->R) over [20..40] does NOT select line (10..70)
        ctx.SelectedEntityIds.Clear();
        mgr.OnPointerDown(Pt(ctx, 20, 20));
        mgr.OnPointerMove(Pt(ctx, 40, -20));
        mgr.OnPointerUp(Pt(ctx, 40, -20));
        ctx.SelectedEntityIds.ShouldNotContain(line.Id);

        // Crossing select (R->L) over [40..20] DOES select line
        mgr.OnPointerDown(Pt(ctx, 40, 20));
        mgr.OnPointerMove(Pt(ctx, 20, -20));
        mgr.OnPointerUp(Pt(ctx, 20, -20));
        ctx.SelectedEntityIds.ShouldContain(line.Id);

        // Toggle construction with X
        mgr.OnKeyDown(new ToolKeyEvent("X"));
        line.IsConstruction.ShouldBeTrue();

        // Delete selection
        mgr.OnKeyDown(new ToolKeyEvent("Delete"));
        session.Document.Entities.ShouldNotContain(line);
    }
}
