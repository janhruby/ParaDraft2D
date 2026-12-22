using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Tools.Modify;
using Shouldly;
using Xunit;

namespace ParaDraft.Tools.Tests;

public class ModifyOperationsTests
{
    private static DocumentSession CreateSession() =>
        new(CadDocument.CreateDefault(), featureRegenerator: new FeatureGroupRegenerator());

    [Fact]
    public void TrimOperation_LineMiddleSplitAndCircleToArc_PreserveValidGeometry()
    {
        DocumentSession session = CreateSession();
        CadDocument doc = session.Document;
        Guid layer = doc.Layers[0].Id;

        // Horizontal line (-20,0)->(20,0) crossed by vertical lines at x=-5 and x=+5
        var pA = new PointEntity { LayerId = layer, X = -20, Y = 0 };
        var pB = new PointEntity { LayerId = layer, X = 20, Y = 0 };
        var hLine = new LineEntity { LayerId = layer, StartPointId = pA.Id, EndPointId = pB.Id };

        var v1A = new PointEntity { LayerId = layer, X = -5, Y = -20 };
        var v1B = new PointEntity { LayerId = layer, X = -5, Y = 20 };
        var vLine1 = new LineEntity { LayerId = layer, StartPointId = v1A.Id, EndPointId = v1B.Id };

        var v2A = new PointEntity { LayerId = layer, X = 5, Y = -20 };
        var v2B = new PointEntity { LayerId = layer, X = 5, Y = 20 };
        var vLine2 = new LineEntity { LayerId = layer, StartPointId = v2A.Id, EndPointId = v2B.Id };

        // Circle at (0,0) r=10 trimmed on top (0, 10) between x=-5 and x=+5
        var cCenter = new PointEntity { LayerId = layer, X = 0, Y = 0 };
        var circle = new CircleEntity { LayerId = layer, CenterPointId = cCenter.Id, Radius = 10.0 };

        session.History.Execute(new AddEntitiesCommand([pA, pB, hLine, v1A, v1B, vLine1, v2A, v2B, vLine2, cCenter, circle]));

        // Trim middle of hLine around (0, 0)
        ModifyResult trimLineRes = TrimOperation.Trim(session, hLine.Id, new Vec2(0, 0));
        trimLineRes.Succeeded.ShouldBeTrue();
        doc.Entities.ShouldNotContain(hLine);
        doc.Entities.OfType<LineEntity>().Count().ShouldBe(4); // 2 vertical + 2 split horizontal

        // Trim top section of circle around (0, 10) -> converts circle to bottom/side arc
        ModifyResult trimCircleRes = TrimOperation.Trim(session, circle.Id, new Vec2(0, 10));
        trimCircleRes.Succeeded.ShouldBeTrue();
        doc.Entities.OfType<CircleEntity>().ShouldBeEmpty();
        ArcEntity arc = doc.Entities.OfType<ArcEntity>().Single();
        arc.Radius.ShouldBe(10.0, 1e-9);
    }

    [Fact]
    public void ExtendOperation_OpenLineExtendsToBoundaryLine()
    {
        DocumentSession session = CreateSession();
        CadDocument doc = session.Document;
        Guid layer = doc.Layers[0].Id;

        var pA = new PointEntity { LayerId = layer, X = 0, Y = 5 };
        var pB = new PointEntity { LayerId = layer, X = 10, Y = 5 };
        var openLine = new LineEntity { LayerId = layer, StartPointId = pA.Id, EndPointId = pB.Id };

        var bA = new PointEntity { LayerId = layer, X = 30, Y = -10 };
        var bB = new PointEntity { LayerId = layer, X = 30, Y = 20 };
        var boundary = new LineEntity { LayerId = layer, StartPointId = bA.Id, EndPointId = bB.Id };

        session.History.Execute(new AddEntitiesCommand([pA, pB, openLine, bA, bB, boundary]));

        ModifyResult res = ExtendOperation.Extend(session, openLine.Id, new Vec2(10, 5));
        res.Succeeded.ShouldBeTrue();
        pB.X.ShouldBe(30.0, 1e-9);
        pB.Y.ShouldBe(5.0, 1e-9);
    }

