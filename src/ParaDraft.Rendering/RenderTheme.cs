using SkiaSharp;

namespace ParaDraft.Rendering;

public sealed class RenderTheme
{
    public required SKColor CanvasBackground { get; init; }
    public required SKColor GridMinor { get; init; }
    public required SKColor GridMajor { get; init; }
    public required SKColor OriginAxisX { get; init; }
    public required SKColor OriginAxisY { get; init; }
    public required SKColor UnderConstrained { get; init; }
    public required SKColor FullyConstrained { get; init; }
    public required SKColor OverConstrained { get; init; }
    public required SKColor Conflicting { get; init; }
    public required SKColor Construction { get; init; }
    public required SKColor Selected { get; init; }
    public required SKColor Hovered { get; init; }
    public required SKColor Highlighted { get; init; }
    public required SKColor SnapGlyph { get; init; }
    public required SKColor InferenceGuide { get; init; }
    public required SKColor DimensionColor { get; init; }
    public required SKColor BadgeBackground { get; init; }
    public required SKColor BadgeText { get; init; }
    public required SKColor SheetPaper { get; init; }
    public required SKColor SheetBorder { get; init; }
    public required SKColor TextColor { get; init; }

    public static RenderTheme Dark { get; } = new()
    {
        CanvasBackground = SKColor.Parse("#121418"),
        GridMinor = SKColor.Parse("#1E222A"),
        GridMajor = SKColor.Parse("#2A303C"),
        OriginAxisX = SKColor.Parse("#EF4444").WithAlpha(160),
        OriginAxisY = SKColor.Parse("#22C55E").WithAlpha(160),
        UnderConstrained = SKColor.Parse("#60A5FA"),
        FullyConstrained = SKColor.Parse("#E5E7EB"),
        OverConstrained = SKColor.Parse("#F59E0B"),
        Conflicting = SKColor.Parse("#EF4444"),
        Construction = SKColor.Parse("#F59E0B"),
        Selected = SKColor.Parse("#38BDF8"),
        Hovered = SKColor.Parse("#7DD3FC"),
        Highlighted = SKColor.Parse("#F43F5E"),
        SnapGlyph = SKColor.Parse("#22C55E"),
        InferenceGuide = SKColor.Parse("#06B6D4"),
        DimensionColor = SKColor.Parse("#93C5FD"),
        BadgeBackground = SKColor.Parse("#1E293B").WithAlpha(220),
        BadgeText = SKColor.Parse("#F8FAFC"),
        SheetPaper = SKColor.Parse("#1A1F29"),
        SheetBorder = SKColor.Parse("#64748B"),
        TextColor = SKColor.Parse("#E2E8F0")
    };

    public static RenderTheme Light { get; } = new()
    {
        CanvasBackground = SKColor.Parse("#F8FAFC"),
        GridMinor = SKColor.Parse("#E2E8F0"),
        GridMajor = SKColor.Parse("#CBD5E1"),
        OriginAxisX = SKColor.Parse("#DC2626").WithAlpha(170),
        OriginAxisY = SKColor.Parse("#16A34A").WithAlpha(170),
        UnderConstrained = SKColor.Parse("#2563EB"),
        FullyConstrained = SKColor.Parse("#0F172A"),
        OverConstrained = SKColor.Parse("#D97706"),
        Conflicting = SKColor.Parse("#DC2626"),
        Construction = SKColor.Parse("#D97706"),
        Selected = SKColor.Parse("#0284C7"),
        Hovered = SKColor.Parse("#0369A1"),
        Highlighted = SKColor.Parse("#E11D48"),
        SnapGlyph = SKColor.Parse("#16A34A"),
        InferenceGuide = SKColor.Parse("#0891B2"),
        DimensionColor = SKColor.Parse("#1D4ED8"),
        BadgeBackground = SKColor.Parse("#FFFFFF").WithAlpha(230),
        BadgeText = SKColor.Parse("#0F172A"),
        SheetPaper = SKColor.Parse("#FFFFFF"),
        SheetBorder = SKColor.Parse("#475569"),
        TextColor = SKColor.Parse("#0F172A")
    };
}
