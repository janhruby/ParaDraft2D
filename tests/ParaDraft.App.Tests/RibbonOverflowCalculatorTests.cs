using ParaDraft.App.Controls;
using Shouldly;
using Xunit;

namespace ParaDraft.App.Tests;

public class RibbonOverflowCalculatorTests
{
    private static readonly RibbonGroupMetrics[] FiveGroups =
    [
        new(500, 110, 1), // Drawing
        new(650, 110, 2), // Tools & Modify
        new(580, 110, 3), // Constraints
        new(320, 110, 4), // Dimensions
        new(280, 110, 5)  // Annotations & Sheets
    ];

    [Fact]
    public void EverythingFits_CollapsesNoGroups()
    {
        bool[] result = RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 2500);
        result.ShouldBe([false, false, false, false, false]);
    }

    [Fact]
    public void SlightlyTooNarrow_CollapsesOnlyHighestPriorityGroup()
    {
        // Total expanded = 2330; saving 170 by collapsing index 4 brings total to 2160 <= 2200
        bool[] result = RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 2200);
        result.ShouldBe([false, false, false, false, true]);
    }

    [Fact]
    public void ProgressivelyNarrower_CollapsesInPriorityOrder5To1()
    {
        // Expanded total = 2330
        // Collapse #4 (prio 5): -170 -> 2160
        // Collapse #3 (prio 4): -210 -> 1950
        // Collapse #2 (prio 3): -470 -> 1480
        // Collapse #1 (prio 2): -540 -> 940
        // Collapse #0 (prio 1): -390 -> 550
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 2000).ShouldBe([false, false, false, true, true]);
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 1600).ShouldBe([false, false, true, true, true]);
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 1200).ShouldBe([false, true, true, true, true]);
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 700).ShouldBe([true, true, true, true, true]);
    }

    [Fact]
    public void ExtremelyNarrow_CollapsesAllGroups()
    {
        bool[] result = RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, 50);
        result.ShouldBe([true, true, true, true, true]);
    }

    [Fact]
    public void InfiniteAvailableWidth_CollapsesNothing()
    {
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, double.PositiveInfinity)
            .ShouldBe([false, false, false, false, false]);
        RibbonOverflowCalculator.ComputeCollapsed(FiveGroups, double.NaN)
            .ShouldBe([false, false, false, false, false]);
    }

    [Fact]
    public void TiedPriorities_CollapseLargerIndexFirst()
    {
        RibbonGroupMetrics[] tied =
        [
            new(300, 100, 2),
            new(300, 100, 2),
            new(300, 100, 2)
        ];

        RibbonOverflowCalculator.ComputeCollapsed(tied, 750).ShouldBe([false, false, true]);
        RibbonOverflowCalculator.ComputeCollapsed(tied, 550).ShouldBe([false, true, true]);
    }
}
