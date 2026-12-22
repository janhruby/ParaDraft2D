using System.Text;
using ParaDraft.Document;
using ParaDraft.Solver;

namespace ParaDraft.IO;

public interface IDocumentExporter
{
    string FormatId { get; }
    byte[] ExportBytes(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null);
    void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null);
}

public interface IDocumentImporter
{
    string FormatId { get; }
    CadDocument ImportFromFile(string filePath);
}

public interface IDocumentExporterRegistry
{
    IReadOnlyCollection<string> SupportedFormats { get; }
    bool TryGet(string formatId, out IDocumentExporter exporter);
    IDocumentExporter GetRequired(string formatId);
}

public interface IDocumentImporterRegistry
{
    IReadOnlyCollection<string> SupportedFormats { get; }
    bool TryGet(string formatId, out IDocumentImporter importer);
    IDocumentImporter GetRequired(string formatId);
}

public sealed class DxfDocumentExporter : IDocumentExporter
{
    public string FormatId => "dxf";

    public byte[] ExportBytes(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null) =>
        DxfExporter.ExportBytes(document, options);

    public void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null) =>
        DxfExporter.ExportToFile(document, filePath, options);
}

public sealed class SvgDocumentExporter : IDocumentExporter
{
    public string FormatId => "svg";

    public byte[] ExportBytes(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null) =>
        Encoding.UTF8.GetBytes(SvgExporter.Export(document, options, solveResult));

    public void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null) =>
        SvgExporter.ExportToFile(document, filePath, options, solveResult);
}

public sealed class PdfDocumentExporter : IDocumentExporter
{
    public string FormatId => "pdf";

    public byte[] ExportBytes(CadDocument document, ExportOptions? options = null, SolveResult? solveResult = null) =>
        PdfExporter.ExportBytes(document, options, solveResult);

    public void ExportToFile(CadDocument document, string filePath, ExportOptions? options = null, SolveResult? solveResult = null) =>
        PdfExporter.ExportToFile(document, filePath, options, solveResult);
}

public sealed class DxfDocumentImporter : IDocumentImporter
{
    public string FormatId => "dxf";

    public CadDocument ImportFromFile(string filePath) => DxfImporter.ImportFromFile(filePath);
}

public sealed class SvgDocumentImporter : IDocumentImporter
{
    public string FormatId => "svg";

    public CadDocument ImportFromFile(string filePath) => SvgImporter.ImportFromFile(filePath);
}

public sealed class DocumentExporterRegistry : IDocumentExporterRegistry
{
    private readonly Dictionary<string, IDocumentExporter> _exporters = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> SupportedFormats => _exporters.Keys;

    public void Register(IDocumentExporter exporter)
    {
        ArgumentNullException.ThrowIfNull(exporter);
        _exporters[exporter.FormatId] = exporter;
    }

    public bool TryGet(string formatId, out IDocumentExporter exporter) =>
        _exporters.TryGetValue(formatId, out exporter!);

    public IDocumentExporter GetRequired(string formatId)
    {
        if (TryGet(formatId, out IDocumentExporter exporter))
        {
            return exporter;
        }
        throw new ArgumentOutOfRangeException(nameof(formatId), $"Unsupported export format '{formatId}'.");
    }

    public static DocumentExporterRegistry CreateDefault()
    {
        var registry = new DocumentExporterRegistry();
        registry.Register(new DxfDocumentExporter());
        registry.Register(new SvgDocumentExporter());
        registry.Register(new PdfDocumentExporter());
        return registry;
    }
}

public sealed class DocumentImporterRegistry : IDocumentImporterRegistry
{
    private readonly Dictionary<string, IDocumentImporter> _importers = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> SupportedFormats => _importers.Keys;

    public void Register(IDocumentImporter importer)
    {
        ArgumentNullException.ThrowIfNull(importer);
        _importers[importer.FormatId] = importer;
    }

    public bool TryGet(string formatId, out IDocumentImporter importer) =>
        _importers.TryGetValue(formatId, out importer!);

    public IDocumentImporter GetRequired(string formatId)
    {
        if (TryGet(formatId, out IDocumentImporter importer))
        {
            return importer;
        }
        throw new ArgumentOutOfRangeException(nameof(formatId), $"Unsupported import format '{formatId}'.");
    }

    public static DocumentImporterRegistry CreateDefault()
    {
        var registry = new DocumentImporterRegistry();
        registry.Register(new DxfDocumentImporter());
        registry.Register(new SvgDocumentImporter());
        return registry;
    }
}
