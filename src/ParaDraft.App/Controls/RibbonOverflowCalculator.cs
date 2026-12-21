namespace ParaDraft.App.Controls;

public readonly record struct RibbonGroupLayoutInput(
    IReadOnlyList<double> ItemWidths,
    double ChromeWidth,
    double OverflowButtonWidth,
    double MinContentWidth = 0.0,
    int MinVisibleItems = 1);

/// <summary>
/// Computes balanced per-group visible item counts so every group keeps its most important
/// (leftmost) tools inline and overflows trailing tools equally across groups into "⋯" flyouts.
/// </summary>
public static class RibbonOverflowCalculator
{
    public static int[] ComputeVisibleCounts(
        IReadOnlyList<RibbonGroupLayoutInput> groups,
        double availableWidth)
    {
        ArgumentNullException.ThrowIfNull(groups);

        int count = groups.Count;
        var visible = new int[count];
        for (int i = 0; i < count; i++)
        {
            visible[i] = groups[i].ItemWidths.Count;
        }

        if (count == 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth))
        {
            return visible;
        }

        double totalWidth = ComputeTotalWidth(groups, visible);

        // Pass 1: equal water-filling down to each group's MinVisibleItems.
        ReduceEqually(groups, visible, ref totalWidth, availableWidth, respectMinVisible: true);

        // Pass 2: extreme narrow fallback down to 0 visible items.
        if (totalWidth > availableWidth)
        {
            ReduceEqually(groups, visible, ref totalWidth, availableWidth, respectMinVisible: false);
        }

        // Cleanup: never leave a single item hidden behind "⋯" if it fits in place of the overflow button.
        for (int i = 0; i < count; i++)
        {
            int itemCount = groups[i].ItemWidths.Count;
            if (visible[i] != itemCount - 1) continue;

            double currentWidth = ComputeGroupWidth(groups[i], visible[i]);
            double expandedWidth = ComputeGroupWidth(groups[i], itemCount);
            double candidateTotal = totalWidth - currentWidth + expandedWidth;
            if (candidateTotal <= availableWidth)
            {
                visible[i] = itemCount;
                totalWidth = candidateTotal;
            }
        }

        return visible;
    }

    public static double ComputeGroupWidth(RibbonGroupLayoutInput group, int visibleCount)
    {
        int totalItems = group.ItemWidths.Count;
        int clamped = Math.Clamp(visibleCount, 0, totalItems);

        double contentWidth = 0.0;
        for (int i = 0; i < clamped; i++)
        {
            contentWidth += group.ItemWidths[i];
        }

        if (clamped < totalItems)
        {
            contentWidth += group.OverflowButtonWidth;
        }

        return Math.Max(group.MinContentWidth, contentWidth) + group.ChromeWidth;
    }

    private static double ComputeTotalWidth(IReadOnlyList<RibbonGroupLayoutInput> groups, int[] visible)
    {
        double total = 0.0;
        for (int i = 0; i < groups.Count; i++)
        {
            total += ComputeGroupWidth(groups[i], visible[i]);
        }

        return total;
    }

    private static void ReduceEqually(
        IReadOnlyList<RibbonGroupLayoutInput> groups,
        int[] visible,
        ref double totalWidth,
        double availableWidth,
        bool respectMinVisible)
    {
        while (totalWidth > availableWidth)
        {
            int bestIndex = -1;
            int bestVisible = -1;
            int bestTotalItems = -1;

            for (int i = 0; i < groups.Count; i++)
            {
                int itemCount = groups[i].ItemWidths.Count;
                int floor = respectMinVisible
                    ? Math.Clamp(groups[i].MinVisibleItems, 0, itemCount)
                    : 0;

                if (visible[i] <= floor) continue;

                if (bestIndex == -1 ||
                    visible[i] > bestVisible ||
                    (visible[i] == bestVisible && itemCount > bestTotalItems) ||
                    (visible[i] == bestVisible && itemCount == bestTotalItems && i > bestIndex))
                {
                    bestIndex = i;
                    bestVisible = visible[i];
                    bestTotalItems = itemCount;
                }
            }

            if (bestIndex == -1)
            {
                break;
            }

            double before = ComputeGroupWidth(groups[bestIndex], visible[bestIndex]);
            visible[bestIndex]--;
            double after = ComputeGroupWidth(groups[bestIndex], visible[bestIndex]);
            totalWidth += after - before;
        }
    }
}
