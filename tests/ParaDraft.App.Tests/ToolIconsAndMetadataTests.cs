using ParaDraft.App.Icons;
using ParaDraft.App.ViewModels;
using ParaDraft.Document;
using Shouldly;
using Xunit;

namespace ParaDraft.App.Tests;

public class ToolIconsAndMetadataTests
{
    private static readonly string[] AdditionalWorkspaceKeys =
    [
        "linear_pattern",
        "circular_pattern",
        "construction",
        "lineweights",
        "undo",
        "redo",
        "zoom_fit",
        "center_mark",
        "center_line",
        "hatch",
        "add_sheet",
        "view_design",
        "view_cam",
        "export",
        "theme",
        "command_palette"
    ];

    [Fact]
    public void EveryRegisteredTool_HasIconAndMetadata()
    {
        var tab = new DocumentTabViewModel(CadDocument.CreateDefault("Test"));
        tab.Tools.Tools.Count.ShouldBe(22);

        foreach (string toolId in tab.Tools.Tools.Keys)
        {
            CadIconCatalog.TryGet(toolId, out CadIconDefinition icon).ShouldBeTrue($"Missing icon for tool '{toolId}'");
            icon.Primitives.ShouldNotBeEmpty();

            ToolMetadataCatalog.TryGet(toolId, out ToolMetadata meta).ShouldBeTrue($"Missing metadata for tool '{toolId}'");
            meta.Title.ShouldNotBeNullOrWhiteSpace();
            meta.ShortLabel.ShouldNotBeNullOrWhiteSpace();
            meta.Description.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void EveryConstraintKind_HasIconAndMetadata()
    {
        foreach (ConstraintKind kind in Enum.GetValues<ConstraintKind>())
        {
            string key = kind.ToString();
            CadIconCatalog.TryGet(key, out CadIconDefinition icon).ShouldBeTrue($"Missing icon for constraint '{key}'");
            icon.Primitives.ShouldNotBeEmpty();

            ToolMetadataCatalog.TryGet(key, out ToolMetadata meta).ShouldBeTrue($"Missing metadata for constraint '{key}'");
            meta.Title.ShouldNotBeNullOrWhiteSpace();
            meta.ShortLabel.ShouldNotBeNullOrWhiteSpace();
            meta.Description.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void EveryWorkspaceAction_HasIconAndMetadata()
    {
        foreach (string key in AdditionalWorkspaceKeys)
        {
            CadIconCatalog.TryGet(key, out _).ShouldBeTrue($"Missing icon for action '{key}'");
            ToolMetadataCatalog.TryGet(key, out ToolMetadata meta).ShouldBeTrue($"Missing metadata for action '{key}'");
            meta.Title.ShouldNotBeNullOrWhiteSpace();
            meta.ShortLabel.ShouldNotBeNullOrWhiteSpace();
            meta.Description.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void EveryIconAndMetadataEntry_IsValidAndPaired()
    {
        CadIconCatalog.All.Count.ShouldBe(ToolMetadataCatalog.All.Count);

        foreach (CadIconDefinition def in CadIconCatalog.All)
        {
            ToolMetadataCatalog.TryGet(def.Key, out _).ShouldBeTrue($"Icon '{def.Key}' is missing metadata.");
            def.Primitives.ShouldNotBeEmpty($"Icon '{def.Key}' has no primitives.");

            foreach (IconPrimitive primitive in def.Primitives)
            {
                ValidatePrimitive(def.Key, primitive);
            }
        }
    }

    private static void ValidatePrimitive(string key, IconPrimitive primitive)
    {
        static void CheckCoord(string k, double v)
        {
            double.IsFinite(v).ShouldBeTrue($"Non-finite coordinate in icon '{k}'");
            v.ShouldBeInRange(-2.0, 22.0, $"Out-of-bounds coordinate {v} in icon '{k}'");
        }

        switch (primitive)
        {
            case IconLine line:
                CheckCoord(key, line.X1);
                CheckCoord(key, line.Y1);
                CheckCoord(key, line.X2);
                CheckCoord(key, line.Y2);
                line.ThicknessScale.ShouldBeGreaterThan(0.0);
                break;

            case IconPolyline poly:
                poly.Points.Count.ShouldBeGreaterThanOrEqualTo(2, $"Polyline in icon '{key}' must have >= 2 points.");
                foreach ((double x, double y) in poly.Points)
                {
                    CheckCoord(key, x);
                    CheckCoord(key, y);
                }
                poly.ThicknessScale.ShouldBeGreaterThan(0.0);
                break;

            case IconCircle circle:
                CheckCoord(key, circle.Cx);
                CheckCoord(key, circle.Cy);
                circle.Radius.ShouldBeGreaterThan(0.0);
                circle.ThicknessScale.ShouldBeGreaterThan(0.0);
                break;

            case IconArc arc:
                CheckCoord(key, arc.Cx);
                CheckCoord(key, arc.Cy);
                arc.Radius.ShouldBeGreaterThan(0.0);
                Math.Abs(arc.SweepDeg).ShouldBeGreaterThan(0.0);
                arc.ThicknessScale.ShouldBeGreaterThan(0.0);
                break;

            case IconRect rect:
                CheckCoord(key, rect.X);
                CheckCoord(key, rect.Y);
                rect.Width.ShouldBeGreaterThan(0.0);
                rect.Height.ShouldBeGreaterThan(0.0);
                rect.ThicknessScale.ShouldBeGreaterThan(0.0);
                break;

            case IconDot dot:
                CheckCoord(key, dot.Cx);
                CheckCoord(key, dot.Cy);
                dot.Radius.ShouldBeGreaterThan(0.0);
                break;

            default:
                throw new InvalidOperationException($"Unknown primitive type '{primitive.GetType().Name}' in icon '{key}'.");
        }
    }
}
