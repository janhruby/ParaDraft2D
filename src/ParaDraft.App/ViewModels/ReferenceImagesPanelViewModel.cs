using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.App.Services;
using ParaDraft.Document;
using ParaDraft.IO;

namespace ParaDraft.App.ViewModels;

public sealed partial class ReferenceImagesPanelViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;
    private readonly IToolSelectionHost _toolHost;
    private IFileDialogService _fileDialogs = NullFileDialogService.Instance;

    internal ReferenceImagesPanelViewModel(IDocumentWorkspaceHost host, IToolSelectionHost toolHost)
    {
        _host = host;
        _toolHost = toolHost;
    }

    public ObservableCollection<ReferenceImageItemViewModel> ReferenceImages { get; } = [];

    internal void AttachDialogService(IFileDialogService fileDialogs) =>
        _fileDialogs = fileDialogs ?? NullFileDialogService.Instance;

    public void Refresh()
    {
        ReferenceImages.Clear();
        foreach (ReferenceImage img in _host.CurrentDocument.ReferenceImages)
        {
            var rvm = new ReferenceImageItemViewModel
            {
                SuppressCallbacks = true,
                Id = img.Id,
                FileName = Path.GetFileName(img.FilePath),
                WidthMm = img.WidthMm,
                HeightMm = img.HeightMm,
                Opacity = img.Opacity,
                IsLocked = img.IsLocked
            };
            rvm.SuppressCallbacks = false;
            rvm.CommitCallback = CommitReferenceImageChange;
            ReferenceImages.Add(rvm);
        }
    }

    [RelayCommand]
    public async Task ImportReferenceImageAsync()
    {
        string? path = await _fileDialogs.OpenFileAsync(
            "Import Reference Image",
            "Image Files",
            ["*.png", "*.jpg", "*.jpeg"]);
        if (!string.IsNullOrWhiteSpace(path))
        {
            ImportFromPath(path);
        }
    }

    public void ImportFromPath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ReferenceImage img = ReferenceImageCalibrator.CreateFromFile(filePath, _host.ActiveTab.ActiveLayerId);
        _host.ActiveTab.Session.History.Execute(new AddReferenceImageCommand(img, "Import Reference Image"));
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Imported image: {Path.GetFileName(filePath)}");
    }

    [RelayCommand]
    private void StartCalibrateImage(ReferenceImageItemViewModel? item)
    {
        if (item is null) return;
        _host.ActiveTab.ToolContext.Options.CalibrateImageId = item.Id;
        _toolHost.SelectTool("calibrate_image");
    }

    private void CommitReferenceImageChange(ReferenceImageItemViewModel item)
    {
        _host.ActiveTab.Session.History.Execute(new UpdateReferenceImageCommand(item.Id, r =>
        {
            r.Opacity = Math.Clamp(item.Opacity, 0.1, 1.0);
            r.IsLocked = item.IsLocked;
        }));
        _host.NotifyDocumentChanged();
    }

    [RelayCommand]
    private void DeleteReferenceImage(ReferenceImageItemViewModel? item)
    {
        if (item is null) return;
        _host.ActiveTab.Session.History.Execute(new RemoveReferenceImageCommand(item.Id));
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Removed reference image '{item.FileName}'.");
    }
}
