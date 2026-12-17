namespace ParaDraft.App.Services;

public interface IViewportController
{
    void FocusViewport();
    void ZoomToFit();
    void ZoomToEntities(IEnumerable<Guid> entityIds);
    void InvalidateViewport();
}
