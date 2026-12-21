using Avalonia;
using Avalonia.Controls;

namespace ParaDraft.App.Controls;

/// <summary>
/// Single-row toolbar panel spanning full window width that balances tool overflow equally across
/// <see cref="RibbonGroup"/> children so each group keeps its most important tools visible inline.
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
        var inputs = new RibbonGroupLayoutInput[Children.Count];

        for (int i = 0; i < Children.Count; i++)
        {
            Control child = Children[i];
            child.Measure(infiniteMeasure);
            inputs[i] = child is RibbonGroup group
                ? group.BuildLayoutInput(infiniteMeasure)
                : new RibbonGroupLayoutInput([child.DesiredSize.Width], 0.0, 0.0, 0.0, 1);
        }

        int[] visibleCounts = RibbonOverflowCalculator.ComputeVisibleCounts(inputs, availableSize.Width);
        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i] is RibbonGroup group && group.VisibleItemCount != visibleCounts[i])
            {
                group.VisibleItemCount = visibleCounts[i];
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
            : availableSize.Width;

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
