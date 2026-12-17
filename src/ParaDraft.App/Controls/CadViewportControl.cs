using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using ParaDraft.Core;
using ParaDraft.Document;
using ParaDraft.Rendering;
using ParaDraft.Solver;
using ParaDraft.Tools;
using SkiaSharp;
using CadRenderOptions = ParaDraft.Rendering.RenderOptions;

namespace ParaDraft.App.Controls;

public sealed class CadViewportControl : Control
{
    private bool _isPanning;
    private bool _isSpaceHeld;
    private Point _lastPanScreen;
    private DateTime _lastMiddleClickUtc = DateTime.MinValue;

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

    public CadDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public SolveResult? SolveResult
    {
        get => GetValue(SolveResultProperty);
        set => SetValue(SolveResultProperty, value);
    }

    public CameraState Camera
    {
        get => GetValue(CameraProperty);
        set => SetValue(CameraProperty, value);
    }

    public CadRenderOptions RenderOptions
    {
        get => GetValue(RenderOptionsProperty);
        set => SetValue(RenderOptionsProperty, value);
    }

    public ToolManager? ToolManager
    {
        get => GetValue(ToolManagerProperty);
        set => SetValue(ToolManagerProperty, value);
    }

    public Action<IRenderOverlay>? OverlayRenderer { get; set; }
    public event Action<Vec2>? CursorWorldMoved;
    public event Action<PointerPressedEventArgs, Vec2>? ViewportPointerPressed;
    public event Action<PointerEventArgs, Vec2>? ViewportPointerMoved;
    public event Action<PointerReleasedEventArgs, Vec2>? ViewportPointerReleased;
    public event Action<KeyEventArgs>? ViewportKeyDown;
    public event Action<TextInputEventArgs>? ViewportTextInput;

    public void ZoomToEntities(IEnumerable<Guid> entityIds)
    {
        CadDocument? doc = Document;
        if (doc is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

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

    public void ZoomToFit()
    {
        CadDocument? doc = Document;
        if (doc is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        BoundingBox2D bounds = BoundingBox2D.Empty;
        foreach (SketchEntity entity in doc.Entities)
        {
            if (entity is PointEntity p && p.IsOrigin && doc.Entities.Count > 1)
            {
                continue;
            }
            bounds = bounds.Union(ViewportHitTester.ComputeEntityBounds(doc, entity));
        }

        if (bounds.IsEmpty || bounds.Width < 1e-3 && bounds.Height < 1e-3)
        {
            Camera = new CameraState(0.0, 0.0, 4.0);
            return;
        }

        double zoomX = (Bounds.Width * 0.78) / Math.Max(bounds.Width, 10.0);
        double zoomY = (Bounds.Height * 0.78) / Math.Max(bounds.Height, 10.0);
        double zoom = Math.Clamp(Math.Min(zoomX, zoomY), 0.1, 200.0);
        Camera = new CameraState(bounds.Center.X, bounds.Center.Y, zoom);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Document is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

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

        Vec2 world = Camera.ScreenToWorld(new Vec2(pos.X, pos.Y), Bounds.Width, Bounds.Height);
        ViewportPointerPressed?.Invoke(e, world);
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
        CursorWorldMoved?.Invoke(world);
        ViewportPointerMoved?.Invoke(e, world);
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

        Point pos = e.GetPosition(this);
        Vec2 world = Camera.ScreenToWorld(new Vec2(pos.X, pos.Y), Bounds.Width, Bounds.Height);
        ViewportPointerReleased?.Invoke(e, world);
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

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space)
        {
            _isSpaceHeld = true;
        }
        ViewportKeyDown?.Invoke(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _isSpaceHeld = false;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        ViewportTextInput?.Invoke(e);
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
            SKCanvas canvas = lease.SkCanvas;
            SkiaViewportRenderer.Render(
                canvas,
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
