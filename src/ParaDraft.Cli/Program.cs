using System.Text.Json;
using ParaDraft.Document;
using ParaDraft.IO;
using ParaDraft.Solver;
using ParaDraft.Tools.Modify;

namespace ParaDraft.Cli;

public static class Program
{
    public static int Main(string[] args) =>
        CliApplication.Run(args, Console.Out, Console.Error);
}

public static class CliApplication
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0)
        {
            PrintUsage(stderr);
            return 2;
        }

        string cmd = args[0].ToLowerInvariant();
        try
        {
            return cmd switch
            {
                "validate" => RunValidate(args[1..], stdout, stderr),
                "export" => RunExport(args[1..], stdout, stderr),
                "set-param" => RunSetParam(args[1..], stdout, stderr),
                _ => UnknownCommand(cmd, stderr)
            };
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int RunValidate(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 1)
        {
            stderr.WriteLine("Usage: paradraft validate <file.p2d>");
            return 2;
        }

        CadDocument doc = P2dSerializer.LoadFromFile(args[0]);
        var session = new DocumentSession(doc, featureRegenerator: new FeatureGroupRegenerator());
        SolveResult res = session.LastSolveResult!;

        var report = new
        {
            status = res.Status.ToString(),
            dof = res.DegreesOfFreedom,
            maxResidual = res.MaxResidual,
            redundantIds = res.RedundantConstraintIds,
            conflictingIds = res.ConflictingConstraintIds
        };

        stdout.WriteLine(JsonSerializer.Serialize(report, IndentedJsonOptions));
        return res.ConflictingConstraintIds.Count == 0 && res.Status != SolveStatus.Diverged ? 0 : 1;
    }

    private static int RunExport(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 1)
        {
            stderr.WriteLine("Usage: paradraft export <file.p2d> --format dxf|svg|pdf --preset cam|drawing --out <path> [--sheet <name>]");
            return 2;
        }

        string inputFile = args[0];
        string? format = null;
        string presetStr = "cam";
        string? outPath = null;
        string? sheetName = null;

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--format" when i + 1 < args.Length:
                    format = args[++i].ToLowerInvariant();
                    break;
                case "--preset" when i + 1 < args.Length:
                    presetStr = args[++i].ToLowerInvariant();
                    break;
                case "--out" when i + 1 < args.Length:
                    outPath = args[++i];
                    break;
                case "--sheet" when i + 1 < args.Length:
                    sheetName = args[++i];
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(format) || string.IsNullOrWhiteSpace(outPath))
        {
            stderr.WriteLine("Missing required --format or --out argument.");
            return 2;
        }

        ExportPreset preset = presetStr switch
        {
            "cam" => ExportPreset.CamOnly,
            "drawing" => ExportPreset.FullDrawing,
            _ => throw new ArgumentException($"Invalid preset '{presetStr}'. Expected 'cam' or 'drawing'.")
        };

        CadDocument doc = P2dSerializer.LoadFromFile(inputFile);
        var session = new DocumentSession(doc, featureRegenerator: new FeatureGroupRegenerator());
        var options = new ExportOptions(Preset: preset, SheetName: sheetName);

        switch (format)
        {
            case "dxf":
                DxfExporter.ExportToFile(doc, outPath, options);
                break;
            case "svg":
                SvgExporter.ExportToFile(doc, outPath, options, session.LastSolveResult);
                break;
            case "pdf":
                PdfExporter.ExportToFile(doc, outPath, options, session.LastSolveResult);
                break;
            default:
                stderr.WriteLine($"Unsupported format '{format}'. Expected dxf, svg, or pdf.");
                return 2;
        }

        stdout.WriteLine($"Exported {format.ToUpperInvariant()} ({preset}) to {outPath}");
        return 0;
    }

    private static int RunSetParam(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 2)
        {
            stderr.WriteLine("Usage: paradraft set-param <file.p2d> <name>=<expr> [--save <out.p2d>]");
            return 2;
        }

        string inputFile = args[0];
        string assignment = args[1];
        int eqIdx = assignment.IndexOf('=');
        if (eqIdx <= 0)
        {
            stderr.WriteLine("Expected <name>=<expr> assignment.");
            return 2;
        }

        string paramName = assignment[..eqIdx].Trim();
        string expr = assignment[(eqIdx + 1)..].Trim();
        string outPath = inputFile;

        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--save" && i + 1 < args.Length)
            {
                outPath = args[++i];
            }
        }

        CadDocument doc = P2dSerializer.LoadFromFile(inputFile);
        var session = new DocumentSession(doc, featureRegenerator: new FeatureGroupRegenerator());
        ParameterDefinition? param = doc.GetParameterByName(paramName);
        if (param is null)
        {
            stderr.WriteLine($"Parameter '{paramName}' not found.");
            return 1;
        }

        session.History.Execute(new UpdateParameterCommand(param.Id, param.Name, expr, param.Comment));
        P2dSerializer.SaveToFile(doc, outPath);
        stdout.WriteLine($"Updated {paramName}={expr} (evaluated: {param.EvaluatedMm:F4} mm) -> {outPath}");
        return 0;
    }

    private static int UnknownCommand(string cmd, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown command '{cmd}'.");
        PrintUsage(stderr);
        return 2;
    }

    private static void PrintUsage(TextWriter writer)
    {
        writer.WriteLine("ParaDraft2D CLI (paradraft)");
        writer.WriteLine("  validate <file.p2d>");
        writer.WriteLine("  export <file.p2d> --format dxf|svg|pdf --preset cam|drawing --out <path> [--sheet <name>]");
        writer.WriteLine("  set-param <file.p2d> <name>=<expr> --save <out.p2d>");
    }
}
