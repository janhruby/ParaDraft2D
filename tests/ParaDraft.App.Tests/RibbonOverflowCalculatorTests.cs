using ParaDraft.App.Controls;
using Shouldly;
using Xunit;

namespace ParaDraft.App.Tests;

public class RibbonOverflowCalculatorTests
{
    private static RibbonGroupLayoutInput MakeGroup(int itemCount, double itemWidth = 44.0, double chrome = 18.0, double overflowBtn = 28.0, int minVisible = 1) =>
        new(Enumerable.Repeat(itemWidth, itemCount).ToArray(), chrome, overflowBtn, MinContentWidth: 0.0, MinVisibleItems: minVisible);

    // Mirrors the real ParaDraft2D group item counts: Drawing(11), Tools(14), Constraints(13), Dimensions(7), Annotations(6)
    private static readonly RibbonGroupLayoutInput[] RealGroups =
    [
        MakeGroup(11),
        MakeGroup(14),
        MakeGroup(13),
        MakeGroup(7),
        MakeGroup(6)
    ];

    [Fact]
    public void FullWidth_ShowsAllItemsInEveryGroup()
    {
        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, 2500.0);
        visible.ShouldBe([11, 14, 13, 7, 6]);
    }

    [Fact]
    public void MediumWidth1440_OverflowsEquallyAndKeepsEveryGroupVisible()
    {
        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, 1440.0);

        for (int i = 0; i < RealGroups.Length; i++)
        {
            visible[i].ShouldBeGreaterThanOrEqualTo(1);
        }

        // Among groups that actually overflowed, visible counts should differ by at most 1.
        int[] overflowedVisible = RealGroups
            .Select((g, i) => (Visible: visible[i], Total: g.ItemWidths.Count))
            .Where(x => x.Visible < x.Total)
            .Select(x => x.Visible)
            .ToArray();

        overflowedVisible.Length.ShouldBeGreaterThan(0);
        (overflowedVisible.Max() - overflowedVisible.Min()).ShouldBeLessThanOrEqualTo(1);

        double total = RealGroups.Select((g, i) => RibbonOverflowCalculator.ComputeGroupWidth(g, visible[i])).Sum();
        total.ShouldBeLessThanOrEqualTo(1440.0);
    }

    [Fact]
    public void NarrowWidth900_ShrinksGroupsEquallyWithoutStarvingSmallGroups()
    {
        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, 900.0);

        for (int i = 0; i < RealGroups.Length; i++)
        {
            visible[i].ShouldBeGreaterThanOrEqualTo(1);
        }

        (visible.Max() - visible.Min()).ShouldBeLessThanOrEqualTo(1);

        double total = RealGroups.Select((g, i) => RibbonOverflowCalculator.ComputeGroupWidth(g, visible[i])).Sum();
        total.ShouldBeLessThanOrEqualTo(900.0);
    }

    [Fact]
    public void VeryNarrowWidth480_KeepsTopToolInEveryGroup()
    {
        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, 480.0);
        visible.ShouldBe([1, 1, 1, 1, 1]);
    }

    [Fact]
    public void ExtremelyNarrowWidth100_FallsBackToZeroVisibleItems()
    {
        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, 100.0);
        visible.ShouldBe([0, 0, 0, 0, 0]);
    }

    [Fact]
    public void InfiniteOrNaNWidth_DoesNotOverflow()
    {
        RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, double.PositiveInfinity)
            .ShouldBe([11, 14, 13, 7, 6]);
        RibbonOverflowCalculator.ComputeVisibleCounts(RealGroups, double.NaN)
            .ShouldBe([11, 14, 13, 7, 6]);
    }

    [Fact]
    public void CleanupPass_AvoidsPointlessSingleItemOverflowWhenFinalItemFits()
    {
        // Two groups with 3 items each: itemWidth=24, overflowBtn=28, chrome=10.
        // All expanded = 2 * (72 + 10) = 164.
        // If one item overflows (2 visible + 28 overflow button = 76 + 10 = 86), that's wider than 3 visible (82)!
        // At availableWidth = 164, cleanup ensures neither group hides 1 item behind a wider overflow button.
        RibbonGroupLayoutInput[] groups =
        [
            MakeGroup(3, itemWidth: 24.0, chrome: 10.0, overflowBtn: 28.0),
            MakeGroup(3, itemWidth: 24.0, chrome: 10.0, overflowBtn: 28.0)
        ];

        int[] visible = RibbonOverflowCalculator.ComputeVisibleCounts(groups, 164.0);
        visible.ShouldBe([3, 3]);

        // Even when total is slightly below 2*82=164 (say 155), cleanup should restore a group if it fits:
        // Wait: at 160, 1 group with 2 items (86) + 1 group with 1 item (62) = 148.
        // Expanding the 2-item group to 3 items (82) brings total to 144 <= 160!
        int[] visibleNarrow = RibbonOverflowCalculator.ComputeVisibleCounts(groups, 160.0);
        visibleNarrow[0].ShouldNotBe(2);
        visibleNarrow[1].ShouldNotBe(2);
    }
}
