namespace ParaDraft.Document;

public sealed class AddAnnotationCommand(
    AnnotationEntity annotation,
    string description = "Add Annotation") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Annotations.All(a => a.Id != annotation.Id))
        {
            document.Annotations.Add(annotation);
        }
    }

    public void Undo(CadDocument document) =>
        document.Annotations.RemoveAll(a => a.Id == annotation.Id);
}

public sealed class UpdateAnnotationCommand(
    Guid annotationId,
    Action<AnnotationEntity> applyNewState,
    string description = "Update Annotation") : IUndoableCommand
{
    private object? _snapshot;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        AnnotationEntity? ann = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (ann is null) return;
        _snapshot ??= Capture(ann);
        applyNewState(ann);
    }

    public void Undo(CadDocument document)
    {
        AnnotationEntity? ann = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (ann is null || _snapshot is null) return;
        Restore(ann, _snapshot);
    }

    private static object Capture(AnnotationEntity ann) => ann switch
    {
        TextNote tn => (tn.LayerId, tn.X, tn.Y, tn.Text, tn.FontSizeMm, tn.RotationDeg, tn.Alignment, tn.HasBorder),
        LeaderCallout lc => (lc.LayerId, lc.Text, lc.FontSizeMm, lc.UseDotTerminator, lc.Points.ToList()),
        CenterMark cm => (cm.LayerId, cm.GapMm, cm.ExtensionMm, cm.ShowExtensionLines),
        CenterLine cl => (cl.LayerId, cl.ExtensionMm),
        HatchRegion hr => (hr.LayerId, hr.Pattern, hr.Scale, hr.AngleDeg, hr.ColorHex, hr.Opacity),
        _ => ann.LayerId
    };

    private static void Restore(AnnotationEntity ann, object snap)
    {
        switch (ann)
        {
            case TextNote tn when snap is (Guid lid, double x, double y, string text, double fs, double rot, TextAlignment align, bool border):
                tn.LayerId = lid; tn.X = x; tn.Y = y; tn.Text = text;
                tn.FontSizeMm = fs; tn.RotationDeg = rot; tn.Alignment = align; tn.HasBorder = border;
                break;
            case LeaderCallout lc when snap is (Guid lid, string text, double fs, bool dot, List<(double X, double Y)> pts):
                lc.LayerId = lid; lc.Text = text; lc.FontSizeMm = fs; lc.UseDotTerminator = dot;
                lc.Points.Clear(); lc.Points.AddRange(pts);
                break;
            case CenterMark cm when snap is (Guid lid, double gap, double ext, bool showExt):
                cm.LayerId = lid; cm.GapMm = gap; cm.ExtensionMm = ext; cm.ShowExtensionLines = showExt;
                break;
            case CenterLine cl when snap is (Guid lid, double ext):
                cl.LayerId = lid; cl.ExtensionMm = ext;
                break;
            case HatchRegion hr when snap is (Guid lid, HatchPattern pat, double scale, double ang, string col, double op):
                hr.LayerId = lid; hr.Pattern = pat; hr.Scale = scale; hr.AngleDeg = ang; hr.ColorHex = col; hr.Opacity = op;
                break;
        }
    }
}

public sealed class RemoveAnnotationCommand(
    Guid annotationId,
    string description = "Remove Annotation") : IUndoableCommand
{
    private AnnotationEntity? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.Annotations.FirstOrDefault(a => a.Id == annotationId);
        if (_removed is not null)
        {
            document.Annotations.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Annotations.All(a => a.Id != _removed.Id))
        {
            document.Annotations.Add(_removed);
        }
    }
}

public sealed class AddSheetCommand(
    PaperSheet sheet,
    string description = "Add Sheet") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.Sheets.All(s => s.Id != sheet.Id))
        {
            document.Sheets.Add(sheet);
        }
    }

    public void Undo(CadDocument document) =>
        document.Sheets.RemoveAll(s => s.Id == sheet.Id);
}

