using ParaDraft.Document;
using ParaDraft.IO;
using ParaDraft.Solver;

namespace ParaDraft.App.Services;

public interface IWorkspaceDocumentService
{
    CadDocument LoadDocument(string filePath);
    void SaveDocument(CadDocument document, string filePath);
    CadDocument ImportDocument(string formatId, string filePath);
    void ExportDocument(string formatId, CadDocument document, string filePath, ExportOptions options, SolveResult? solveResult);
}

public sealed class WorkspaceDocumentService : IWorkspaceDocumentService
{
    private readonly IDocumentExporterRegistry _exporters;
    private readonly IDocumentImporterRegistry _importers;

    public WorkspaceDocumentService()
        : this(DocumentExporterRegistry.CreateDefault(), DocumentImporterRegistry.CreateDefault())
    {
    }

    public WorkspaceDocumentService(
        IDocumentExporterRegistry exporters,
        IDocumentImporterRegistry importers)
    {
        _exporters = exporters ?? throw new ArgumentNullException(nameof(exporters));
        _importers = importers ?? throw new ArgumentNullException(nameof(importers));
    }

    public CadDocument LoadDocument(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return P2dSerializer.LoadFromFile(filePath);
    }

    public void SaveDocument(CadDocument document, string filePath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        P2dSerializer.SaveToFile(document, filePath);
    }

    public CadDocument ImportDocument(string formatId, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formatId);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return _importers.GetRequired(formatId).ImportFromFile(filePath);
    }

    public void ExportDocument(string formatId, CadDocument document, string filePath, ExportOptions options, SolveResult? solveResult)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formatId);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(options);
        _exporters.GetRequired(formatId).ExportToFile(document, filePath, options, solveResult);
    }
}
