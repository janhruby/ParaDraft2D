namespace ParaDraft.App.Icons;

public static partial class CadIconCatalog
{
    private static readonly Dictionary<string, CadIconDefinition> Icons = BuildRegistry();

    public static IReadOnlyCollection<CadIconDefinition> All => Icons.Values;

    public static bool TryGet(string? key, out CadIconDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(key) && Icons.TryGetValue(key, out CadIconDefinition? found))
        {
            definition = found;
            return true;
        }

        definition = null!;
        return false;
    }

    public static CadIconDefinition Get(string key) =>
        TryGet(key, out CadIconDefinition def)
            ? def
            : throw new KeyNotFoundException($"CAD icon key '{key}' is not registered.");

    private static Dictionary<string, CadIconDefinition> BuildRegistry()
    {
        var map = new Dictionary<string, CadIconDefinition>(StringComparer.OrdinalIgnoreCase);
        RegisterSketchAndModifyIcons(map);
        RegisterConstraintAndAnnotationIcons(map);
        RegisterWorkspaceActionIcons(map);
        return map;
    }

    private static void Register(
        Dictionary<string, CadIconDefinition> map,
        string key,
        params IconPrimitive[] primitives) =>
        map[key] = new CadIconDefinition(key, primitives);

    private static void RegisterWorkspaceActionIcons(Dictionary<string, CadIconDefinition> map)
    {
        Register(
            map,
            "view_design",
            new IconRect(2.5, 2.5, 15.0, 15.0, 1.5, IconStrokeStyle.Dashed),
            new IconLine(2.5, 10.0, 17.5, 10.0, IconStrokeStyle.Dashed, 0.8),
            new IconLine(10.0, 2.5, 10.0, 17.5, IconStrokeStyle.Dashed, 0.8),
            new IconRect(5.0, 5.5, 10.0, 9.0, 0.0, IconStrokeStyle.Accent),
            new IconDot(5.0, 5.5, 1.3),
            new IconDot(15.0, 14.5, 1.3));

        Register(
            map,
            "view_cam",
            new IconPolyline(
                [(3.5, 15.5), (3.5, 4.5), (12.5, 4.5), (16.5, 8.5), (16.5, 15.5)],
                Closed: true,
                IconStrokeStyle.Accent,
                ThicknessScale: 1.25),
            new IconCircle(9.0, 10.5, 2.3, IconStrokeStyle.Primary));

        Register(
            map,
            "export",
            new IconPolyline([(3.5, 12.5), (3.5, 16.5), (16.5, 16.5), (16.5, 12.5)]),
            new IconLine(10.0, 13.0, 10.0, 3.5, IconStrokeStyle.Accent, 1.2),
            new IconPolyline([(6.5, 6.8), (10.0, 3.3), (13.5, 6.8)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.2));

        Register(
            map,
            "theme",
            new IconCircle(10.0, 10.0, 6.8),
            new IconPolyline(
                [(10.0, 3.3), (12.8, 3.9), (15.1, 5.8), (16.5, 8.4), (16.5, 11.6), (15.1, 14.2), (12.8, 16.1), (10.0, 16.7)],
                Closed: true,
                IconStrokeStyle.Accent,
                Fill: true));

        Register(
            map,
            "command_palette",
            new IconRect(2.5, 3.5, 15.0, 13.0, 2.0),
            new IconPolyline([(5.5, 7.5), (8.2, 10.0), (5.5, 12.5)], Style: IconStrokeStyle.Accent, ThicknessScale: 1.2),
            new IconLine(9.5, 12.5, 14.5, 12.5, IconStrokeStyle.Accent, 1.2));
    }
}
