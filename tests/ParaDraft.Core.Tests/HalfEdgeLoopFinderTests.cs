using ParaDraft.Core;
using Shouldly;
using Xunit;

namespace ParaDraft.Core.Tests;

public class HalfEdgeLoopFinderTests
{
    [Fact]
    public void FindClosedLoops_SimpleRectangle_ReturnsOneOuterLoop()
    {
        var p0 = new Vec2(0, 0);
        var p1 = new Vec2(100, 0);
        var p2 = new Vec2(100, 50);
        var p3 = new Vec2(0, 50);

        var loops = HalfEdgeLoopFinder.FindClosedLoops([
            new ProfileLineSegment(Guid.NewGuid(), p0, p1),
            new ProfileLineSegment(Guid.NewGuid(), p1, p2),
            new ProfileLineSegment(Guid.NewGuid(), p2, p3),
            new ProfileLineSegment(Guid.NewGuid(), p3, p0)
        ]);

        loops.Count.ShouldBe(1);
        loops[0].IsHole.ShouldBeFalse();
        loops[0].SignedArea.ShouldBe(5000.0, 1e-6);
    }

    [Fact]
    public void FindClosedLoops_RectangleWithCircularHole_ClassifiesOuterAndHole()
    {
        var p0 = new Vec2(0, 0);
        var p1 = new Vec2(100, 0);
        var p2 = new Vec2(100, 60);
        var p3 = new Vec2(0, 60);

        var loops = HalfEdgeLoopFinder.FindClosedLoops([
            new ProfileLineSegment(Guid.NewGuid(), p0, p1),
            new ProfileLineSegment(Guid.NewGuid(), p1, p2),
            new ProfileLineSegment(Guid.NewGuid(), p2, p3),
            new ProfileLineSegment(Guid.NewGuid(), p3, p0),
            new ProfileFullCircle(Guid.NewGuid(), new Vec2(50, 30), 10.0)
        ]);

        loops.Count.ShouldBe(2);
        loops[0].IsHole.ShouldBeFalse();
        loops[0].SignedArea.ShouldBe(6000.0, 1e-6);
        loops[1].IsHole.ShouldBeTrue();
        loops[1].ParentLoopIndex.ShouldBe(0);
        loops[1].SignedArea.ShouldBe(Math.PI * 100.0, 1e-6);
    }

    [Fact]
    public void FindClosedLoops_TwoAdjacentRectanglesSharingEdge_ReturnsTwoFaces()
    {
        var loops = HalfEdgeLoopFinder.FindClosedLoops([
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(0, 0), new Vec2(10, 0)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(10, 0), new Vec2(20, 0)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(20, 0), new Vec2(20, 10)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(20, 10), new Vec2(10, 10)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(10, 10), new Vec2(0, 10)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(0, 10), new Vec2(0, 0)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(10, 0), new Vec2(10, 10))
        ]);

        loops.Count.ShouldBe(2);
        foreach (var loop in loops)
        {
            loop.IsHole.ShouldBeFalse();
            loop.SignedArea.ShouldBe(100.0, 1e-6);
        }
    }

    [Fact]
    public void FindClosedLoops_CrossingLinesWithOverhangs_SplitsAndPrunesDanglingEnds()
    {
        // Four crossing lines forming a 10x10 square inside [0..10] x [0..10] with 5mm tails
        var loops = HalfEdgeLoopFinder.FindClosedLoops([
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(-5, 0), new Vec2(15, 0)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(-5, 10), new Vec2(15, 10)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(0, -5), new Vec2(0, 15)),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(10, -5), new Vec2(10, 15))
        ]);

        loops.Count.ShouldBe(1);
        loops[0].SignedArea.ShouldBe(100.0, 1e-6);
    }

    [Fact]
    public void FindClosedLoops_RoundedSlotWithArcs_ComputesExactArea()
    {
        // Slot: center-to-center = 40mm, radius = 10mm
        // Area = rectangle (40 * 20) + circle (pi * 10^2) = 800 + 100*pi
        var loops = HalfEdgeLoopFinder.FindClosedLoops([
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(0, -10), new Vec2(40, -10)),
            new ProfileArcSegment(Guid.NewGuid(), new Vec2(40, 0), 10.0, new Vec2(40, -10), new Vec2(40, 10), true),
            new ProfileLineSegment(Guid.NewGuid(), new Vec2(40, 10), new Vec2(0, 10)),
            new ProfileArcSegment(Guid.NewGuid(), new Vec2(0, 0), 10.0, new Vec2(0, 10), new Vec2(0, -10), true)
        ]);

        loops.Count.ShouldBe(1);
        loops[0].IsHole.ShouldBeFalse();
        loops[0].SignedArea.ShouldBe(800.0 + Math.PI * 100.0, 1e-6);
    }
}
