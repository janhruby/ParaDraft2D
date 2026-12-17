using ParaDraft.Core;
using Shouldly;
using Xunit;

namespace ParaDraft.Core.Tests;

public class CoreMathAndUnitsTests
{
    [Fact]
    public void CameraState_WorldToScreenAndBack_RoundTrips()
    {
        var camera = new CameraState(PanX: 25.0, PanY: -12.5, ZoomPxPerMm: 4.5);
        var world = new Vec2(42.75, 19.25);

        Vec2 screen = camera.WorldToScreen(world, 1280, 720);
        Vec2 roundTripped = camera.ScreenToWorld(screen, 1280, 720);

        roundTripped.X.ShouldBe(world.X, 1e-12);
        roundTripped.Y.ShouldBe(world.Y, 1e-12);

        // Verify +Y up in world maps to -Y down on screen
        Vec2 higherWorld = new(world.X, world.Y + 10.0);
        Vec2 higherScreen = camera.WorldToScreen(higherWorld, 1280, 720);
        higherScreen.Y.ShouldBeLessThan(screen.Y);
    }

    [Theory]
    [InlineData("mm", UnitCategory.Length, 1.0)]
    [InlineData("cm", UnitCategory.Length, 10.0)]
    [InlineData("m", UnitCategory.Length, 1000.0)]
    [InlineData("in", UnitCategory.Length, 25.4)]
    [InlineData("ft", UnitCategory.Length, 304.8)]
    [InlineData("deg", UnitCategory.Angle, Math.PI / 180.0)]
    [InlineData("rad", UnitCategory.Angle, 1.0)]
    public void UnitConverter_AllSpecTokens_ReturnExactMultipliers(
        string token,
        UnitCategory expectedCategory,
        double expectedMultiplier)
    {
        UnitConverter.TryParseUnitToken(token, out UnitCategory cat, out double mult).ShouldBeTrue();
        cat.ShouldBe(expectedCategory);
        mult.ShouldBe(expectedMultiplier, 1e-15);
    }

    [Fact]
    public void Geometry2D_Intersections_AreExact()
    {
        Geometry2D.IntersectSegments(
            new Vec2(0, 0), new Vec2(10, 10),
            new Vec2(0, 10), new Vec2(10, 0),
            out Vec2 hit).ShouldBeTrue();
        hit.X.ShouldBe(5.0, 1e-9);
        hit.Y.ShouldBe(5.0, 1e-9);

        var lc = Geometry2D.IntersectLineCircle(
            new Vec2(-20, 0), new Vec2(20, 0),
            new Vec2(0, 0), 10.0);
        lc.Count.ShouldBe(2);
        lc.Select(p => p.X).OrderBy(x => x).ToArray()[0].ShouldBe(-10.0, 1e-9);
        lc.Select(p => p.X).OrderBy(x => x).ToArray()[1].ShouldBe(10.0, 1e-9);

        var cc = Geometry2D.IntersectCircleCircle(
            new Vec2(0, 0), 5.0,
            new Vec2(8, 0), 5.0);
        cc.Count.ShouldBe(2);
        foreach (Vec2 p in cc)
        {
            p.X.ShouldBe(4.0, 1e-9);
            Math.Abs(p.Y).ShouldBe(3.0, 1e-9);
        }
    }

    [Fact]
    public void SpatialGridIndex_InsertUpdateRemoveAndLargeQuery_WorksAccurately()
    {
        var index = new SpatialGridIndex<int>(cellSizeMm: 20.0);
        for (int i = 0; i < 10_000; i++)
        {
            double x = (i % 100) * 10.0;
            double y = (i / 100) * 10.0;
            index.Insert(i, new BoundingBox2D(x, y, x + 5.0, y + 5.0));
        }
        index.Count.ShouldBe(10_000);

        var hits = index.Query(new BoundingBox2D(101, 101, 104, 104));
        hits.ShouldContain(1010); // (100, 100) -> (105, 105)
        hits.Count.ShouldBe(1);

        index.Update(1010, new BoundingBox2D(500, 500, 505, 505));
        index.Query(new BoundingBox2D(101, 101, 104, 104)).ShouldBeEmpty();
        index.QueryPoint(new Vec2(502, 502), 1.0).ShouldContain(1010);

        index.Remove(1010).ShouldBeTrue();
        index.Count.ShouldBe(9_999);
    }
}
