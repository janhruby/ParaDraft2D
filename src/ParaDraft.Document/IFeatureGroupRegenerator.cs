using ParaDraft.Expressions;

namespace ParaDraft.Document;

/// <summary>
/// Regenerates derived FeatureGroup entities (Offset, Patterns, Mirror) during DocumentSession.Recompute().
/// </summary>
public interface IFeatureGroupRegenerator
{
    void Regenerate(CadDocument document, IReadOnlyDictionary<string, ExpressionValue> resolvedVariables);
}
