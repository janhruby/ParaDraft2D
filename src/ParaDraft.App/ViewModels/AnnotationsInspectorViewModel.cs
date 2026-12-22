using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

public sealed partial class AnnotationsInspectorViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;

    internal AnnotationsInspectorViewModel(IDocumentWorkspaceHost host)
    {
        _host = host;
    }

    public ObservableCollection<AnnotationItemViewModel> Annotations { get; } = [];
    public IReadOnlyList<HatchPattern> AllHatchPatterns { get; } = Enum.GetValues<HatchPattern>();
    public IReadOnlyList<TextAlignment> AllTextAlignments { get; } = Enum.GetValues<TextAlignment>();

    [ObservableProperty] private AnnotationItemViewModel? _selectedAnnotation;
    [ObservableProperty] private bool _hasSelectedTextOrLeader;
    [ObservableProperty] private bool _hasSelectedTextNote;
    [ObservableProperty] private bool _hasSelectedLeader;
    [ObservableProperty] private bool _hasSelectedHatch;
    [ObservableProperty] private string _annText = string.Empty;
    [ObservableProperty] private double _annFontSizeMm = 3.5;
    [ObservableProperty] private double _annRotationDeg;
    [ObservableProperty] private TextAlignment _annTextAlignment = TextAlignment.Left;
    [ObservableProperty] private bool _annHasBorder;
    [ObservableProperty] private bool _annUseDotTerminator;
    [ObservableProperty] private HatchPattern _annHatchPattern = HatchPattern.Ansi31;
    [ObservableProperty] private double _annHatchScale = 1.0;
    [ObservableProperty] private double _annHatchAngleDeg = 45.0;
    [ObservableProperty] private string _annHatchColorHex = "#94A3B8";
    [ObservableProperty] private double _annHatchOpacity = 0.4;

    partial void OnSelectedAnnotationChanged(AnnotationItemViewModel? value) => LoadSelectedAnnotation();

    public void Refresh()
    {
        CadDocument doc = _host.CurrentDocument;
        Guid? prevAnnotationId = SelectedAnnotation?.Id;

        Annotations.Clear();
        foreach (AnnotationEntity ann in doc.Annotations)
        {
            (string kindLabel, string summary) = ann switch
            {
                TextNote tn => ("Text", tn.Text),
                LeaderCallout lc => ("Leader", lc.Text),
                CenterMark => ("CenterMark", "Center Mark"),
                CenterLine => ("CenterLine", "CenterLine"),
                HatchRegion hr => ("Hatch", $"{hr.Pattern} ({hr.Scale:F1}x)"),
                _ => ("Annotation", ann.GetType().Name)
            };
            Annotations.Add(new AnnotationItemViewModel
            {
                Id = ann.Id,
                KindLabel = kindLabel,
                Summary = $"{kindLabel}: {summary}"
            });
        }
        SelectedAnnotation = Annotations.FirstOrDefault(a => a.Id == prevAnnotationId);
    }

    [RelayCommand]
    public void AddCenterMark()
    {
        var targets = _host.ActiveTab.SelectedEntityIds
            .Select(_host.CurrentDocument.GetEntity)
            .Where(e => e is CircleEntity or ArcEntity)
            .Cast<SketchEntity>()
            .ToList();

        if (targets.Count == 0)
        {
            _host.SetStatus("Select 1 or more circles/arcs to add Center Marks.");
            return;
        }

        _host.ActiveTab.Session.History.BeginTransaction("Add Center Marks");
        foreach (SketchEntity e in targets)
        {
            _host.ActiveTab.Session.History.Execute(new AddAnnotationCommand(new CenterMark
            {
                LayerId = _host.ActiveTab.ActiveLayerId,
                TargetCurveId = e.Id
            }));
        }
        _host.ActiveTab.Session.History.Commit();
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Added {targets.Count} Center Mark(s).");
    }

    [RelayCommand]
    public void AddCenterLine()
    {
        var curves = _host.ActiveTab.SelectedEntityIds
            .Select(_host.CurrentDocument.GetEntity)
            .Where(e => e is LineEntity or CircleEntity or ArcEntity)
            .Cast<SketchEntity>()
            .ToList();

        if (curves.Count != 2)
        {
            _host.SetStatus("Select exactly 2 lines or circles/arcs to add a CenterLine.");
            return;
        }

        _host.ActiveTab.Session.History.Execute(new AddAnnotationCommand(new CenterLine
        {
            LayerId = _host.ActiveTab.ActiveLayerId,
            FirstEntityId = curves[0].Id,
            SecondEntityId = curves[1].Id
        }, "Add CenterLine"));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Added CenterLine.");
    }

    [RelayCommand]
    public void AddHatch()
    {
        CadDocument doc = _host.CurrentDocument;
        var boundaryIds = _host.ActiveTab.SelectedEntityIds
            .Select(doc.GetEntity)
            .Where(e => e is LineEntity or CircleEntity or ArcEntity)
            .Select(e => e!.Id)
            .ToList();

        if (boundaryIds.Count == 0)
        {
            boundaryIds = doc.Entities
                .Where(e => !e.IsConstruction && e is LineEntity or CircleEntity or ArcEntity)
                .Select(e => e.Id)
                .ToList();
        }

        var hatch = new HatchRegion { LayerId = _host.ActiveTab.ActiveLayerId };
        hatch.BoundaryEntityIds.AddRange(boundaryIds);

        HatchGeometry resolved = HatchLoopResolver.Resolve(doc, hatch);
        if (resolved.Loops.Count == 0)
        {
            _host.SetStatus("No closed profile loop found for hatching.");
            return;
        }

        _host.ActiveTab.Session.History.Execute(new AddAnnotationCommand(hatch, "Add Hatch"));
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Added Hatch ({resolved.Loops.Count} loop(s), net area {resolved.NetAreaMm2:F1} mm²).");
    }

    [RelayCommand]
    private void ApplyAnnotationEdits()
    {
        if (SelectedAnnotation is null) return;
        _host.ActiveTab.Session.History.Execute(new UpdateAnnotationCommand(SelectedAnnotation.Id, ann =>
        {
            switch (ann)
            {
                case TextNote tn:
                    tn.Text = AnnText;
                    tn.FontSizeMm = Math.Clamp(AnnFontSizeMm, 1.0, 50.0);
                    tn.RotationDeg = AnnRotationDeg;
                    tn.Alignment = AnnTextAlignment;
                    tn.HasBorder = AnnHasBorder;
                    break;
                case LeaderCallout lc:
                    lc.Text = AnnText;
                    lc.FontSizeMm = Math.Clamp(AnnFontSizeMm, 1.0, 50.0);
                    lc.UseDotTerminator = AnnUseDotTerminator;
                    break;
                case HatchRegion hr:
                    hr.Pattern = AnnHatchPattern;
                    hr.Scale = Math.Clamp(AnnHatchScale, 0.1, 10.0);
                    hr.AngleDeg = AnnHatchAngleDeg;
                    hr.ColorHex = string.IsNullOrWhiteSpace(AnnHatchColorHex) ? hr.ColorHex : AnnHatchColorHex;
                    hr.Opacity = Math.Clamp(AnnHatchOpacity, 0.05, 1.0);
                    break;
            }
        }));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Updated annotation.");
    }

    [RelayCommand]
    private void DeleteAnnotation(AnnotationItemViewModel? item)
    {
        Guid? targetId = item?.Id ?? SelectedAnnotation?.Id;
        if (targetId is not { } id) return;
        _host.ActiveTab.Session.History.Execute(new RemoveAnnotationCommand(id));
        _host.NotifyDocumentChanged();
        _host.SetStatus("Removed annotation.");
    }

    private void LoadSelectedAnnotation()
    {
        HasSelectedTextOrLeader = false;
        HasSelectedTextNote = false;
        HasSelectedLeader = false;
        HasSelectedHatch = false;
        if (SelectedAnnotation is null) return;

        AnnotationEntity? ann = _host.CurrentDocument.Annotations.FirstOrDefault(a => a.Id == SelectedAnnotation.Id);
        switch (ann)
        {
            case TextNote tn:
                HasSelectedTextOrLeader = true;
                HasSelectedTextNote = true;
                AnnText = tn.Text;
                AnnFontSizeMm = tn.FontSizeMm;
                AnnRotationDeg = tn.RotationDeg;
                AnnTextAlignment = tn.Alignment;
                AnnHasBorder = tn.HasBorder;
                break;
            case LeaderCallout lc:
                HasSelectedTextOrLeader = true;
                HasSelectedLeader = true;
                AnnText = lc.Text;
                AnnFontSizeMm = lc.FontSizeMm;
                AnnUseDotTerminator = lc.UseDotTerminator;
                break;
            case HatchRegion hr:
                HasSelectedHatch = true;
                AnnHatchPattern = hr.Pattern;
                AnnHatchScale = hr.Scale;
                AnnHatchAngleDeg = hr.AngleDeg;
                AnnHatchColorHex = hr.ColorHex;
                AnnHatchOpacity = hr.Opacity;
                break;
        }
    }
}
