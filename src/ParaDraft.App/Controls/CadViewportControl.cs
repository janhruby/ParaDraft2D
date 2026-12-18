using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using ParaDraft.App.Services;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using ParaDraft.Tools;
using CadRenderOptions = ParaDraft.Rendering.RenderOptions;

namespace ParaDraft.App.Controls;

/// <summary>
/// Self-contained hardware-accelerated SkiaSharp 2D CAD viewport control implementing pan/zoom,
/// tool event dispatch, and inline HUD keyboard capture cleanly via MVVM StyledProperties.
/// </summary>
public sealed class CadViewportControl : Control, IViewportController
{
    private bool _isPanning;
    private bool _isSpaceHeld;
    private Point _lastPanScreen;
    private DateTime _lastMiddleClickUtc = DateTime.MinValue;
    private DateTime _lastZKeyUtc = DateTime.MinValue;

    public static readonly StyledProperty<CadDocument?> DocumentProperty =
        AvaloniaProperty.Register<CadViewportControl, CadDocument?>(nameof(Document));

    public static readonly StyledProperty<SolveResult?> SolveResultProperty =
        AvaloniaProperty.Register<CadViewportControl, SolveResult?>(nameof(SolveResult));

    public static readonly StyledProperty<CameraState> CameraProperty =
        AvaloniaProperty.Register<CadViewportControl, CameraState>(
            nameof(Camera),
            new CameraState(0.0, 0.0, 4.0));

    public static readonly StyledProperty<CadRenderOptions> RenderOptionsProperty =
        AvaloniaProperty.Register<CadViewportControl, CadRenderOptions>(
            nameof(RenderOptions),
            new CadRenderOptions());

    public static readonly StyledProperty<ToolManager?> ToolManagerProperty =
        AvaloniaProperty.Register<CadViewportControl, ToolManager?>(nameof(ToolManager));

    public static readonly StyledProperty<bool> IsShortcutBlockedProperty =
        AvaloniaProperty.Register<CadViewportControl, bool>(nameof(IsShortcutBlocked));

