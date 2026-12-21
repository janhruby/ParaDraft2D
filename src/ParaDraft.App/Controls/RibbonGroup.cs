using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Metadata;
using AvaloniaControls = Avalonia.Controls.Controls;

namespace ParaDraft.App.Controls;

/// <summary>
/// Color-coded toolbar group card that keeps its highest-priority (leftmost) tools inline and
/// overflows trailing tools into a compact "⋯" flyout button when horizontal space is constrained.
/// </summary>
public sealed class RibbonGroup : Border
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<RibbonGroup, string?>(nameof(Title));

    public static readonly StyledProperty<IBrush?> TitleBrushProperty =
        AvaloniaProperty.Register<RibbonGroup, IBrush?>(nameof(TitleBrush));

    public static readonly StyledProperty<int> MinVisibleItemsProperty =
        AvaloniaProperty.Register<RibbonGroup, int>(nameof(MinVisibleItems), 1);

    public static readonly StyledProperty<int> VisibleItemCountProperty =
        AvaloniaProperty.Register<RibbonGroup, int>(nameof(VisibleItemCount), int.MaxValue);

    private readonly TextBlock _titleText;
    private readonly StackPanel _inlinePanel;
    private readonly Button _moreButton;
    private readonly Flyout _flyout;
    private readonly Border _flyoutHost;
    private readonly WrapPanel _flyoutPanel;
    private readonly List<double> _cachedItemWidths = [];
    private double _cachedOverflowButtonWidth = 28.0;
    private int _appliedVisibleCount = -1;

    protected override Type StyleKeyOverride => typeof(Border);

    public RibbonGroup()
    {
        _titleText = new TextBlock
        {
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _titleText.Classes.Add("ribbon-group-title");

        _inlinePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        _flyoutPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            MaxWidth = 420
        };

        _flyoutHost = new Border
        {
            Padding = new Thickness(6),
            Background = new SolidColorBrush(Color.Parse("#1B1F27")),
            CornerRadius = new CornerRadius(6),
            Child = _flyoutPanel
        };

        _flyout = new Flyout
        {
            Content = _flyoutHost,
            Placement = PlacementMode.BottomEdgeAlignedLeft
        };

        _flyoutPanel.AddHandler(Button.ClickEvent, (_, _) => _flyout.Hide(), handledEventsToo: true);

        _moreButton = new Button
        {
            Content = "⋯",
            FontSize = 13,
            MinWidth = 26,
            Flyout = _flyout,
            IsVisible = false
        };
        _moreButton.Classes.Add("cad-tool");
        _moreButton.Classes.Add("compact");
        _moreButton.Classes.Add("ribbon-more");

        var contentRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                _inlinePanel,
                _moreButton
            }
        };

        Child = new StackPanel
        {
            Spacing = 1,
            Children =
            {
                _titleText,
                contentRow
            }
        };

        Items.CollectionChanged += OnItemsCollectionChanged;
        Classes.CollectionChanged += (_, _) => SyncFlyoutHostClasses();
    }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public IBrush? TitleBrush { get => GetValue(TitleBrushProperty); set => SetValue(TitleBrushProperty, value); }
    public int MinVisibleItems { get => GetValue(MinVisibleItemsProperty); set => SetValue(MinVisibleItemsProperty, value); }
    public int VisibleItemCount { get => GetValue(VisibleItemCountProperty); set => SetValue(VisibleItemCountProperty, value); }

    [Content]
    public AvaloniaControls Items { get; } = [];

    internal RibbonGroupLayoutInput BuildLayoutInput(Size infiniteMeasure)
    {
        while (_cachedItemWidths.Count < Items.Count)
        {
            _cachedItemWidths.Add(0.0);
        }

        if (_cachedItemWidths.Count > Items.Count)
        {
            _cachedItemWidths.RemoveRange(Items.Count, _cachedItemWidths.Count - Items.Count);
        }

        for (int i = 0; i < _inlinePanel.Children.Count && i < _cachedItemWidths.Count; i++)
        {
            double w = _inlinePanel.Children[i].DesiredSize.Width;
            if (w > 0.0)
            {
                _cachedItemWidths[i] = w;
            }
        }

        for (int i = 0; i < Items.Count; i++)
        {
            if (_cachedItemWidths[i] <= 0.0)
            {
                Items[i].Measure(infiniteMeasure);
                _cachedItemWidths[i] = Items[i].DesiredSize.Width;
            }
        }

        if (_moreButton.IsVisible && _moreButton.DesiredSize.Width > 0.0)
        {
            _cachedOverflowButtonWidth = _moreButton.DesiredSize.Width;
        }

        double chromeWidth = Padding.Left + Padding.Right
            + BorderThickness.Left + BorderThickness.Right
            + Margin.Left + Margin.Right;

        return new RibbonGroupLayoutInput(
            _cachedItemWidths.ToArray(),
            chromeWidth,
            _cachedOverflowButtonWidth,
            MinContentWidth: 0.0,
            MinVisibleItems: MinVisibleItems);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TitleProperty)
        {
            _titleText.Text = Title;
            UpdateOverflowTooltip();
        }
        else if (change.Property == TitleBrushProperty)
        {
            _titleText.Foreground = TitleBrush;
        }
        else if (change.Property == DataContextProperty)
        {
            _flyoutHost.DataContext = DataContext;
        }
        else if (change.Property == VisibleItemCountProperty)
        {
            ApplyVisibleItemCount();
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _cachedItemWidths.Clear();
        _appliedVisibleCount = -1;
        ApplyVisibleItemCount();
        InvalidateMeasure();
    }

    private void ApplyVisibleItemCount()
    {
        int clamped = Math.Clamp(VisibleItemCount, 0, Items.Count);
        int currentMounted = _inlinePanel.Children.Count + _flyoutPanel.Children.Count;
        if (_appliedVisibleCount == clamped && currentMounted == Items.Count)
        {
            return;
        }

        if (clamped == Items.Count)
        {
            _flyout.Hide();
        }
        else
        {
            SyncFlyoutHostClasses();
            _flyoutHost.DataContext = DataContext;
        }

        _inlinePanel.Children.Clear();
        _flyoutPanel.Children.Clear();

        for (int i = 0; i < Items.Count; i++)
        {
            if (i < clamped)
            {
                _inlinePanel.Children.Add(Items[i]);
            }
            else
            {
                _flyoutPanel.Children.Add(Items[i]);
            }
        }

        _appliedVisibleCount = clamped;
        _moreButton.IsVisible = clamped < Items.Count;
        UpdateOverflowTooltip();
        InvalidateMeasure();
    }

    private void UpdateOverflowTooltip()
    {
        int hidden = Math.Max(0, Items.Count - Math.Clamp(VisibleItemCount, 0, Items.Count));
        string label = string.IsNullOrWhiteSpace(Title) ? "tools" : $"{Title} tools";
        ToolTip.SetTip(_moreButton, hidden > 0 ? $"More {label} ({hidden})" : $"More {label}");
    }

    private void SyncFlyoutHostClasses()
    {
        _flyoutHost.Classes.Clear();
        foreach (string cls in Classes)
        {
            if (!string.IsNullOrEmpty(cls) && cls[0] != ':')
            {
                _flyoutHost.Classes.Add(cls);
            }
        }
    }
}
