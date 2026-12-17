using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ParaDraft.App.ViewModels;
using ParaDraft.Core;
using ParaDraft.Tools;

namespace ParaDraft.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        Viewport.OverlayRenderer = overlay =>
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.ActiveTab.Tools.RenderOverlay(overlay);
            }
        };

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
            vm.RefreshFromActiveTab();
            Viewport.InvalidateVisual();
        };

        Viewport.ViewportKeyDown += e =>
        {
            if (DataContext is not MainWindowViewModel vm) return;
            SyncViewportSize(vm);

            if (!vm.IsCommandPaletteOpen && !vm.ActiveTab.ToolContext.Hud.IsActive && e.KeyModifiers == KeyModifiers.None)
            {
                switch (e.Key)
                {
                    case Key.L: vm.ActiveToolId = "line"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.R: vm.ActiveToolId = "rect2pt"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.C: vm.ActiveToolId = "circle"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.A: vm.ActiveToolId = "arc3pt"; e.Handled = true; Viewport.InvalidateVisual(); return;
                    case Key.S: vm.ToggleQuickMenuCommand.Execute(null); e.Handled = true; return;
                    case Key.Z: Viewport.ZoomToFit(); e.Handled = true; return;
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
            vm.RefreshFromActiveTab();
            Viewport.InvalidateVisual();
        };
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
}