    public static readonly StyledProperty<ICommand?> CursorMovedCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(CursorMovedCommand));

    public static readonly StyledProperty<ICommand?> HudUpdatedCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(HudUpdatedCommand));

    public static readonly StyledProperty<ICommand?> InteractionCommittedCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(InteractionCommittedCommand));

    public static readonly StyledProperty<ICommand?> SelectToolCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(SelectToolCommand));

    public static readonly StyledProperty<ICommand?> ToggleQuickMenuCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(ToggleQuickMenuCommand));

    public static readonly StyledProperty<ICommand?> ToggleConstructionCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(ToggleConstructionCommand));

    public static readonly StyledProperty<ICommand?> CloseQuickMenuCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(CloseQuickMenuCommand));

    public static readonly StyledProperty<ICommand?> EscapeCommandProperty =
        AvaloniaProperty.Register<CadViewportControl, ICommand?>(nameof(EscapeCommand));

    static CadViewportControl()
    {
        AffectsRender<CadViewportControl>(
            DocumentProperty,
            SolveResultProperty,
            CameraProperty,
            RenderOptionsProperty,
            ToolManagerProperty);
    }

    public CadViewportControl()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public CadDocument? Document { get => GetValue(DocumentProperty); set => SetValue(DocumentProperty, value); }
    public SolveResult? SolveResult { get => GetValue(SolveResultProperty); set => SetValue(SolveResultProperty, value); }
    public CameraState Camera { get => GetValue(CameraProperty); set => SetValue(CameraProperty, value); }
    public CadRenderOptions RenderOptions { get => GetValue(RenderOptionsProperty); set => SetValue(RenderOptionsProperty, value); }
    public ToolManager? ToolManager { get => GetValue(ToolManagerProperty); set => SetValue(ToolManagerProperty, value); }
    public bool IsShortcutBlocked { get => GetValue(IsShortcutBlockedProperty); set => SetValue(IsShortcutBlockedProperty, value); }
    public ICommand? CursorMovedCommand { get => GetValue(CursorMovedCommandProperty); set => SetValue(CursorMovedCommandProperty, value); }
    public ICommand? HudUpdatedCommand { get => GetValue(HudUpdatedCommandProperty); set => SetValue(HudUpdatedCommandProperty, value); }
    public ICommand? InteractionCommittedCommand { get => GetValue(InteractionCommittedCommandProperty); set => SetValue(InteractionCommittedCommandProperty, value); }
    public ICommand? SelectToolCommand { get => GetValue(SelectToolCommandProperty); set => SetValue(SelectToolCommandProperty, value); }
    public ICommand? ToggleQuickMenuCommand { get => GetValue(ToggleQuickMenuCommandProperty); set => SetValue(ToggleQuickMenuCommandProperty, value); }
    public ICommand? ToggleConstructionCommand { get => GetValue(ToggleConstructionCommandProperty); set => SetValue(ToggleConstructionCommandProperty, value); }
    public ICommand? CloseQuickMenuCommand { get => GetValue(CloseQuickMenuCommandProperty); set => SetValue(CloseQuickMenuCommandProperty, value); }
    public ICommand? EscapeCommand { get => GetValue(EscapeCommandProperty); set => SetValue(EscapeCommandProperty, value); }

    public Action<IRenderOverlay>? OverlayRenderer { get; set; }

    public void FocusViewport() => Focus();
    public void InvalidateViewport() => InvalidateVisual();

    public void ZoomToFit()
    {
        CadDocument? doc = Document;
        if (doc is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        BoundingBox2D bounds = BoundingBox2D.Empty;
        foreach (SketchEntity entity in doc.Entities)
        {
            if (entity is PointEntity p && p.IsOrigin && doc.Entities.Count > 1) continue;
            bounds = bounds.Union(ViewportHitTester.ComputeEntityBounds(doc, entity));
        }

        if (bounds.IsEmpty || (bounds.Width < 1e-3 && bounds.Height < 1e-3))
        {
            Camera = new CameraState(0.0, 0.0, 4.0);
            return;
        }

        double zoomX = (Bounds.Width * 0.78) / Math.Max(bounds.Width, 10.0);
        double zoomY = (Bounds.Height * 0.78) / Math.Max(bounds.Height, 10.0);
        double zoom = Math.Clamp(Math.Min(zoomX, zoomY), 0.1, 200.0);
        Camera = new CameraState(bounds.Center.X, bounds.Center.Y, zoom);
    }

    public void ZoomToEntities(IEnumerable<Guid> entityIds)
    {
        CadDocument? doc = Document;
        if (doc is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        BoundingBox2D bounds = BoundingBox2D.Empty;
        foreach (Guid id in entityIds)
        {
            if (doc.GetEntity(id) is { } entity)
            {
                bounds = bounds.Union(ViewportHitTester.ComputeEntityBounds(doc, entity));
            }
        }

        if (bounds.IsEmpty)
        {
            ZoomToFit();
            return;
        }

        double zoomX = (Bounds.Width * 0.65) / Math.Max(bounds.Width, 10.0);
        double zoomY = (Bounds.Height * 0.65) / Math.Max(bounds.Height, 10.0);
        double zoom = Math.Clamp(Math.Min(zoomX, zoomY), 0.1, 200.0);
        Camera = new CameraState(bounds.Center.X, bounds.Center.Y, zoom);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Document is null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        ToolManager? tools = ToolManager;
        Action<IRenderOverlay>? overlayRenderer = OverlayRenderer
            ?? (tools is not null ? tools.RenderOverlay : null);

        context.Custom(new SkiaDrawOp(
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            Document,
            SolveResult,
            Camera,
            RenderOptions,
            overlayRenderer));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        PointerPoint pt = e.GetCurrentPoint(this);
        Point pos = pt.Position;

        if (pt.Properties.IsMiddleButtonPressed || (_isSpaceHeld && pt.Properties.IsLeftButtonPressed))
        {
            if (pt.Properties.IsMiddleButtonPressed)
            {
                DateTime now = DateTime.UtcNow;
                if ((now - _lastMiddleClickUtc).TotalMilliseconds < 350)
                {
                    ZoomToFit();
                    _lastMiddleClickUtc = DateTime.MinValue;
                    e.Handled = true;
                    return;
                }
                _lastMiddleClickUtc = now;
            }

            _isPanning = true;
            _lastPanScreen = pos;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (ToolManager is not { } tools) return;
        SyncToolContext(tools);
        ToolMouseButton btn = pt.Properties.IsLeftButtonPressed ? ToolMouseButton.Left
            : pt.Properties.IsRightButtonPressed ? ToolMouseButton.Right
            : pt.Properties.IsMiddleButtonPressed ? ToolMouseButton.Middle
            : ToolMouseButton.None;

        Vec2 world = Camera.ScreenToWorld(new Vec2(pos.X, pos.Y), Bounds.Width, Bounds.Height);
        tools.OnPointerDown(new ToolPointerEvent(new Vec2(pos.X, pos.Y), world, btn, MapModifiers(e.KeyModifiers), e.ClickCount));
        InteractionCommittedCommand?.Execute(null);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point pos = e.GetPosition(this);

        if (_isPanning)
        {
            double dx = pos.X - _lastPanScreen.X;
            double dy = pos.Y - _lastPanScreen.Y;
            _lastPanScreen = pos;
            Camera = Camera with
            {
                PanX = Camera.PanX - dx / Camera.ZoomPxPerMm,
                PanY = Camera.PanY + dy / Camera.ZoomPxPerMm
            };
            e.Handled = true;
            return;
        }

        Vec2 world = Camera.ScreenToWorld(new Vec2(pos.X, pos.Y), Bounds.Width, Bounds.Height);
        CursorMovedCommand?.Execute(world);

        if (ToolManager is { } tools)
        {
            SyncToolContext(tools);
            tools.OnPointerMove(new ToolPointerEvent(new Vec2(pos.X, pos.Y), world, ToolMouseButton.None, MapModifiers(e.KeyModifiers)));
            HudUpdatedCommand?.Execute(null);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isPanning)
        {
            _isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (ToolManager is not { } tools) return;
        SyncToolContext(tools);
        Point pos = e.GetPosition(this);
        Vec2 world = Camera.ScreenToWorld(new Vec2(pos.X, pos.Y), Bounds.Width, Bounds.Height);
        tools.OnPointerUp(new ToolPointerEvent(new Vec2(pos.X, pos.Y), world, ToolMouseButton.Left, MapModifiers(e.KeyModifiers)));
        InteractionCommittedCommand?.Execute(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Point pos = e.GetPosition(this);
        var screenVec = new Vec2(pos.X, pos.Y);
        Vec2 worldBefore = Camera.ScreenToWorld(screenVec, Bounds.Width, Bounds.Height);

        double factor = e.Delta.Y > 0 ? 1.15 : 1.0 / 1.15;
        double newZoom = Math.Clamp(Camera.ZoomPxPerMm * factor, 0.05, 500.0);

        double newPanX = worldBefore.X - (screenVec.X - Bounds.Width * 0.5) / newZoom;
        double newPanY = worldBefore.Y - (Bounds.Height * 0.5 - screenVec.Y) / newZoom;
        Camera = new CameraState(newPanX, newPanY, newZoom);
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (IsShortcutBlocked || string.IsNullOrEmpty(e.Text) || ToolManager is not { } tools) return;
        if (!tools.Context.Hud.IsActive) return;

        SyncToolContext(tools);
        tools.OnKeyDown(new ToolKeyEvent(e.Text, e.Text));
        InteractionCommittedCommand?.Execute(null);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (ToolManager is not { } tools) return;
        SyncToolContext(tools);

        if (e.Key == Key.Escape)
        {
            EscapeCommand?.Execute(null);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (tools.Context.Hud.IsActive)
        {
            if (e.Key is Key.Tab or Key.Enter or Key.Return or Key.Back)
            {
                tools.OnKeyDown(new ToolKeyEvent(e.Key.ToString(), null, MapModifiers(e.KeyModifiers)));
                InteractionCommittedCommand?.Execute(null);
                e.Handled = true;
                InvalidateVisual();
                return;
            }

            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                // Let OnTextInput deliver typed characters once without double-handling or shortcut stealing.
                return;
            }
        }

        if (e.Key == Key.Space)
        {
            _isSpaceHeld = true;
        }

        if (!IsShortcutBlocked && e.KeyModifiers == KeyModifiers.None && TryHandleShortcut(e.Key))
        {
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        tools.OnKeyDown(new ToolKeyEvent(e.Key.ToString(), e.KeySymbol, MapModifiers(e.KeyModifiers)));
        InteractionCommittedCommand?.Execute(null);
        InvalidateVisual();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _isSpaceHeld = false;
        }
    }

    private bool TryHandleShortcut(Key key)
    {
        switch (key)
        {
            case Key.Z:
                _lastZKeyUtc = DateTime.UtcNow;
                ZoomToFit();
                return true;
            case Key.F when (DateTime.UtcNow - _lastZKeyUtc).TotalMilliseconds < 650:
                _lastZKeyUtc = DateTime.MinValue;
                ZoomToFit();
                return true;
            case Key.L: SelectToolCommand?.Execute("line"); return true;
            case Key.R: SelectToolCommand?.Execute("rect2pt"); return true;
            case Key.C: SelectToolCommand?.Execute("circle"); return true;
            case Key.A: SelectToolCommand?.Execute("arc3pt"); return true;
            case Key.D: SelectToolCommand?.Execute("dimension"); return true;
            case Key.T: SelectToolCommand?.Execute("trim"); return true;
            case Key.F: SelectToolCommand?.Execute("fillet"); return true;
            case Key.O: SelectToolCommand?.Execute("offset"); return true;
            case Key.S: ToggleQuickMenuCommand?.Execute(null); return true;
            case Key.X: ToggleConstructionCommand?.Execute(null); return false;
            default:
                return false;
        }
    }

    private void SyncToolContext(ToolManager tools)
    {
        tools.Context.ViewportWidth = Bounds.Width;
        tools.Context.ViewportHeight = Bounds.Height;
        tools.Context.RequestInvalidate ??= InvalidateVisual;
        tools.Context.NotifyDocumentMutated ??= () => InteractionCommittedCommand?.Execute(null);
    }

    private static ToolModifiers MapModifiers(KeyModifiers mods)
    {
        var result = ToolModifiers.None;
        if (mods.HasFlag(KeyModifiers.Shift)) result |= ToolModifiers.Shift;
        if (mods.HasFlag(KeyModifiers.Control)) result |= ToolModifiers.Control;
        if (mods.HasFlag(KeyModifiers.Alt)) result |= ToolModifiers.Alt;
        return result;
    }

    private sealed class SkiaDrawOp(
        Rect bounds,
        CadDocument document,
        SolveResult? solveResult,
        CameraState camera,
        CadRenderOptions options,
        Action<IRenderOverlay>? overlayRenderer) : ICustomDrawOperation
    {
        public Rect Bounds { get; } = bounds;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => Bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            ISkiaSharpApiLeaseFeature? leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null) return;

            using ISkiaSharpApiLease lease = leaseFeature.Lease();
            SkiaViewportRenderer.Render(
                lease.SkCanvas,
                (float)Bounds.Width,
                (float)Bounds.Height,
                document,
                solveResult,
                camera,
                options,
                overlayRenderer);
        }
    }
}
