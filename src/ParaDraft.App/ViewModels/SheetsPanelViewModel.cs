using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Core;
using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

public sealed partial class SheetsPanelViewModel : ObservableObject
{
    private readonly IWorkspaceHost _host;

    internal SheetsPanelViewModel(IWorkspaceHost host)
    {
        _host = host;
    }

    public ObservableCollection<SheetItemViewModel> Sheets { get; } = [];
    public IReadOnlyList<PaperStandardSize> AllPaperSizes { get; } = Enum.GetValues<PaperStandardSize>();
    public IReadOnlyList<SheetOrientation> AllOrientations { get; } = Enum.GetValues<SheetOrientation>();

    [ObservableProperty] private PaperStandardSize _newSheetSize = PaperStandardSize.A4;
    [ObservableProperty] private SheetOrientation _newSheetOrientation = SheetOrientation.Landscape;
    [ObservableProperty] private SheetItemViewModel? _selectedSheet;
    [ObservableProperty] private string _sheetName = string.Empty;
    [ObservableProperty] private PaperStandardSize _sheetSize = PaperStandardSize.A4;
    [ObservableProperty] private SheetOrientation _sheetOrientation = SheetOrientation.Landscape;
    [ObservableProperty] private double _sheetWidthMm = 297.0;
    [ObservableProperty] private double _sheetHeightMm = 210.0;
    [ObservableProperty] private double _sheetOriginX;
    [ObservableProperty] private double _sheetOriginY;
    [ObservableProperty] private int _sheetScaleNum = 1;
    [ObservableProperty] private int _sheetScaleDen = 1;
    [ObservableProperty] private double _sheetMarginMm = 10.0;
    [ObservableProperty] private string _tbTitle = string.Empty;
    [ObservableProperty] private string _tbPartNumber = string.Empty;
    [ObservableProperty] private string _tbRevision = "A";
    [ObservableProperty] private string _tbAuthor = string.Empty;
    [ObservableProperty] private string _tbDate = string.Empty;
    [ObservableProperty] private string _tbMaterial = string.Empty;
    [ObservableProperty] private string _tbUnits = "mm";

    partial void OnSelectedSheetChanged(SheetItemViewModel? value) => LoadSelectedSheet();

    public void Refresh()
    {
        CadDocument doc = _host.CurrentDocument;
        Guid? prevSheetId = SelectedSheet?.Id;

        Sheets.Clear();
        foreach (PaperSheet s in doc.Sheets)
        {
            Sheets.Add(new SheetItemViewModel
            {
                Id = s.Id,
                Name = s.Name,
                Summary = $"{s.Name} ({s.StandardSize} {PaperSheetService.GetScaleText(s)})"
            });
        }
        SelectedSheet = Sheets.FirstOrDefault(s => s.Id == prevSheetId) ?? Sheets.FirstOrDefault();
    }

    [RelayCommand]
    private void AddSheet()
    {
        PaperSheet sheet = PaperSheetService.CreateSheet(
            $"Sheet {_host.CurrentDocument.Sheets.Count + 1}",
            NewSheetSize,
            NewSheetOrientation);
        sheet.TitleBlock.Units = UnitConverter.GetUnitSymbol(_host.CurrentDocument.DefaultUnit);

        _host.ActiveTab.Session.History.Execute(new AddSheetCommand(sheet));
        _host.NotifyDocumentChanged();
        SelectedSheet = Sheets.FirstOrDefault(s => s.Id == sheet.Id);
        _host.SetStatus($"Added {sheet.Name} ({sheet.StandardSize} {sheet.Orientation}).");
    }

    [RelayCommand]
    private void ApplySheetEdits()
    {
        if (SelectedSheet is null) return;
        _host.ActiveTab.Session.History.Execute(new UpdateSheetCommand(SelectedSheet.Id, s =>
        {
            s.Name = string.IsNullOrWhiteSpace(SheetName) ? s.Name : SheetName.Trim();
            s.StandardSize = SheetSize;
            s.Orientation = SheetOrientation;
            if (SheetSize != PaperStandardSize.Custom)
            {
                (double w, double h) = PaperSheetService.GetStandardSizeMm(SheetSize, SheetOrientation);
                s.WidthMm = w;
                s.HeightMm = h;
            }
            else
            {
                s.WidthMm = Math.Max(10.0, SheetWidthMm);
                s.HeightMm = Math.Max(10.0, SheetHeightMm);
            }
            s.OriginX = SheetOriginX;
            s.OriginY = SheetOriginY;
            s.ScaleNumerator = Math.Max(1, SheetScaleNum);
            s.ScaleDenominator = Math.Max(1, SheetScaleDen);
            s.MarginMm = Math.Max(0.0, SheetMarginMm);
            s.TitleBlock.Title = TbTitle;
            s.TitleBlock.PartNumber = TbPartNumber;
            s.TitleBlock.Revision = TbRevision;
            s.TitleBlock.Author = TbAuthor;
            s.TitleBlock.Date = TbDate;
            s.TitleBlock.Material = TbMaterial;
            s.TitleBlock.Units = TbUnits;
        }));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Updated Paper Sheet & Title Block.");
    }

    [RelayCommand]
    private void DeleteSheet(SheetItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedSheet?.Id;
        if (targetId is not { } id) return;
        _host.ActiveTab.Session.History.Execute(new RemoveSheetCommand(id));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Removed Paper Sheet.");
    }

    private void LoadSelectedSheet()
    {
        if (SelectedSheet is null) return;
        PaperSheet? s = _host.CurrentDocument.Sheets.FirstOrDefault(x => x.Id == SelectedSheet.Id);
        if (s is null) return;

        SheetName = s.Name;
        SheetSize = s.StandardSize;
        SheetOrientation = s.Orientation;
        SheetWidthMm = s.WidthMm;
        SheetHeightMm = s.HeightMm;
        SheetOriginX = s.OriginX;
        SheetOriginY = s.OriginY;
        SheetScaleNum = s.ScaleNumerator;
        SheetScaleDen = s.ScaleDenominator;
        SheetMarginMm = s.MarginMm;
        TbTitle = s.TitleBlock.Title;
        TbPartNumber = s.TitleBlock.PartNumber;
        TbRevision = s.TitleBlock.Revision;
        TbAuthor = s.TitleBlock.Author;
        TbDate = s.TitleBlock.Date;
        TbMaterial = s.TitleBlock.Material;
        TbUnits = s.TitleBlock.Units;
    }
}
