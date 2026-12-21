using ParaDraft.Document;

namespace ParaDraft.App.ViewModels;

internal interface IWorkspaceHost
{
    DocumentTabViewModel ActiveTab { get; }
    CadDocument CurrentDocument { get; }
    string ActiveToolId { get; }

    void NotifyDocumentChanged(bool markDirty = true);
    void SetStatus(string message);
    void SelectTool(string toolId);
    void InvalidateViewport();
    void UpdateRenderOptions();
    void FocusViewport();
    void SyncHud();
}
