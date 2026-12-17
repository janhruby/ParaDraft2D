using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using ParaDraft.App.ViewModels;
using ParaDraft.Core;
using ParaDraft.IO;
using ParaDraft.Tools;

namespace ParaDraft.App.Views;

public partial class MainWindow : Window
{
    private DateTime _lastZKeyUtc = DateTime.MinValue;
    private bool _viewModelHooked;

    public MainWindow()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => HookViewModelEvents();

        Viewport.CursorWorldMoved += world =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.UpdateCursor(world);
            }
        };

        Viewport.ViewportPointerPressed += (e, world) =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            SyncViewportSize(vm);
            PointerPoint pt = e.GetCurrentPoint(Viewport);
            ToolMouseButton btn = pt.Properties.IsLeftButtonPressed ? ToolMouseButton.Left
                : pt.Properties.IsRightButtonPressed ? ToolMouseButton.Right
                : pt.Properties.IsMiddleButtonPressed ? ToolMouseButton.Middle
                : ToolMouseButton.None;
            vm.ActiveTab.Tools.OnPointerDown(new ToolPointerEvent(
                new Vec2(pt.Position.X, pt.Position.Y),
                world,
                btn,
                MapModifiers(e.KeyModifiers),
                e.ClickCount));
            vm.SyncHudFromActiveTab();
            vm.RefreshFromActiveTab();
            Viewport.InvalidateVisual();
        };

        Viewport.ViewportPointerMoved += (e, world) =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            SyncViewportSize(vm);
            Point p = e.GetPosition(Viewport);
            vm.ActiveTab.Tools.OnPointerMove(new ToolPointerEvent(
                new Vec2(p.X, p.Y),
                world,
                ToolMouseButton.None,
                MapModifiers(e.KeyModifiers)));
            vm.SyncHudFromActiveTab();
            Viewport.InvalidateVisual();
        };

        Viewport.ViewportPointerReleased += (e, world) =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            SyncViewportSize(vm);
            Point p = e.GetPosition(Viewport);
            vm.ActiveTab.Tools.OnPointerUp(new ToolPointerEvent(
                new Vec2(p.X, p.Y),
                world,
                ToolMouseButton.Left,
                MapModifiers(e.KeyModifiers)));
            vm.SyncHudFromActiveTab();
            vm.RefreshFromActiveTab();
            Viewport.InvalidateVisual();
        };

        Viewport.ViewportTextInput += e =>
        {
            if (DataContext is not MainWindowViewModel vm || vm.IsCommandPaletteOpen) return;
            if (string.IsNullOrEmpty(e.Text) || !vm.ActiveTab.ToolContext.Hud.IsActive) return;

            SyncViewportSize(vm);
            vm.ActiveTab.Tools.OnKeyDown(new ToolKeyEvent(e.Text, e.Text));
            vm.SyncHudFromActiveTab();
            vm.RefreshFromActiveTab();
            e.Handled = true;
            Viewport.InvalidateVisual();
        };

        Viewport.ViewportKeyDown += e =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            SyncViewportSize(vm);

            // Handle Ctrl+O / Ctrl+S / Ctrl+Shift+S even when focused on Viewport
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                if (e.Key == Key.O) { e.Handled = true; _ = OpenAsync(); return; }
                if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { e.Handled = true; _ = SaveAsAsync(); return; }
                if (e.Key == Key.S) { e.Handled = true; _ = SaveAsync(); return; }
            }

            if (vm.ActiveTab.ToolContext.Hud.IsActive)
            {
                if (e.Key is Key.Tab or Key.Enter or Key.Return or Key.Back or Key.Escape)
                {
                    vm.ActiveTab.Tools.OnKeyDown(new ToolKeyEvent(
                        e.Key.ToString(),
                        null,
                        MapModifiers(e.KeyModifiers)));
                    vm.SyncHudFromActiveTab();
                    vm.RefreshFromActiveTab();
                    e.Handled = true;
                    Viewport.InvalidateVisual();
                    return;
                }
            }

            if (!vm.IsCommandPaletteOpen && e.KeyModifiers == KeyModifiers.None)
            {
                switch (e.Key)
                {
                    case Key.Z:
                        _lastZKeyUtc = DateTime.UtcNow;
                        Viewport.ZoomToFit();
                        e.Handled = true;
                        return;
                    case Key.F when (DateTime.UtcNow - _lastZKeyUtc).TotalMilliseconds < 650:
                        _lastZKeyUtc = DateTime.MinValue;
                        Viewport.ZoomToFit();
                        e.Handled = true;
                        return;
                    case Key.L: vm.ActiveToolId = "line"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.R: vm.ActiveToolId = "rect2pt"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.C: vm.ActiveToolId = "circle"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.A: vm.ActiveToolId = "arc3pt"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.D: vm.ActiveToolId = "dimension"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.T: vm.ActiveToolId = "trim"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.F: vm.ActiveToolId = "fillet"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.O: vm.ActiveToolId = "offset"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.S: vm.ToggleQuickMenuCommand.Execute(null); e.Handled = true; return;
                    case Key.X:
                        vm.IsConstructionMode = !vm.IsConstructionMode;
                        break;
                    case Key.Escape:
                        vm.IsQuickMenuOpen = false;
                        vm.ActiveToolId = "select";
                        break;
                }
            }

            vm.ActiveTab.Tools.OnKeyDown(new ToolKeyEvent(
                e.Key.ToString(),
                e.KeySymbol,
                MapModifiers(e.KeyModifiers)));
            vm.SyncHudFromActiveTab();
            vm.RefreshFromActiveTab();
            Viewport.InvalidateVisual();
        };
    }

    private void HookViewModelEvents()
    {
        if (_viewModelHooked || DataContext is not MainWindowViewModel vm) return;
        _viewModelHooked = true;

        vm.FocusViewportRequested += () => Viewport.Focus();
        vm.ZoomToFitRequested += () => Viewport.ZoomToFit();
        vm.ZoomToEntitiesRequested += ids => Viewport.ZoomToEntities(ids);
        vm.ThemeChangedRequested += ApplyThemeVariant;
        ApplyThemeVariant(vm.IsDarkTheme);
    }

    private static void ApplyThemeVariant(bool isDark)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }

    private void SyncViewportSize(MainWindowViewModel vm)
    {
        vm.ActiveTab.ToolContext.ViewportWidth = Viewport.Bounds.Width;
        vm.ActiveTab.ToolContext.ViewportHeight = Viewport.Bounds.Height;
        vm.ActiveTab.ToolContext.RequestInvalidate ??= () => Viewport.InvalidateVisual();
        vm.ActiveTab.ToolContext.NotifyDocumentMutated ??= () => vm.RefreshFromActiveTab();
    }

    private static ToolModifiers MapModifiers(KeyModifiers mods)
    {
        var result = ToolModifiers.None;
        if (mods.HasFlag(KeyModifiers.Shift)) result |= ToolModifiers.Shift;
        if (mods.HasFlag(KeyModifiers.Control)) result |= ToolModifiers.Control;
        if (mods.HasFlag(KeyModifiers.Alt)) result |= ToolModifiers.Alt;
        return result;
    }

    // ==================== FILE PICKER HANDLERS ====================

    private void OpenMenuItem_Click(object? sender, RoutedEventArgs e) => _ = OpenAsync();
    private void SaveMenuItem_Click(object? sender, RoutedEventArgs e) => _ = SaveAsync();
    private void SaveAsMenuItem_Click(object? sender, RoutedEventArgs e) => _ = SaveAsAsync();
    private void ImportDxfMenuItem_Click(object? sender, RoutedEventArgs e) => _ = ImportDxfAsync();
    private void ImportSvgMenuItem_Click(object? sender, RoutedEventArgs e) => _ = ImportSvgAsync();
    private void ImportImageMenuItem_Click(object? sender, RoutedEventArgs e) => _ = ImportImageAsync();

    private void ExportMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag })
        {
            string[] parts = tag.Split('|');
            if (parts.Length == 2)
            {
                _ = ExportWithPickerAsync(parts[0], parts[1]);
            }
        }
    }

    private void RecentFilesMenu_SubmenuOpened(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu || DataContext is not MainWindowViewModel vm) return;
        var items = new List<MenuItem>();
        if (vm.RecentFiles.Count == 0)
        {
            items.Add(new MenuItem { Header = "(No recent files)", IsEnabled = false });
        }
        else
        {
            foreach (string path in vm.RecentFiles)
            {
                var item = new MenuItem { Header = path };
                item.Click += (_, _) => vm.OpenRecentFileCommand.Execute(path);
                items.Add(item);
            }
        }
        menu.ItemsSource = items;
    }

    private async Task OpenAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open ParaDraft2D Document",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("ParaDraft2D Drawing") { Patterns = ["*.p2d"] }]
        });
        if (files.Count == 0) return;
        string? path = files[0].TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            vm.OpenDocumentFromPath(path);
            Viewport.ZoomToFit();
        }
    }

    private async Task SaveAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (!string.IsNullOrWhiteSpace(vm.ActiveTab.FilePath))
        {
            vm.SaveActiveTabToPath(vm.ActiveTab.FilePath);
            return;
        }
        await SaveAsAsync();
    }

    private async Task SaveAsAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        string baseName = Path.GetFileNameWithoutExtension(vm.CurrentDocument.Name);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "drawing";

        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save ParaDraft2D Document",
            SuggestedFileName = baseName,
            DefaultExtension = "p2d",
            FileTypeChoices = [new FilePickerFileType("ParaDraft2D Drawing") { Patterns = ["*.p2d"] }]
        });
        string? path = file?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            vm.SaveActiveTabToPath(path);
        }
    }

    private async Task ImportDxfAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import DXF",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("DXF Files") { Patterns = ["*.dxf"] }]
        });
        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            vm.ImportDxfFromPath(path);
        }
    }

    private async Task ImportSvgAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import SVG",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("SVG Files") { Patterns = ["*.svg"] }]
        });
        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            vm.ImportSvgFromPath(path);
        }
    }

    private async Task ImportImageAsync()
    {
        if (DataContext is not MainWindowViewModel vm) return;
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import Reference Image",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Image Files") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }]
        });
        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (!string.IsNullOrWhiteSpace(path))
        {
            vm.ImportReferenceImageFromPath(path);
        }
    }

    private async Task ExportWithPickerAsync(string format, string presetMode)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        string baseName = Path.GetFileNameWithoutExtension(vm.CurrentDocument.Name);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "drawing";

        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Export {format.ToUpperInvariant()}",
            SuggestedFileName = baseName,
            DefaultExtension = format,
            FileTypeChoices = [new FilePickerFileType($"{format.ToUpperInvariant()} Files") { Patterns = [$"*.{format}"] }]
        });
        string? path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        ExportPreset preset = presetMode == "full" ? ExportPreset.FullDrawing : ExportPreset.CamOnly;
        bool hairline = presetMode == "hairline";
        vm.ExportToPath(format, path, preset, svgHairline: hairline);
    }

    // ==================== HUD & STATUS BAR HELPERS ====================

    private void HudFieldTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not TextBox tb || tb.Tag is not int index) return;

        if (e.Key is Key.Enter or Key.Return)
        {
            vm.CommitHudFieldText(index, tb.Text ?? string.Empty);
            vm.CommitHudEnterCommand.Execute(null);
            e.Handled = true;
            Viewport.InvalidateVisual();
        }
        else if (e.Key == Key.Tab)
        {
            vm.CommitHudFieldText(index, tb.Text ?? string.Empty);
            int next = (index + 1) % Math.Max(1, vm.HudFields.Count);
            vm.ActiveTab.ToolContext.Hud.SelectField(next);
            vm.SyncHudFromActiveTab();
            e.Handled = true;
            Viewport.Focus();
        }
    }

    private void HudFieldTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not TextBox tb || tb.Tag is not int index) return;
        vm.CommitHudFieldText(index, tb.Text ?? string.Empty);
        Viewport.InvalidateVisual();
    }

    private void UnitCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        if (vm.CurrentDocument.DefaultUnit != vm.SelectedUnit)
        {
            vm.ApplyDocumentSettingsCommand.Execute(null);
            Viewport.InvalidateVisual();
        }
    }
}
