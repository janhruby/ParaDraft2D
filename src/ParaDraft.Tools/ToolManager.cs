using ParaDraft.Core;

namespace ParaDraft.Tools;

public sealed class ToolManager
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public ToolManager(ToolContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public ToolContext Context { get; }
    public ITool? ActiveTool { get; private set; }
    public IReadOnlyDictionary<string, ITool> Tools => _tools;

    public void Register(ITool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        _tools[tool.Id] = tool;
    }

    public bool Activate(string toolId)
    {
        if (!_tools.TryGetValue(toolId, out ITool? next))
        {
            return false;
        }

        if (ReferenceEquals(ActiveTool, next))
        {
            return true;
        }

        ActiveTool?.OnDeactivate(Context);
        ActiveTool = next;
        ActiveTool.OnActivate(Context);
        Context.Invalidate();
        return true;
    }

    public void OnPointerDown(ToolPointerEvent e) => ActiveTool?.OnPointerDown(e, Context);
    public void OnPointerMove(ToolPointerEvent e) => ActiveTool?.OnPointerMove(e, Context);
    public void OnPointerUp(ToolPointerEvent e) => ActiveTool?.OnPointerUp(e, Context);

    public void OnKeyDown(ToolKeyEvent e)
    {
        if (e.Key == "X" && !Context.Hud.IsActive)
        {
            Context.IsConstructionMode = !Context.IsConstructionMode;
        }
        ActiveTool?.OnKeyDown(e, Context);
    }

    public bool HandleEscape()
    {
        if (ActiveTool is null) return false;
        bool handled = ActiveTool.TryHandleEscape(Context);
        if (handled)
        {
            Context.Invalidate();
        }
        return handled;
    }

    public void RenderOverlay(IRenderOverlay overlay) => ActiveTool?.RenderOverlay(overlay, Context);
}
