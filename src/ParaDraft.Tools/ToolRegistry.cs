using ParaDraft.Tools.Modify;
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
        manager.Register(new TrimTool());
        manager.Register(new ExtendTool());
        manager.Register(new FilletTool());
        manager.Register(new ChamferTool());
        manager.Register(new OffsetTool());
        manager.Register(new MirrorTool());
        manager.Register(new DimensionTool());
        manager.Register(new TextNoteTool());
        manager.Register(new LeaderCalloutTool());
        manager.Register(new CalibrateImageTool());
        manager.Activate("select");
        return manager;
    }
}