public sealed class UpdateSheetCommand(
    Guid sheetId,
    Action<PaperSheet> applyNewState,
    string description = "Update Sheet") : IUndoableCommand
{
    private (string Name, PaperStandardSize Size, SheetOrientation Orient, double W, double H,
        double OX, double OY, int SN, int SD, double Margin,
        string TbTitle, string TbPn, string TbRev, string TbAuth, string TbDate, string TbMat, string TbUnits)? _old;

    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        PaperSheet? s = document.Sheets.FirstOrDefault(x => x.Id == sheetId);
        if (s is null) return;
        _old ??= (s.Name, s.StandardSize, s.Orientation, s.WidthMm, s.HeightMm, s.OriginX, s.OriginY,
            s.ScaleNumerator, s.ScaleDenominator, s.MarginMm,
            s.TitleBlock.Title, s.TitleBlock.PartNumber, s.TitleBlock.Revision,
            s.TitleBlock.Author, s.TitleBlock.Date, s.TitleBlock.Material, s.TitleBlock.Units);
        applyNewState(s);
    }

    public void Undo(CadDocument document)
    {
        PaperSheet? s = document.Sheets.FirstOrDefault(x => x.Id == sheetId);
        if (s is null || _old is not { } o) return;
        s.Name = o.Name; s.StandardSize = o.Size; s.Orientation = o.Orient;
        s.WidthMm = o.W; s.HeightMm = o.H; s.OriginX = o.OX; s.OriginY = o.OY;
        s.ScaleNumerator = o.SN; s.ScaleDenominator = o.SD; s.MarginMm = o.Margin;
        s.TitleBlock.Title = o.TbTitle; s.TitleBlock.PartNumber = o.TbPn;
        s.TitleBlock.Revision = o.TbRev; s.TitleBlock.Author = o.TbAuth;
        s.TitleBlock.Date = o.TbDate; s.TitleBlock.Material = o.TbMat;
        s.TitleBlock.Units = o.TbUnits;
    }
}

public sealed class RemoveSheetCommand(
    Guid sheetId,
    string description = "Remove Sheet") : IUndoableCommand
{
    private PaperSheet? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.Sheets.FirstOrDefault(s => s.Id == sheetId);
        if (_removed is not null)
        {
            document.Sheets.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.Sheets.All(s => s.Id != _removed.Id))
        {
            document.Sheets.Add(_removed);
        }
    }
}

public sealed class AddReferenceImageCommand(
    ReferenceImage image,
    string description = "Add Reference Image") : IUndoableCommand
{
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        if (document.ReferenceImages.All(r => r.Id != image.Id))
        {
            document.ReferenceImages.Add(image);
        }
    }

    public void Undo(CadDocument document) =>
        document.ReferenceImages.RemoveAll(r => r.Id == image.Id);
}

public sealed class UpdateReferenceImageCommand(
    Guid imageId,
    Action<ReferenceImage> applyNewState,
    string description = "Update Reference Image") : IUndoableCommand
{
    private (Guid LayerId, double OX, double OY, double W, double H, double Rot, double Opacity, bool IsLocked)? _old;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        ReferenceImage? img = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (img is null) return;
        _old ??= (img.LayerId, img.OriginX, img.OriginY, img.WidthMm, img.HeightMm, img.RotationDeg, img.Opacity, img.IsLocked);
        applyNewState(img);
    }

    public void Undo(CadDocument document)
    {
        ReferenceImage? img = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (img is null || _old is not { } o) return;
        img.LayerId = o.LayerId; img.OriginX = o.OX; img.OriginY = o.OY;
        img.WidthMm = o.W; img.HeightMm = o.H; img.RotationDeg = o.Rot;
        img.Opacity = o.Opacity; img.IsLocked = o.IsLocked;
    }
}

public sealed class RemoveReferenceImageCommand(
    Guid imageId,
    string description = "Remove Reference Image") : IUndoableCommand
{
    private ReferenceImage? _removed;
    public string Description { get; } = description;

    public void Execute(CadDocument document)
    {
        _removed = document.ReferenceImages.FirstOrDefault(r => r.Id == imageId);
        if (_removed is not null)
        {
            document.ReferenceImages.Remove(_removed);
        }
    }

    public void Undo(CadDocument document)
    {
        if (_removed is not null && document.ReferenceImages.All(r => r.Id != _removed.Id))
        {
            document.ReferenceImages.Add(_removed);
        }
    }
}
