using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Tools.Modify;
using Shouldly;
using Xunit;

namespace ParaDraft.Tools.Tests;

public class InteractiveToolsAndConstraintsTests
{
    private static DocumentSession CreateSession() =>
        new(CadDocument.CreateDefault(), featureRegenerator: new FeatureGroupRegenerator());

    [Fact]
    public void ConstraintHelper_AppliesGeometricAndDimensionalConstraints()
    {
        DocumentSession session = CreateSession();
        Guid layerId = session.Document.Layers[0].Id;

        var p1 = new PointEntity { LayerId = layerId, X = 10, Y = 5 };
        var p2 = new PointEntity { LayerId = layerId, X = 60, Y = 12 };
        var p3 = new PointEntity { LayerId = layerId, X = 10, Y = 40 };
        var l1 = new LineEntity { LayerId = layerId, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = layerId, StartPointId = p1.Id, EndPointId = p3.Id };
        var c1 = new CircleEntity { LayerId = layerId, CenterPointId = p1.Id, Radius = 12 };
        session.History.Execute(new AddEntitiesCommand([p1, p2, p3, l1, l2, c1]));

        ConstraintHelper.ApplyConstraint(session, [p1.Id], ConstraintKind.Fix).Succeeded.ShouldBeTrue();
        ConstraintHelper.ApplyConstraint(session, [l1.Id], ConstraintKind.Horizontal).Succeeded.ShouldBeTrue();
        ConstraintHelper.ApplyConstraint(session, [l1.Id, l2.Id], ConstraintKind.Perpendicular).Succeeded.ShouldBeTrue();
        ConstraintHelper.ApplyConstraint(session, [p1.Id, p2.Id], ConstraintKind.Distance, "50 mm").Succeeded.ShouldBeTrue();
        ConstraintHelper.ApplyConstraint(session, [c1.Id], ConstraintKind.Diameter, "20 mm").Succeeded.ShouldBeTrue();

        p2.Y.ShouldBe(p1.Y, 1e-6);
        p2.X.ShouldBe(60.0, 1e-6);
        p3.X.ShouldBe(p1.X, 1e-6);
        c1.Radius.ShouldBe(10.0, 1e-6);

        // Incompatible selection returns descriptive error
        ModifyResult invalid = ConstraintHelper.ApplyConstraint(session, [l1.Id], ConstraintKind.Diameter);
        invalid.Succeeded.ShouldBeFalse();
        invalid.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void InteractiveTools_DimensionFilletOffsetTextLeaderAndCalibrate_WorkEndToEnd()
    {
        DocumentSession session = CreateSession();
        var ctx = new ToolContext(session);
        ToolManager tools = ToolRegistry.CreateDefaultManager(ctx);
        Guid layerId = session.Document.Layers[0].Id;

        var corner = new PointEntity { LayerId = layerId, X = 0, Y = 0 };
        var pX = new PointEntity { LayerId = layerId, X = 40, Y = 0 };
        var pY = new PointEntity { LayerId = layerId, X = 0, Y = 30 };
        var lX = new LineEntity { LayerId = layerId, StartPointId = corner.Id, EndPointId = pX.Id };
        var lY = new LineEntity { LayerId = layerId, StartPointId = corner.Id, EndPointId = pY.Id };
        session.History.Execute(new AddEntitiesCommand([corner, pX, pY, lX, lY]));

        // DimensionTool on line lX -> creates Distance constraint
        tools.Activate("dimension").ShouldBeTrue();
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(20, 0), new Vec2(20, 0), ToolMouseButton.Left, ToolModifiers.None));
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(20, -5), new Vec2(20, -5), ToolMouseButton.Left, ToolModifiers.None));
        session.Document.Constraints.Any(c => c.Kind == ConstraintKind.Distance).ShouldBeTrue();

        // FilletTool on lX and lY
        tools.Activate("fillet").ShouldBeTrue();
        ctx.Hud.SetFieldText(0, "5 mm", ctx.Document);
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(20, 0), new Vec2(20, 0), ToolMouseButton.Left, ToolModifiers.None));
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(0, 15), new Vec2(0, 15), ToolMouseButton.Left, ToolModifiers.None));
        session.Document.Entities.OfType<ArcEntity>().Count().ShouldBe(1);

        // TextNoteTool
        tools.Activate("textnote").ShouldBeTrue();
        ctx.Options.AnnotationText = "BORE TYP";
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(10, 10), new Vec2(10, 10), ToolMouseButton.Left, ToolModifiers.None));
        session.Document.Annotations.OfType<TextNote>().Single().Text.ShouldBe("BORE TYP");

        // LeaderCalloutTool
        tools.Activate("leader").ShouldBeTrue();
        ctx.Options.AnnotationText = "R5 CORNER";
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(4, 4), new Vec2(4, 4), ToolMouseButton.Left, ToolModifiers.None));
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(18, 18), new Vec2(18, 18), ToolMouseButton.Left, ToolModifiers.None));
        session.Document.Annotations.OfType<LeaderCallout>().Single().Text.ShouldBe("R5 CORNER");

        // CalibrateImageTool
        var img = new ReferenceImage { LayerId = layerId, FilePath = "plan.png", WidthMm = 100, HeightMm = 50 };
        session.History.Execute(new AddReferenceImageCommand(img));
        tools.Activate("calibrate_image").ShouldBeTrue();
        ctx.Options.CalibrateImageId = img.Id;
        ctx.Hud.SetFieldText(0, "50 mm", ctx.Document);
        tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, new Vec2(0, 0), ToolMouseButton.Left, ToolModifiers.None));
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(25, 0), new Vec2(25, 0), ToolMouseButton.Left, ToolModifiers.None));
        img.WidthMm.ShouldBe(200.0, 1e-6);
        img.HeightMm.ShouldBe(100.0, 1e-6);
    }

    [Fact]
    public void InlineHudState_SetFieldTextAndSelectField_WorkAsExpected()
    {
        var doc = CadDocument.CreateDefault();
        doc.Parameters.Add(new ParameterDefinition { Name = "w", Expression = "40 mm", EvaluatedMm = 40.0 });
        var hud = new InlineHudState();
        hud.Configure(("Width", ParaDraft.Expressions.ExpressionUnitKind.Length), ("Height", ParaDraft.Expressions.ExpressionUnitKind.Length));

        hud.SelectField(1);
        hud.ActiveIndex.ShouldBe(1);
        hud.SetFieldText(1, "w / 2", doc);

        hud.Fields[1].IsLocked.ShouldBeTrue();
        hud.Fields[1].HasError.ShouldBeFalse();
        hud.Fields[1].LockedValueCanonical.ShouldBe(20.0, 1e-9);

        hud.SetFieldText(0, "bad_symbol", doc);
        hud.Fields[0].HasError.ShouldBeTrue();
        hud.Fields[0].FormatBadge(DisplayUnit.Millimeters).ShouldStartWith("!");
    }

    [Fact]
    public void ConstraintAndDimensionSelection_ViaSelectTool_AndDeleteWorks()
    {
        DocumentSession session = CreateSession();
        var ctx = new ToolContext(session)
        {
            ViewportWidth = 800,
            ViewportHeight = 600,
            Camera = new CameraState(25.0, 0.0, 4.0)
        };
        ToolManager tools = ToolRegistry.CreateDefaultManager(ctx);
        Guid layerId = session.Document.Layers[0].Id;

        var p1 = new PointEntity { LayerId = layerId, X = 0, Y = 0 };
        var p2 = new PointEntity { LayerId = layerId, X = 50, Y = 0 };
        var l1 = new LineEntity { LayerId = layerId, StartPointId = p1.Id, EndPointId = p2.Id };
        session.History.Execute(new AddEntitiesCommand([p1, p2, l1]));

        ConstraintHelper.ApplyConstraint(session, [l1.Id], ConstraintKind.Horizontal).Succeeded.ShouldBeTrue();
        ConstraintHelper.ApplyConstraint(session, [p1.Id, p2.Id], ConstraintKind.Distance, "50 mm").Succeeded.ShouldBeTrue();

        ConstraintDefinition horiz = session.Document.Constraints.Single(c => c.Kind == ConstraintKind.Horizontal);
        ConstraintDefinition dist = session.Document.Constraints.Single(c => c.Kind == ConstraintKind.Distance);

        DimensionVisualLayout dimLayout = ConstraintVisualLayout
            .ComputeDimensionLayouts(session.Document, session.LastSolveResult, ctx.Camera, ctx.ViewportWidth, ctx.ViewportHeight)
            .Single(d => d.Constraint.Id == dist.Id);
        Vec2 dimClickScreen = new(dimLayout.LabelLeft + dimLayout.LabelWidth * 0.5, dimLayout.LabelTop + dimLayout.LabelHeight * 0.5);

        tools.Activate("select").ShouldBeTrue();
        tools.OnPointerDown(new ToolPointerEvent(dimClickScreen, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.None));
        ctx.SelectedConstraintIds.ShouldContain(dist.Id);
        ctx.SelectedEntityIds.ShouldBeEmpty();

        ConstraintBadgePlacement badge = ConstraintVisualLayout
            .ComputeBadgePlacements(session.Document, ctx.Camera, ctx.ViewportWidth, ctx.ViewportHeight)
            .Single(b => b.Constraint.Id == horiz.Id);
        Vec2 badgeClickScreen = new(badge.Left + badge.Width * 0.5, badge.Top + badge.Height * 0.5);

        tools.OnPointerDown(new ToolPointerEvent(badgeClickScreen, Vec2.Zero, ToolMouseButton.Left, ToolModifiers.None));
        ctx.SelectedConstraintIds.ShouldBe([horiz.Id]);

        tools.OnKeyDown(new ToolKeyEvent("Delete"));
        session.Document.Constraints.Any(c => c.Id == horiz.Id).ShouldBeFalse();
        ctx.SelectedConstraintIds.ShouldBeEmpty();

        session.History.Undo().ShouldBeTrue();
        session.Document.Constraints.Any(c => c.Id == horiz.Id).ShouldBeTrue();
    }

    [Fact]
    public void SteppedEscape_InMultiStepTools_CancelsOneStepAtATime()
    {
        DocumentSession session = CreateSession();
        var ctx = new ToolContext(session);
        ToolManager tools = ToolRegistry.CreateDefaultManager(ctx);

        // LineTool: Esc #1 resets in-progress line; Esc #2 returns false (ready to switch to select)
        tools.Activate("line").ShouldBeTrue();
        tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, new Vec2(0, 0), ToolMouseButton.Left, ToolModifiers.Control));
        ctx.Hud.IsActive.ShouldBeTrue();
        tools.HandleEscape().ShouldBeTrue();
        ctx.Hud.IsActive.ShouldBeFalse();
        tools.HandleEscape().ShouldBeFalse();

        // ThreePointArcTool: 2 points picked -> Esc #1 pops point #2 -> Esc #2 pops point #1 -> Esc #3 returns false
        tools.Activate("arc3pt").ShouldBeTrue();
        tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, new Vec2(10, 0), ToolMouseButton.Left, ToolModifiers.Control));
        tools.OnPointerDown(new ToolPointerEvent(Vec2.Zero, new Vec2(30, 0), ToolMouseButton.Left, ToolModifiers.Control));
        tools.HandleEscape().ShouldBeTrue();
        tools.HandleEscape().ShouldBeTrue();
        tools.HandleEscape().ShouldBeFalse();

        // SelectTool: clears selection first, then returns false
        tools.Activate("select").ShouldBeTrue();
        Guid originId = session.Document.Entities.OfType<PointEntity>().First().Id;
        ctx.SelectedEntityIds.Add(originId);
        tools.HandleEscape().ShouldBeTrue();
        ctx.SelectedEntityIds.ShouldBeEmpty();
        tools.HandleEscape().ShouldBeFalse();
    }
}
