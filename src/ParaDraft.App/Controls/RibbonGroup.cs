using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Metadata;
using AvaloniaControls = Avalonia.Controls.Controls;

namespace ParaDraft.App.Controls;

/// <summary>
/// Color-coded toolbar group card that keeps all tools inline when space permits and
/// overflows the entire group into a "⋯ More ▾" flyout button when space is constrained.
/// </summary>
public sealed class RibbonGroup : Border
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<RibbonGroup, string?>(nameof(Title));

    public static readonly StyledProperty<IBrush?> TitleBrushProperty =
        AvaloniaProperty.Register<RibbonGroup, IBrush?>(nameof(TitleBrush));

    public static readonly StyledProperty<int> CollapsePriorityProperty =
        AvaloniaProperty.Register<RibbonGroup, int>(nameof(CollapsePriority));

    public static readonly StyledProperty<bool> IsCollapsedProperty =
        AvaloniaProperty.Register<RibbonGroup, bool>(nameof(IsCollapsed));

    private readonly TextBlock _titleText;
    private readonly StackPanel _inlinePanel;
    private readonly Button _moreButton;
    private readonly Flyout _flyout;
    private readonly Border _flyoutHost;
    private readonly WrapPanel _flyoutPanel;

    protected override Type StyleKeyOverride => typeof(Border);

    public RibbonGroup()
    {
        _titleText = new TextBlock();
        _titleText.Classes.Add("ribbon-group-title");

        _inlinePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };

        _flyoutPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            MaxWidth = 460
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
            Content = "⋯ More ▾",
            FontSize = 11,
            Flyout = _flyout,
            IsVisible = false
        };
        _moreButton.Classes.Add("cad-tool");
        _moreButton.Classes.Add("compact");
        _moreButton.Classes.Add("ribbon-more");

        Child = new StackPanel
        {
            Spacing = 1,
            Children =
            {
                _titleText,
                _inlinePanel,
                _moreButton
            }
        };

        Items.CollectionChanged += OnItemsCollectionChanged;
        Classes.CollectionChanged += (_, _) => SyncFlyoutHostClasses();
    }

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public IBrush? TitleBrush { get => GetValue(TitleBrushProperty); set => SetValue(TitleBrushProperty, value); }
    public int CollapsePriority { get => GetValue(CollapsePriorityProperty); set => SetValue(CollapsePriorityProperty, value); }
    public bool IsCollapsed { get => GetValue(IsCollapsedProperty); set => SetValue(IsCollapsedProperty, value); }

    [Content]
    public AvaloniaControls Items { get; } = [];

    public double ExpandedWidth { get; private set; }
    public double CollapsedWidth { get; private set; } = 110.0;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TitleProperty)
        {
            _titleText.Text = Title;
            ToolTip.SetTip(_moreButton, string.IsNullOrWhiteSpace(Title) ? "Show tools" : $"Show {Title} tools");
        }
        else if (change.Property == TitleBrushProperty)
        {
            _titleText.Foreground = TitleBrush;
        }
        else if (change.Property == DataContextProperty)
        {
            _flyoutHost.DataContext = DataContext;
        }
        else if (change.Property == IsCollapsedProperty)
        {
            ApplyCollapsedState(IsCollapsed);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Size result = base.MeasureOverride(availableSize);
        double outerWidth = result.Width + Margin.Left + Margin.Right;
        if (IsCollapsed)
        {
            CollapsedWidth = outerWidth;
        }
        else
        {
            ExpandedWidth = outerWidth;
        }

        return result;
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        AvaloniaControls activeChildren = IsCollapsed ? _flyoutPanel.Children : _inlinePanel.Children;

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is not null:
                int insertIndex = e.NewStartingIndex >= 0 ? e.NewStartingIndex : activeChildren.Count;
                foreach (Control item in e.NewItems)
                {
                    activeChildren.Insert(Math.Min(insertIndex++, activeChildren.Count), item);
                }
                break;

            case NotifyCollectionChangedAction.Remove when e.OldItems is not null:
                foreach (Control item in e.OldItems)
                {
                    activeChildren.Remove(item);
                }
                break;

            default:
                AvaloniaControls inactiveChildren = IsCollapsed ? _inlinePanel.Children : _flyoutPanel.Children;
                inactiveChildren.Clear();
                activeChildren.Clear();
                foreach (Control item in Items)
                {
                    activeChildren.Add(item);
                }
                break;
        }

        InvalidateMeasure();
    }

    private void ApplyCollapsedState(bool collapsed)
    {
        if (collapsed)
        {
            SyncFlyoutHostClasses();
            _flyoutHost.DataContext = DataContext;
        }
        else
        {
            _flyout.Hide();
        }

        AvaloniaControls source = collapsed ? _inlinePanel.Children : _flyoutPanel.Children;
        AvaloniaControls target = collapsed ? _flyoutPanel.Children : _inlinePanel.Children;

        source.Clear();
        target.Clear();
        foreach (Control item in Items)
        {
            target.Add(item);
        }

        _inlinePanel.IsVisible = !collapsed;
        _moreButton.IsVisible = collapsed;
        InvalidateMeasure();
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
