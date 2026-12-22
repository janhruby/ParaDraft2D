using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

public sealed partial class LayersPanelViewModel : ObservableObject, IWorkspacePanel
{
    private readonly IDocumentWorkspaceHost _host;

    internal LayersPanelViewModel(IDocumentWorkspaceHost host)
    {
        _host = host;
    }

    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];

    [ObservableProperty] private LayerItemViewModel? _selectedLayer;

    public void Refresh()
    {
        CadDocument doc = _host.CurrentDocument;
        Guid? prevSelectedLayerId = SelectedLayer?.Id;

        Layers.Clear();
        foreach (Layer l in doc.Layers)
        {
            var lvm = new LayerItemViewModel
            {
                SuppressCallbacks = true,
                Id = l.Id,
                Name = l.Name,
                IsVisible = l.IsVisible,
                IsLocked = l.IsLocked,
                IsPrintable = l.IsPrintable,
                IsCamExportable = l.IsCamExportable,
                ColorHex = l.ColorHex,
                LineWidthMm = l.LineWidthMm,
                IsActive = l.Id == _host.ActiveTab.ActiveLayerId
            };
            lvm.SuppressCallbacks = false;
            lvm.CommitCallback = CommitLayerChange;
            Layers.Add(lvm);
        }

        SelectedLayer = Layers.FirstOrDefault(l => l.Id == prevSelectedLayerId) ?? Layers.FirstOrDefault();
    }

    [RelayCommand]
    private void AddLayer()
    {
        var layer = new Layer
        {
            Name = $"Layer {_host.CurrentDocument.Layers.Count + 1}",
            ColorHex = "#38BDF8"
        };
        _host.ActiveTab.Session.History.Execute(new AddLayerCommand(layer));
        _host.ActiveTab.ActiveLayerId = layer.Id;
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Added layer '{layer.Name}'.");
    }

    [RelayCommand]
    private void SetActiveLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        _host.ActiveTab.ActiveLayerId = item.Id;
        _host.NotifyDocumentChanged(markDirty: false);
        _host.SetStatus($"Active layer: {item.Name}");
    }

    [RelayCommand]
    private void UpdateLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        CommitLayerChange(item);
    }

    private void CommitLayerChange(LayerItemViewModel item)
    {
        _host.ActiveTab.Session.History.Execute(new UpdateLayerCommand(item.Id, l =>
        {
            l.Name = string.IsNullOrWhiteSpace(item.Name) ? l.Name : item.Name.Trim();
            l.IsVisible = item.IsVisible;
            l.IsLocked = item.IsLocked;
            l.IsPrintable = item.IsPrintable;
            l.IsCamExportable = item.IsCamExportable;
            l.ColorHex = string.IsNullOrWhiteSpace(item.ColorHex) ? l.ColorHex : item.ColorHex.Trim();
            l.LineWidthMm = Math.Clamp(item.LineWidthMm, 0.05, 5.0);
        }));
        _host.NotifyDocumentChanged();
    }

    [RelayCommand]
    private void DeleteLayer(LayerItemViewModel? item)
    {
        if (item is null) return;
        if (_host.CurrentDocument.Layers.Count <= 1)
        {
            _host.SetStatus("Cannot remove the last remaining layer.");
            return;
        }
        _host.ActiveTab.Session.History.Execute(new RemoveLayerCommand(item.Id));
        if (_host.CurrentDocument.GetLayer(_host.ActiveTab.ActiveLayerId) is null)
        {
            _host.ActiveTab.ActiveLayerId = _host.CurrentDocument.Layers[0].Id;
        }
        _host.NotifyDocumentChanged();
        _host.SetStatus($"Removed layer '{item.Name}'.");
    }
}
