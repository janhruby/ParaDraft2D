using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using ParaDraft.App.Icons;

namespace ParaDraft.App.Controls;

/// <summary>
/// Lightweight vector icon control that renders crisp CAD primitives from <see cref="CadIconCatalog"/>
/// on a 20x20 logical coordinate grid, inheriting theme Foreground automatically.
/// </summary>
public sealed class CadIcon : Control
{
    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<CadIcon, string?>(nameof(IconKey));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<CadIcon, IBrush?>(
            nameof(AccentBrush),
            new SolidColorBrush(Color.Parse("#38BDF8")));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<CadIcon, double>(nameof(StrokeThickness), 1.45);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<CadIcon>();

    static CadIcon()
    {
        AffectsRender<CadIcon>(
            IconKeyProperty,
            AccentBrushProperty,
            StrokeThicknessProperty,
            ForegroundProperty);
    }

    public CadIcon()
    {
        Width = 16;
        Height = 16;
        IsHitTestVisible = false;
    }

    public string? IconKey { get => GetValue(IconKeyProperty); set => SetValue(IconKeyProperty, value); }
    public IBrush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (!CadIconCatalog.TryGet(IconKey, out CadIconDefinition def)) return;
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;

        double size = Math.Min(Bounds.Width, Bounds.Height);
        double scale = size / 20.0;
        double offsetX = (Bounds.Width - size) * 0.5;
        double offsetY = (Bounds.Height - size) * 0.5;

        IBrush primary = Foreground ?? Brushes.White;
        IBrush accent = AccentBrush ?? primary;
        double baseThickness = Math.Max(0.8, StrokeThickness);

        using (context.PushTransform(new Matrix(scale, 0, 0, scale, offsetX, offsetY)))
        {
            foreach (IconPrimitive primitive in def.Primitives)
            {
                DrawPrimitive(context, primitive, primary, accent, baseThickness);
            }
        }
    }

    private static void DrawPrimitive(
        DrawingContext context,
        IconPrimitive primitive,
        IBrush primary,
        IBrush accent,
        double baseThickness)
    {
        switch (primitive)
        {
            case IconLine line:
            {
                Pen pen = CreatePen(line.Style, line.ThicknessScale, primary, accent, baseThickness);
                context.DrawLine(pen, new Point(line.X1, line.Y1), new Point(line.X2, line.Y2));
                break;
            }
            case IconRect rect:
            {
                Pen pen = CreatePen(rect.Style, rect.ThicknessScale, primary, accent, baseThickness);
                IBrush? fill = rect.Fill ? GetBrush(rect.Style, primary, accent) : null;
                var box = new Rect(rect.X, rect.Y, rect.Width, rect.Height);
                if (rect.CornerRadius > 0.0)
                {
                    context.DrawRectangle(fill, pen, new RoundedRect(box, rect.CornerRadius));
                }
                else
                {
                    context.DrawRectangle(fill, pen, box);
                }

                break;
            }
            case IconCircle circle:
            {
                Pen pen = CreatePen(circle.Style, circle.ThicknessScale, primary, accent, baseThickness);
                IBrush? fill = circle.Fill ? GetBrush(circle.Style, primary, accent) : null;
                context.DrawEllipse(fill, pen, new Point(circle.Cx, circle.Cy), circle.Radius, circle.Radius);
                break;
            }
            case IconDot dot:
            {
                IBrush fill = dot.IsAccent ? accent : primary;
                context.DrawEllipse(fill, null, new Point(dot.Cx, dot.Cy), dot.Radius, dot.Radius);
                break;
            }
            case IconPolyline poly when poly.Points.Count >= 2:
            {
                Pen pen = CreatePen(poly.Style, poly.ThicknessScale, primary, accent, baseThickness);
                IBrush? fill = poly.Fill ? GetBrush(poly.Style, primary, accent) : null;
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(poly.Points[0].X, poly.Points[0].Y), isFilled: poly.Fill);
                    for (int i = 1; i < poly.Points.Count; i++)
                    {
                        ctx.LineTo(new Point(poly.Points[i].X, poly.Points[i].Y));
                    }

                    ctx.EndFigure(poly.Closed);
                }

                context.DrawGeometry(fill, pen, geo);
                break;
            }
            case IconArc arc:
            {
                Pen pen = CreatePen(arc.Style, arc.ThicknessScale, primary, accent, baseThickness);
                int steps = Math.Max(6, (int)Math.Ceiling(Math.Abs(arc.SweepDeg) / 10.0));
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    for (int i = 0; i <= steps; i++)
                    {
                        double deg = arc.StartDeg + (arc.SweepDeg * i / steps);
                        double rad = deg * (Math.PI / 180.0);
                        var pt = new Point(arc.Cx + (arc.Radius * Math.Cos(rad)), arc.Cy + (arc.Radius * Math.Sin(rad)));
                        if (i == 0)
                        {
                            ctx.BeginFigure(pt, isFilled: false);
                        }
                        else
                        {
                            ctx.LineTo(pt);
                        }
                    }

                    ctx.EndFigure(false);
                }

                context.DrawGeometry(null, pen, geo);
                break;
            }
        }
    }

    private static IBrush GetBrush(IconStrokeStyle style, IBrush primary, IBrush accent) =>
        style is IconStrokeStyle.Accent or IconStrokeStyle.AccentDashed ? accent : primary;

    private static Pen CreatePen(
        IconStrokeStyle style,
        double thicknessScale,
        IBrush primary,
        IBrush accent,
        double baseThickness)
    {
        IBrush brush = GetBrush(style, primary, accent);
        IDashStyle? dash = style is IconStrokeStyle.Dashed or IconStrokeStyle.AccentDashed
            ? new DashStyle([2.2, 1.9], 0.0)
            : null;

        return new Pen
        {
            Brush = brush,
            Thickness = Math.Max(0.7, baseThickness * thicknessScale),
            DashStyle = dash,
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
    }
}
