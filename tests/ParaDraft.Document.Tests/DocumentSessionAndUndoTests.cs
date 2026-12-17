using ParaDraft.Document;
using ParaDraft.Solver;
using Shouldly;
using Xunit;

namespace ParaDraft.Document.Tests;

public class DocumentSessionAndUndoTests
{
    [Fact]
    public void TransactionBatching_RectangleAndParameterEdit_UndoRestoresExactState()
    {
        var doc = CadDocument.CreateDefault("MountingBracket");
        var session = new DocumentSession(doc);
        Guid geomLayerId = doc.Layers[0].Id;
        PointEntity origin = doc.Entities.OfType<PointEntity>().Single(p => p.IsOrigin);

        var paramW = new ParameterDefinition { Name = "plate_w", Expression = "80 mm", Comment = "Width" };
        var paramH = new ParameterDefinition { Name = "plate_h", Expression = "plate_w / 2", Comment = "Height" };
        session.History.Execute(new AddParameterCommand(paramW));
        session.History.Execute(new AddParameterCommand(paramH));

        var p1 = new PointEntity { LayerId = geomLayerId, X = 75, Y = 2 };
        var p2 = new PointEntity { LayerId = geomLayerId, X = 78, Y = 39 };
        var p3 = new PointEntity { LayerId = geomLayerId, X = -1, Y = 41 };
        var l0 = new LineEntity { LayerId = geomLayerId, StartPointId = origin.Id, EndPointId = p1.Id };
        var l1 = new LineEntity { LayerId = geomLayerId, StartPointId = p1.Id, EndPointId = p2.Id };
        var l2 = new LineEntity { LayerId = geomLayerId, StartPointId = p2.Id, EndPointId = p3.Id };
        var l3 = new LineEntity { LayerId = geomLayerId, StartPointId = p3.Id, EndPointId = origin.Id };

        session.History.BeginTransaction("Create Parametric Rectangle");
        session.History.Execute(new AddEntitiesCommand([p1, p2, p3, l0, l1, l2, l3]));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Horizontal, EntityIds = { l0.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Vertical, EntityIds = { l1.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Horizontal, EntityIds = { l2.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Vertical, EntityIds = { l3.Id } }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Distance, EntityIds = { origin.Id, p1.Id }, Expression = "plate_w", IsDriving = true }));
        session.History.Execute(new AddConstraintCommand(new ConstraintDefinition
            { Kind = ConstraintKind.Distance, EntityIds = { p1.Id, p2.Id }, Expression = "plate_h", IsDriving = true }));
        session.History.Commit();

        session.LastSolveResult!.Status.ShouldBe(SolveStatus.FullyConstrained);
        session.LastSolveResult.DegreesOfFreedom.ShouldBe(0);
        p2.X.ShouldBe(80.0, 1e-9);
        p2.Y.ShouldBe(40.0, 1e-9);

        // Edit parameter plate_w: 80 -> 120 -> plate_h automatically becomes 60
        session.History.Execute(new UpdateParameterCommand(paramW.Id, "plate_w", "120 mm", "Width"));
        paramW.EvaluatedMm.ShouldBe(120.0, 1e-9);
        paramH.EvaluatedMm.ShouldBe(60.0, 1e-9);
        p2.X.ShouldBe(120.0, 1e-9);
        p2.Y.ShouldBe(60.0, 1e-9);

        // Undo parameter edit -> restores 80x40
        session.History.Undo().ShouldBeTrue();
        paramW.EvaluatedMm.ShouldBe(80.0, 1e-9);
        paramH.EvaluatedMm.ShouldBe(40.0, 1e-9);
        p2.X.ShouldBe(80.0, 1e-9);
        p2.Y.ShouldBe(40.0, 1e-9);

        // Single Undo removes entire batched rectangle transaction
        session.History.Undo().ShouldBeTrue();
        doc.Entities.Count.ShouldBe(1); // Only Origin remains
        doc.Constraints.ShouldBeEmpty();

        // Redo restores rectangle and re-solves cleanly
        session.History.Redo().ShouldBeTrue();
        p2.X.ShouldBe(80.0, 1e-9);
        p2.Y.ShouldBe(40.0, 1e-9);
        session.LastSolveResult.DegreesOfFreedom.ShouldBe(0);
    }

    [Fact]
    public void TransactionRollbackAndDragCommit_MaintainConsistentUndoStack()
    {
        var doc = CadDocument.CreateDefault();
        var session = new DocumentSession(doc);
        Guid geomLayerId = doc.Layers[0].Id;

        var freePt = new PointEntity { LayerId = geomLayerId, X = 10.0, Y = 20.0 };
        session.History.Execute(new AddEntitiesCommand([freePt]));

        // Aborted transaction leaves document untouched
        session.History.BeginTransaction("Aborted");
        session.History.Execute(new AddEntitiesCommand([new PointEntity { LayerId = geomLayerId, X = 99, Y = 99 }]));
        session.History.Rollback();
        doc.Entities.Count.ShouldBe(2); // Origin + freePt

        // PreviewDrag moves without pushing undo step; CommitDrag pushes 1 MovePointsCommand
        var preDrag = new Dictionary<Guid, (double X, double Y)> { [freePt.Id] = (freePt.X, freePt.Y) };
        int undoCountBefore = session.History.UndoStack.Count;

        session.PreviewDrag(new DragTarget(freePt.Id, 45.0, 55.0));
        freePt.X.ShouldBe(45.0, 1e-6);
        freePt.Y.ShouldBe(55.0, 1e-6);
        session.History.UndoStack.Count.ShouldBe(undoCountBefore);

        session.CommitDrag(preDrag);
        session.History.UndoStack.Count.ShouldBe(undoCountBefore + 1);

        session.History.Undo().ShouldBeTrue();
        freePt.X.ShouldBe(10.0, 1e-12);
        freePt.Y.ShouldBe(20.0, 1e-12);
    }
}
