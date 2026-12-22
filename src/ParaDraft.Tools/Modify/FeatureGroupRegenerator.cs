using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

/// <summary>
/// Parametrically regenerates derived FeatureGroups whenever source geometry or parameters change.
/// </summary>
public sealed class FeatureGroupRegenerator : IFeatureGroupRegenerator
{
    private readonly IReadOnlyList<IFeatureGroupRegenerationStrategy> _strategies;

    public FeatureGroupRegenerator()
        : this(
        [
            new OffsetGroupRegenerationStrategy(),
            new LinearPatternRegenerationStrategy(),
            new CircularPatternRegenerationStrategy()
        ])
    {
    }

    public FeatureGroupRegenerator(IEnumerable<IFeatureGroupRegenerationStrategy> strategies)
    {
        ArgumentNullException.ThrowIfNull(strategies);
        _strategies = strategies.ToList();
    }

    public void Regenerate(CadDocument document, IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(resolvedVariables);

        foreach (FeatureGroup group in document.FeatureGroups)
        {
            foreach (IFeatureGroupRegenerationStrategy strategy in _strategies)
            {
                if (strategy.CanHandle(group))
                {
                    strategy.Regenerate(document, group, resolvedVariables);
                    break;
                }
            }
        }
    }
}
