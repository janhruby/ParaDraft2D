using ParaDraft.Tools.SketchTools;

namespace ParaDraft.Tools;

public static class ToolRegistry
{
    public static ToolManager CreateDefaultManager(ToolContext context)
    {
        var manager = new ToolManager(context);
        manager.Register(new SelectTool());
        manager.Register(new PointTool());
        manager.Register(new LineTool());
        manager.Register(new PolylineTool());
        manager.Register(new TwoPointRectangleTool());
        manager.Register(new CenterRectangleTool());
        manager.Register(new CenterRadiusCircleTool());
        manager.Register(new ThreePointCircleTool());
        manager.Register(new ThreePointArcTool());
        manager.Register(new CenterStartEndArcTool());
        manager.Register(new SlotTool());
        manager.Register(new RegularPolygonTool());
        manager.Activate("select");
        return manager;
    }
}
