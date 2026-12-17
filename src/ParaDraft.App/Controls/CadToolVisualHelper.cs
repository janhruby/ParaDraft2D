using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ParaDraft.App.Icons;

namespace ParaDraft.App.Controls;

public enum CadToolDisplayMode
{
    Ribbon,
    Compact,
    MenuItem
}

internal static class CadToolVisualHelper
{
    public static object? BuildContent(string? key, CadToolDisplayMode mode)
    {
        if (!ToolMetadataCatalog.TryGet(key, out ToolMetadata meta))
        {
            return key;
        }

        return mode switch
        {
            CadToolDisplayMode.Ribbon => BuildRibbonContent(meta),
            CadToolDisplayMode.Compact => BuildCompactContent(meta),
            CadToolDisplayMode.MenuItem => BuildMenuItemContent(meta),
            _ => BuildRibbonContent(meta)
        };
    }

    public static object? BuildTooltip(string? key)
    {
        if (!ToolMetadataCatalog.TryGet(key, out ToolMetadata meta))
        {
            return null;
        }

        var root = new StackPanel
        {
            MaxWidth = 265,
            Spacing = 4
        };

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var title = new TextBlock
        {
            Text = meta.Title,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(title);

        if (!string.IsNullOrWhiteSpace(meta.Shortcut))
        {
            var badge = new Border
            {
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(5, 1),
                CornerRadius = new CornerRadius(3),
                BorderBrush = new SolidColorBrush(Color.Parse("#38BDF8")),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = meta.Shortcut,
                    FontSize = 10.5,
                    FontWeight = FontWeight.Medium,
                    Foreground = new SolidColorBrush(Color.Parse("#38BDF8"))
                }
            };
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
        }

        root.Children.Add(header);
        root.Children.Add(new TextBlock
        {
            Text = meta.Description,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.92
        });

        if (!string.IsNullOrWhiteSpace(meta.UsageHint))
        {
            root.Children.Add(new TextBlock
            {
                Text = meta.UsageHint,
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse("#38BDF8"))
            });
        }

        return root;
    }

    private static StackPanel BuildRibbonContent(ToolMetadata meta) =>
        new StackPanel
        {
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new CadIcon
                {
                    IconKey = meta.Key,
                    Width = 16,
                    Height = 16,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                new TextBlock
                {
                    Text = meta.ShortLabel,
                    FontSize = 9.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                }
            }
        };

    private static StackPanel BuildCompactContent(ToolMetadata meta) =>
        new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new CadIcon
                {
                    IconKey = meta.Key,
                    Width = 14,
                    Height = 14,
                    VerticalAlignment = VerticalAlignment.Center
                },
                new TextBlock
                {
                    Text = meta.ShortLabel,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };

    private static Grid BuildMenuItemContent(ToolMetadata meta)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };

        var icon = new CadIcon
        {
            IconKey = meta.Key,
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.Children.Add(icon);

        var label = new TextBlock
        {
            Text = meta.Title,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        if (!string.IsNullOrWhiteSpace(meta.Shortcut))
        {
            var shortcut = new TextBlock
            {
                Text = meta.Shortcut,
                FontSize = 10.5,
                Margin = new Thickness(12, 0, 0, 0),
                Foreground = new SolidColorBrush(Color.Parse("#94A3B8")),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(shortcut, 2);
            grid.Children.Add(shortcut);
        }

        return grid;
    }
}
