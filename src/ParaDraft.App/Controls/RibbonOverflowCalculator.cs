namespace ParaDraft.App.Controls;

public readonly record struct RibbonGroupMetrics(
    double ExpandedWidth,
    double CollapsedWidth,
    int CollapsePriority);

public static class RibbonOverflowCalculator
{
    public static bool[] ComputeCollapsed(IReadOnlyList<RibbonGroupMetrics> groups, double availableWidth)
    {
        ArgumentNullException.ThrowIfNull(groups);

        int count = groups.Count;
        var collapsed = new bool[count];
        if (count == 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth))
        {
            return collapsed;
        }

        double totalWidth = 0.0;
        for (int i = 0; i < count; i++)
        {
            totalWidth += groups[i].ExpandedWidth;
        }

        while (totalWidth > availableWidth)
        {
            int bestIndex = -1;
            int bestPriority = int.MinValue;

            for (int i = 0; i < count; i++)
            {
                if (collapsed[i]) continue;

                int priority = groups[i].CollapsePriority;
                if (priority == int.MinValue) continue;

                if (bestIndex == -1 || priority > bestPriority || (priority == bestPriority && i > bestIndex))
                {
                    bestIndex = i;
                    bestPriority = priority;
                }
            }

            if (bestIndex == -1)
            {
                break;
            }

            collapsed[bestIndex] = true;
            totalWidth -= Math.Max(0.0, groups[bestIndex].ExpandedWidth - groups[bestIndex].CollapsedWidth);
        }

        return collapsed;
    }
}
