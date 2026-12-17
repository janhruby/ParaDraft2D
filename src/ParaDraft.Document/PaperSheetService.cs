using ParaDraft.Core;

namespace ParaDraft.Document;

/// <summary>
/// Helpers for PaperSheet standard sizes, world/paper coordinate mapping, and TitleBlock fields (SPEC 8.3).
/// </summary>
public static class PaperSheetService
{
    public static (double WidthMm, double HeightMm) GetStandardSizeMm(
        PaperStandardSize size,
        SheetOrientation orientation)
    {
        var (w, h) = size switch
        {
            PaperStandardSize.A4 => (210.0, 297.0),
            PaperStandardSize.A3 => (297.0, 420.0),
            PaperStandardSize.Letter => (215.9, 279.4),
            PaperStandardSize.Tabloid => (279.4, 431.8),
            _ => (210.0, 297.0)
        };

        return orientation == SheetOrientation.Landscape ? (h, w) : (w, h);
    }

    public static PaperSheet CreateSheet(
        string name,
        PaperStandardSize size,
        SheetOrientation orientation,
        int scaleNumerator = 1,
        int scaleDenominator = 1,
        double originX = 0.0,
        double originY = 0.0,
        double marginMm = 10.0)
    {
        var (w, h) = GetStandardSizeMm(size, orientation);
        return new PaperSheet
        {
            Name = name,
            StandardSize = size,
            Orientation = orientation,
            WidthMm = w,
            HeightMm = h,
            OriginX = originX,
            OriginY = originY,
            ScaleNumerator = Math.Max(1, scaleNumerator),
            ScaleDenominator = Math.Max(1, scaleDenominator),
            MarginMm = marginMm,
            TitleBlock = new TitleBlock { Title = name }
        };
    }

    public static double GetWorldToPaperScale(PaperSheet sheet) =>
        Math.Max(1, sheet.ScaleNumerator) / (double)Math.Max(1, sheet.ScaleDenominator);

    public static string GetScaleText(PaperSheet sheet) =>
        $"{Math.Max(1, sheet.ScaleNumerator)}:{Math.Max(1, sheet.ScaleDenominator)}";

    public static string GetSheetIndexText(CadDocument document, PaperSheet sheet)
    {
        int idx = document.Sheets.IndexOf(sheet);
        return idx >= 0
            ? $"{idx + 1} / {document.Sheets.Count}"
            : sheet.TitleBlock.SheetIndexText;
    }

    public static BoundingBox2D GetWorldBounds(PaperSheet sheet)
    {
        double paperToWorld = 1.0 / GetWorldToPaperScale(sheet);
        return new BoundingBox2D(
            sheet.OriginX,
            sheet.OriginY,
            sheet.OriginX + sheet.WidthMm * paperToWorld,
            sheet.OriginY + sheet.HeightMm * paperToWorld);
    }

    public static Vec2 WorldToPaper(PaperSheet sheet, Vec2 worldPos)
    {
        double s = GetWorldToPaperScale(sheet);
        return new Vec2((worldPos.X - sheet.OriginX) * s, (worldPos.Y - sheet.OriginY) * s);
    }

    public static Vec2 PaperToWorld(PaperSheet sheet, Vec2 paperPos)
    {
        double invS = 1.0 / GetWorldToPaperScale(sheet);
        return new Vec2(sheet.OriginX + paperPos.X * invS, sheet.OriginY + paperPos.Y * invS);
    }
}
