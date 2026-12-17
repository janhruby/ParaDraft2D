namespace ParaDraft.App.Icons;

public sealed record ToolMetadata(
    string Key,
    string Title,
    string ShortLabel,
    string Shortcut,
    string Description,
    string? UsageHint = null);

public static class ToolMetadataCatalog
{
    private static readonly Dictionary<string, ToolMetadata> Metadata = BuildRegistry();

    public static IReadOnlyCollection<ToolMetadata> All => Metadata.Values;

    public static bool TryGet(string? key, out ToolMetadata metadata)
    {
        if (!string.IsNullOrWhiteSpace(key) && Metadata.TryGetValue(key, out ToolMetadata? found))
        {
            metadata = found;
            return true;
        }

        metadata = null!;
        return false;
    }

    public static ToolMetadata Get(string key) =>
        TryGet(key, out ToolMetadata meta)
            ? meta
            : throw new KeyNotFoundException($"Tool metadata key '{key}' is not registered.");

    private static Dictionary<string, ToolMetadata> BuildRegistry()
    {
        var map = new Dictionary<string, ToolMetadata>(StringComparer.OrdinalIgnoreCase);

        void Add(string key, string title, string shortLabel, string shortcut, string description, string? usageHint = null) =>
            map[key] = new ToolMetadata(key, title, shortLabel, shortcut, description, usageHint);

        // Sketch tools (12)
        Add("select", "Select", "Select", "Esc", "Select entities by clicking or box-dragging, and drag sketch points live through the constraint solver.", "Left-to-right box = Window; right-to-left box = Crossing. Hold Shift to toggle selection.");
        Add("point", "Point", "Point", "", "Place a standalone reference or construction point in the active sketch layer.", "Click on the canvas or type X / Y coordinates into the inline HUD.");
        Add("line", "Line", "Line", "L", "Draw a straight line segment with automatic horizontal, vertical, and coincident snaps.", "Click start point, type Length [Tab] Angle or click end point.");
        Add("polyline", "Polyline", "Poly", "", "Draw a connected chain of line segments with shared endpoints.", "Click sequential vertices; right-click or press Esc to finish the chain.");
        Add("rect2pt", "2-Point Rectangle", "Rect", "R", "Draw an axis-aligned rectangle defined by two opposite corners with horizontal/vertical constraints.", "Click first corner, type Width [Tab] Height or click opposite corner.");
        Add("rectcenter", "Center Rectangle", "C-Rect", "", "Draw a rectangle centered on the first click with parametric width and height.", "Click center point, type Width [Tab] Height or click a corner.");
        Add("circle", "Center-Radius Circle", "Circle", "C", "Draw a circle defined by its center point and radius or diameter.", "Click center point, type Diameter/Radius or click circumference.");
        Add("circle3pt", "3-Point Circle", "3P-Cir", "", "Draw a circle passing through three points on its circumference.", "Click three non-collinear points on the canvas.");
        Add("arc3pt", "3-Point Arc", "Arc", "A", "Draw a circular arc defined by its start point, end point, and bulge point.", "Click start point, end point, then a point along the arc.");
        Add("arccse", "Center-Start-End Arc", "C-Arc", "", "Draw a circular arc from a fixed center point between start and end angles.", "Click center, click start point on radius, then click end angle.");
        Add("slot", "Straight Slot", "Slot", "", "Draw a tangent-capped straight slot defined by its two center points and overall width.", "Click center 1, click center 2, then click or enter slot width.");
        Add("polygon", "Regular Polygon", "Poly-N", "", "Draw an N-sided regular polygon inscribed around a center point.", "Set Sides in the options bar (or press +/-), click center, then click a vertex.");

        // Modify & pattern tools (8)
        Add("trim", "Trim", "Trim", "T", "Trim a curve segment back to its nearest intersections with other sketch entities.", "Hover over a segment to preview and click to trim away the highlighted portion.");
        Add("extend", "Extend", "Extend", "", "Extend a line endpoint forward to meet the nearest boundary curve.", "Click near the end of a line you want to extend.");
        Add("fillet", "Fillet", "Fillet", "F", "Round a corner where two lines meet with a tangent circular arc of the specified radius.", "Set Fillet Radius in the options bar, then click the first and second corner lines.");
        Add("chamfer", "Chamfer", "Chamfer", "", "Bevel a corner between two lines using equal distances, two distances, or distance-angle.", "Configure Chamfer mode and distances, then click two corner lines.");
        Add("offset", "Offset", "Offset", "O", "Create a parallel offset copy of a line, circle, or arc at a specified distance.", "Set Offset Distance, click source curve, then click the desired side.");
        Add("mirror", "Mirror", "Mirror", "", "Create symmetric copies of entities across a chosen mirror axis line with Symmetric constraints.", "Click source entities (or pre-select them), then click the mirror line.");
        Add("linear_pattern", "Linear Pattern", "Lin-Pat", "", "Duplicate selected entities evenly along a direction vector using parametric spacing.", "Select source entities, toggle this panel, enter direction/count/spacing, then Apply.");
        Add("circular_pattern", "Circular Pattern", "Cir-Pat", "", "Duplicate selected entities radially around a center point across a total sweep angle.", "Select source entities (and optional center point), configure count/angle, then Apply.");

        // Mode, history & view (5)
        Add("construction", "Construction Geometry", "Const", "X", "Toggle construction mode for newly drawn entities (dashed reference geometry excluded from CAM export).", "Press X at any time, even mid-sketch.");
        Add("lineweights", "Print Lineweights", "Weights", "", "Toggle physical millimeter layer stroke widths versus hairline CAD preview rendering.");
        Add("undo", "Undo", "Undo", "Ctrl+Z", "Revert the last sketch, constraint, parameter, or annotation edit.");
        Add("redo", "Redo", "Redo", "Ctrl+Y", "Re-apply the most recently undone command.");
        Add("zoom_fit", "Zoom to Fit", "Fit", "Z", "Frame all entities in the active document cleanly inside the viewport.", "Press Z twice quickly for the exact same fit shortcut.");

        // Geometric constraints (13)
        Add("Coincident", "Coincident", "Coinc", "", "Lock two points together so they occupy the exact same coordinate.", "Select 2 points before clicking.");
        Add("Fix", "Fix", "Fix", "", "Lock one or more points at their current coordinates so they cannot move during solving.", "Select 1 or more points before clicking.");
        Add("PointOnLine", "Point on Line", "PtOnLn", "", "Constrain a point to lie anywhere along the infinite line defined by a line segment.", "Select 1 point and 1 line before clicking.");
        Add("PointOnCircle", "Point on Circle / Arc", "PtOnArc", "", "Constrain a point to lie on the circumference of a circle or arc.", "Select 1 point and 1 circle/arc before clicking.");
        Add("Horizontal", "Horizontal", "Horiz", "", "Force a line to remain horizontal (or align two points horizontally).", "Select 1 line or 2 points before clicking.");
        Add("Vertical", "Vertical", "Vert", "", "Force a line to remain vertical (or align two points vertically).", "Select 1 line or 2 points before clicking.");
        Add("Parallel", "Parallel", "Par", "", "Constrain two lines to keep equal direction angles.", "Select 2 lines before clicking.");
        Add("Perpendicular", "Perpendicular", "Perp", "", "Constrain two lines to meet at a 90° right angle.", "Select 2 lines before clicking.");
        Add("Tangent", "Tangent", "Tan", "", "Make a line tangent to a circle/arc, or make two circles/arcs tangent to each other.", "Select 1 line + 1 circle/arc, or 2 circles/arcs.");
        Add("Concentric", "Concentric", "Conc", "", "Align the center points of two circles or arcs.", "Select 2 circles/arcs before clicking.");
        Add("Equal", "Equal", "Equal", "", "Force two lines to share equal length or two circles/arcs to share equal radius.", "Select 2 lines or 2 circles/arcs before clicking.");
        Add("Midpoint", "Midpoint", "Mid", "", "Lock a point to the exact midpoint of a line segment.", "Select 1 point and 1 line before clicking.");
        Add("Symmetric", "Symmetric", "Sym", "", "Mirror two points symmetrically across a chosen axis line.", "Select 2 points and 1 axis line before clicking.");

        // Dimensions (7)
        Add("dimension", "Smart Dimension", "Dim", "D", "Interactively place a driving or driven parametric dimension on a line, circle, arc, 2 points, or 2 lines.", "Click target geometry, position the dimension label, then press Enter or edit value.");
        Add("Distance", "Aligned Distance", "Dist", "", "Constrain the direct Euclidean distance between two points or the length of a line.", "Select 2 points or 1 line before clicking.");
        Add("HorizontalDistance", "Horizontal Distance", "H-Dist", "", "Constrain the horizontal ΔX spacing between two points or across a line.", "Select 2 points or 1 line before clicking.");
        Add("VerticalDistance", "Vertical Distance", "V-Dist", "", "Constrain the vertical ΔY spacing between two points or across a line.", "Select 2 points or 1 line before clicking.");
        Add("Angle", "Angular Dimension", "Angle", "", "Constrain the angle in degrees between two lines.", "Select 2 lines before clicking.");
        Add("Radius", "Radius Dimension", "Rad", "", "Constrain the radius of a circle or circular arc.", "Select 1 circle or arc before clicking.");
        Add("Diameter", "Diameter Dimension", "Diam", "", "Constrain the diameter of a circle or circular arc.", "Select 1 circle or arc before clicking.");

        // Annotations, sheets & calibration (7)
        Add("textnote", "Text Note", "Text", "", "Place a formatted text annotation directly on the drawing sheet or sketch.", "Enter text and font size in the options bar, then click to place.");
        Add("leader", "Leader Callout", "Leader", "", "Place an arrowed leader line pointing from a geometry feature to a text callout.", "Click anchor point on geometry, then click text landing point.");
        Add("center_mark", "Center Mark", "C-Mark", "", "Attach crosshair center marks to selected circles or arcs for manufacturing drawings.", "Select 1 or more circles/arcs before clicking.");
        Add("center_line", "Centerline", "C-Line", "", "Add a dashed symmetry centerline between two selected lines or points.", "Select 2 lines or 2 points before clicking.");
        Add("hatch", "Parametric Hatch", "Hatch", "", "Fill closed sketch profiles with an ANSI/ISO hatch pattern that updates with parameter changes.", "Click to auto-detect closed regions, or select closed entities first.");
        Add("add_sheet", "Add Paper Sheet", "Sheet+", "", "Create a new ISO/ANSI paper sheet with border and editable title block for PDF printing.");
        Add("calibrate_image", "Calibrate Underlay Image", "Calib", "", "Scale an imported reference underlay image by picking two points of known real-world length.", "Enter known distance, then click 2 reference points on the image.");

        // Header / workspace actions (5)
        Add("view_design", "Design View", "Design", "", "Show all sketch points, construction geometry, constraints, dimensions, and grid.");
        Add("view_cam", "Clean CAM View", "CAM", "", "Preview only CAM-exportable closed profiles and outer contours at 1:1 scale.");
        Add("export", "Export Drawing", "Export", "", "Export the document to DXF, SVG, or vector PDF using CAM-only or Full Drawing presets.");
        Add("theme", "Toggle Theme", "Theme", "", "Switch between Dark CAD theme and High-Contrast Light drafting theme.");
        Add("command_palette", "Command Palette", "Cmds", "Ctrl+K", "Search and run any tool, constraint, annotation, view mode, or export command.");

        return map;
    }
}
