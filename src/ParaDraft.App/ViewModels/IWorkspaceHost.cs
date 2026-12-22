using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

internal interface IStatusReporter
{
    void SetStatus(string message);
}

internal interface IDocumentWorkspaceHost : IStatusReporter
{
    DocumentTabViewModel ActiveTab { get; }
    CadDocument CurrentDocument { get; }
    void NotifyDocumentChanged(bool markDirty = true);
}

internal interface IViewportNotificationHost
{
    void InvalidateViewport();
    void UpdateRenderOptions();
    void FocusViewport();
}

internal interface IToolSelectionHost
{
    string ActiveToolId { get; }
    void SelectTool(string toolId);
}

internal interface IWorkspaceHost : IDocumentWorkspaceHost, IViewportNotificationHost, IToolSelectionHost
{
}

internal interface IWorkspacePanel
{
    void Refresh();
}
