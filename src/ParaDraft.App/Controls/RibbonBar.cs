using Avalonia;
using Avalonia.Controls;

namespace ParaDraft.App.Controls;

/// <summary>
/// Single-row toolbar panel spanning full window width that collapses <see cref="RibbonGroup"/>
/// children into "More" flyouts by priority when available horizontal space is insufficient.
/// </summary>
public sealed class RibbonBar : Panel
{
    public RibbonBar()
    {
        ClipToBounds = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var infiniteMeasure = new Size(double.PositiveInfinity, availableSize.Height);
        var metrics = new RibbonGroupMetrics[Children.Count];

        for (int i = 0; i < Children.Count; i++)
        {
            Control child = Children[i];
            child.Measure(infiniteMeasure);
            metrics[i] = child is RibbonGroup group
                ? new RibbonGroupMetrics(group.ExpandedWidth, group.CollapsedWidth, group.CollapsePriority)
                : new RibbonGroupMetrics(child.DesiredSize.Width, child.DesiredSize.Width, int.MinValue);
        }

        bool[] targetCollapsed = RibbonOverflowCalculator.ComputeCollapsed(metrics, availableSize.Width);
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i] is RibbonGroup group && group.IsCollapsed != targetCollapsed[i])
            {
                group.IsCollapsed = targetCollapsed[i];
                group.Measure(infiniteMeasure);
            }
        }

        double totalWidth = 0.0;
        double maxHeight = 0.0;
        foreach (Control child in Children)
        {
            totalWidth += child.DesiredSize.Width;
            maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
        }

        double desiredWidth = double.IsInfinity(availableSize.Width)
            ? totalWidth
            : Math.Min(totalWidth, availableSize.Width);

        return new Size(desiredWidth, maxHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0.0;
        foreach (Control child in Children)
        {
            double w = child.DesiredSize.Width;
            child.Arrange(new Rect(x, 0.0, w, finalSize.Height));
            x += w;
        }

        return finalSize;
    }
}
