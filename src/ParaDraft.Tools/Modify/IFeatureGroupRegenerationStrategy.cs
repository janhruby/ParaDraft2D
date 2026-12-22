using ParaDraft.Document;
using ParaDraft.Expressions;

namespace ParaDraft.Tools.Modify;

public interface IFeatureGroupRegenerationStrategy
{
    bool CanHandle(FeatureGroup group);
    void Regenerate(CadDocument document, FeatureGroup group, IReadOnlyDictionary<string, ExpressionValue> resolvedVariables);
}

public abstract class FeatureGroupRegenerationStrategy<TGroup> : IFeatureGroupRegenerationStrategy
    where TGroup : FeatureGroup
{
    public bool CanHandle(FeatureGroup group) => group is TGroup;

    public void Regenerate(
        CadDocument document,
        FeatureGroup group,
        IReadOnlyDictionary<string, ExpressionValue> resolvedVariables)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(resolvedVariables);

        if (group is TGroup typed)
        {
            RegenerateCore(document, typed, resolvedVariables);
        }
    }

    protected abstract void RegenerateCore(
        CadDocument document,
        TGroup group,
        IReadOnlyDictionary<string, ExpressionValue> resolvedVariables);
}

internal static class FeatureGroupGeometryHelper
{
    internal static List<PointEntity> CollectOrderedUniquePoints(CadDocument doc, List<Guid> entityIds)
    {
        var seen = new HashSet<Guid>();
        var pts = new List<PointEntity>();

        void AddPt(Guid id)
        {
            if (seen.Add(id) && doc.GetPoint(id) is { } pt)
            {
                pts.Add(pt);
            }
        }

        foreach (Guid id in entityIds)
        {
            switch (doc.GetEntity(id))
            {
                case PointEntity p:
                    AddPt(p.Id);
                    break;
                case LineEntity l:
                    AddPt(l.StartPointId);
                    AddPt(l.EndPointId);
                    break;
                case CircleEntity c:
                    AddPt(c.CenterPointId);
                    break;
                case ArcEntity a:
                    AddPt(a.CenterPointId);
                    AddPt(a.StartPointId);
                    AddPt(a.EndPointId);
                    break;
            }
        }
        return pts;
    }

    internal static void SyncRadii(CadDocument doc, List<Guid> sourceIds, List<Guid> genIds, int instances)
    {
        var srcCircles = sourceIds.Select(doc.GetEntity).OfType<CircleEntity>().ToList();
        var genCircles = genIds.Select(doc.GetEntity).OfType<CircleEntity>().ToList();
        if (srcCircles.Count > 0 && genCircles.Count == srcCircles.Count * instances)
        {
            int idx = 0;
            for (int inst = 0; inst < instances; inst++)
            {
                foreach (CircleEntity sc in srcCircles)
                {
                    genCircles[idx++].Radius = sc.Radius;
                }
            }
        }
    }
}