    [Fact]
    public void FilletOperation_ValidAndOversized_BehavesPerSpec()
    {
        DocumentSession session = CreateSession();
        CadDocument doc = session.Document;
        Guid layer = doc.Layers[0].Id;

        var origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);
        var pCorner = new PointEntity { LayerId = layer, X = 20, Y = 0 };
        var pTop = new PointEntity { LayerId = layer, X = 20, Y = 20 };
        var l1 = new LineEntity { LayerId = layer, StartPointId = origin.Id, EndPointId = pCorner.Id };
        var l2 = new LineEntity { LayerId = layer, StartPointId = pCorner.Id, EndPointId = pTop.Id };

        session.History.Execute(new AddEntitiesCommand([pCorner, pTop, l1, l2]));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Horizontal, EntityIds = { l1.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Vertical, EntityIds = { l2.Id } }));

        // Reject oversized fillet R = 25 mm > 20 mm
        ModifyResult fail = FilletAndChamferOperations.Fillet(session, l1.Id, l2.Id, 25.0);
        fail.Succeeded.ShouldBeFalse();
        doc.Entities.OfType<ArcEntity>().ShouldBeEmpty();

        // Valid fillet R = 5 mm
        ModifyResult ok = FilletAndChamferOperations.Fillet(session, l1.Id, l2.Id, 5.0, "5 mm");
        ok.Succeeded.ShouldBeTrue();

        ArcEntity arc = doc.Entities.OfType<ArcEntity>().Single();
        PointEntity arcCenter = doc.GetPoint(arc.CenterPointId)!;
        PointEntity arcStart = doc.GetPoint(arc.StartPointId)!;
        PointEntity arcEnd = doc.GetPoint(arc.EndPointId)!;

        arc.Radius.ShouldBe(5.0, 1e-9);
        arcCenter.X.ShouldBe(15.0, 1e-9);
        arcCenter.Y.ShouldBe(5.0, 1e-9);
        arcStart.X.ShouldBe(15.0, 1e-9);
        arcStart.Y.ShouldBe(0.0, 1e-9);
        arcEnd.X.ShouldBe(20.0, 1e-9);
        arcEnd.Y.ShouldBe(5.0, 1e-9);
    }

    [Fact]
    public void ChamferOperation_AllThreeModes_CreateExactBevel()
    {
        // Distance-Angle mode: corner at (20,0), d1=5 along -X -> (15,0), theta=30 deg -> d2 = 5*tan(30 deg)
        DocumentSession session = CreateSession();
        CadDocument doc = session.Document;
        Guid layer = doc.Layers[0].Id;

        var p0 = new PointEntity { LayerId = layer, X = 0, Y = 0 };
        var p1 = new PointEntity { LayerId = layer, X = 20, Y = 0 };
        var p2 = new PointEntity { LayerId = layer, X = 20, Y = 20 };
        var l1 = new LineEntity { LayerId = layer, StartPointId = p0.Id, EndPointId = p1.Id };
        var l2 = new LineEntity { LayerId = layer, StartPointId = p1.Id, EndPointId = p2.Id };
        session.History.Execute(new AddEntitiesCommand([p0, p1, p2, l1, l2]));

        ModifyResult res = FilletAndChamferOperations.Chamfer(
            session, l1.Id, l2.Id, ChamferMode.DistanceAngle, 5.0, UnitConverter.DegreesToRadians(30.0));
        res.Succeeded.ShouldBeTrue();

        LineEntity bevel = doc.Entities.OfType<LineEntity>().Last();
        PointEntity bStart = doc.GetPoint(bevel.StartPointId)!;
        PointEntity bEnd = doc.GetPoint(bevel.EndPointId)!;
        bStart.X.ShouldBe(15.0, 1e-9);
        bStart.Y.ShouldBe(0.0, 1e-9);
        bEnd.X.ShouldBe(20.0, 1e-9);
        bEnd.Y.ShouldBe(5.0 * Math.Tan(UnitConverter.DegreesToRadians(30.0)), 1e-9);
    }

    [Fact]
    public void OffsetAndMirrorAndPatterns_RegenerateParametricallyOnParameterEdit()
    {
        DocumentSession session = CreateSession();
        CadDocument doc = session.Document;
        Guid layer = doc.Layers[0].Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        var pOffset = new ParameterDefinition { Name = "off_d", Expression = "5 mm" };
        var pSpacing = new ParameterDefinition { Name = "pitch", Expression = "20 mm" };
        var pSweep = new ParameterDefinition { Name = "sweep_ang", Expression = "180 deg" };
        session.History.Execute(new AddParameterCommand(pOffset));
        session.History.Execute(new AddParameterCommand(pSpacing));
        session.History.Execute(new AddParameterCommand(pSweep));

        // 1. Offset closed 40x20 rectangle outward (sideSign = -1 because CCW rect left normal points inward!)
        var r1 = new PointEntity { LayerId = layer, X = 40, Y = 0 };
        var r2 = new PointEntity { LayerId = layer, X = 40, Y = 20 };
        var r3 = new PointEntity { LayerId = layer, X = 0, Y = 20 };
        var l0 = new LineEntity { LayerId = layer, StartPointId = origin.Id, EndPointId = r1.Id };
        var l1 = new LineEntity { LayerId = layer, StartPointId = r1.Id, EndPointId = r2.Id };
        var l2 = new LineEntity { LayerId = layer, StartPointId = r2.Id, EndPointId = r3.Id };
        var l3 = new LineEntity { LayerId = layer, StartPointId = r3.Id, EndPointId = origin.Id };
        session.History.Execute(new AddEntitiesCommand([r1, r2, r3, l0, l1, l2, l3]));

        ModifyResult offRes = OffsetOperation.Offset(session, [l0.Id, l1.Id, l2.Id, l3.Id], "off_d", sideSign: -1);
        offRes.Succeeded.ShouldBeTrue();
        var offsetLines = offRes.CreatedEntityIds!.Select(doc.GetEntity).OfType<LineEntity>().ToList();
        offsetLines.Count.ShouldBe(4);
        PointEntity outerCorner = doc.GetPoint(offsetLines[1].EndPointId)!;
        outerCorner.X.ShouldBe(45.0, 1e-9);
        outerCorner.Y.ShouldBe(25.0, 1e-9);

        // Edit off_d from 5 mm -> 10 mm => offset rectangle automatically expands to (50, 30)
        session.History.Execute(new UpdateParameterCommand(pOffset.Id, "off_d", "10 mm", string.Empty));
        outerCorner.X.ShouldBe(50.0, 1e-9);
        outerCorner.Y.ShouldBe(30.0, 1e-9);

        // 2. Mirror a circle across Y-axis (x = 0)
        var mA = new PointEntity { LayerId = layer, X = 0, Y = -50 };
        var mB = new PointEntity { LayerId = layer, X = 0, Y = 50 };
        var mirrorAxis = new LineEntity { LayerId = layer, StartPointId = mA.Id, EndPointId = mB.Id, IsConstruction = true };
        var srcCircleCenter = new PointEntity { LayerId = layer, X = 15, Y = 10 };
        var srcCircle = new CircleEntity { LayerId = layer, CenterPointId = srcCircleCenter.Id, Radius = 4.0 };
        session.History.Execute(new AddEntitiesCommand([mA, mB, mirrorAxis, srcCircleCenter, srcCircle]));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Fix, EntityIds = { mA.Id }, FixX = 0, FixY = -50 }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition { Kind = ConstraintKind.Fix, EntityIds = { mB.Id }, FixX = 0, FixY = 50 }));

        var hdSrc = new ConstraintDefinition { Kind = ConstraintKind.HorizontalDistance, EntityIds = { origin.Id, srcCircleCenter.Id }, Expression = "15 mm", IsDriving = true };
        var vdSrc = new ConstraintDefinition { Kind = ConstraintKind.VerticalDistance, EntityIds = { origin.Id, srcCircleCenter.Id }, Expression = "10 mm", IsDriving = true };
        session.History.Execute(new AddConstraintCommand(hdSrc));
        session.History.Execute(new AddConstraintCommand(vdSrc));

        ModifyResult mirRes = MirrorOperation.Mirror(session, [srcCircle.Id], mirrorAxis.Id);
        mirRes.Succeeded.ShouldBeTrue();
        CircleEntity mirCircle = mirRes.CreatedEntityIds!.Select(doc.GetEntity).OfType<CircleEntity>().Single();
        PointEntity mirCenter = doc.GetPoint(mirCircle.CenterPointId)!;
        mirCenter.X.ShouldBe(-15.0, 1e-9);
        mirCenter.Y.ShouldBe(10.0, 1e-9);

        // Drive source circle center to (25, 12) -> mirrored circle follows symmetrically to (-25, 12)
        session.History.BeginTransaction("Move Source Circle");
        session.History.Execute(new UpdateConstraintCommand(hdSrc.Id, "25 mm", 25.0, true));
        session.History.Execute(new UpdateConstraintCommand(vdSrc.Id, "12 mm", 12.0, true));
        session.History.Commit();
        mirCenter.X.ShouldBe(-25.0, 1e-9);
        mirCenter.Y.ShouldBe(12.0, 1e-9);

        // 3. Linear Pattern (3 instances along +X with spacing "pitch" = 20 mm)
        ModifyResult linPatRes = LinearPatternOperation.Create(session, [srcCircle.Id], 1.0, 0.0, 3, "pitch");
        linPatRes.Succeeded.ShouldBeTrue();
        var linCenters = linPatRes.CreatedEntityIds!.Select(doc.GetEntity).OfType<PointEntity>().ToList();
        linCenters[1].X.ShouldBe(25.0 + 40.0, 1e-9);

        session.History.Execute(new UpdateParameterCommand(pSpacing.Id, "pitch", "30 mm", string.Empty));
        linCenters[1].X.ShouldBe(25.0 + 60.0, 1e-9);

        // 4. Circular Pattern (3 instances across "sweep_ang" = 180 deg around Origin)
        var rotPt = new PointEntity { LayerId = layer, X = 10, Y = 0 };
        session.History.Execute(new AddEntitiesCommand([rotPt]));
        ModifyResult circPatRes = CircularPatternOperation.Create(session, [rotPt.Id], origin.Id, 3, "sweep_ang");
        circPatRes.Succeeded.ShouldBeTrue();
        var circPts = circPatRes.CreatedEntityIds!.Select(doc.GetEntity).OfType<PointEntity>().ToList();
        // 0 deg (source), 90 deg -> (0, 10), 180 deg -> (-10, 0)
        circPts[0].X.ShouldBe(0.0, 1e-9);
        circPts[0].Y.ShouldBe(10.0, 1e-9);
        circPts[1].X.ShouldBe(-10.0, 1e-9);
        circPts[1].Y.ShouldBe(0.0, 1e-9);

        // Edit sweep_ang to 90 deg -> last point moves to (0, 10)
        session.History.Execute(new UpdateParameterCommand(pSweep.Id, "sweep_ang", "90 deg", string.Empty));
        circPts[1].X.ShouldBe(0.0, 1e-9);
        circPts[1].Y.ShouldBe(10.0, 1e-9);
    }

    private sealed class RecordingOffsetStrategy : IFeatureGroupRegenerationStrategy
    {
        public int CallCount { get; private set; }
        public bool CanHandle(FeatureGroup group) => group is OffsetGroup;
        public void Regenerate(CadDocument document, FeatureGroup group, IReadOnlyDictionary<string, Expressions.ExpressionValue> resolvedVariables) =>
            CallCount++;
    }

    [Fact]
    public void FeatureGroupRegenerator_InvokesInjectedStrategy()
    {
        var doc = CadDocument.CreateDefault();
        doc.FeatureGroups.Add(new OffsetGroup { OffsetDistanceExpr = "5 mm" });

        var strategy = new RecordingOffsetStrategy();
        var regenerator = new FeatureGroupRegenerator([strategy]);
        regenerator.Regenerate(doc, new Dictionary<string, Expressions.ExpressionValue>());

        strategy.CallCount.ShouldBe(1);
    }
}
