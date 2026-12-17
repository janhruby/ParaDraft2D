using ParaDraft.Core;

namespace ParaDraft.Expressions;

public sealed record ParameterInput(
    Guid Id,
    string Name,
    string Expression,
    ExpressionUnitKind ExpectedKind = ExpressionUnitKind.Length,
    bool AllowExplicitAngle = false
);

public enum ParameterEvaluationErrorKind
{
    None,
    DuplicateName,
    ParseError,
    EvaluationError,
    CircularDependency,
    UpstreamError
}

public sealed record ParameterEvaluationOutcome(
    Guid Id,
    string Name,
    bool IsSuccess,
    double? EvaluatedCanonicalValue,
    ExpressionUnitKind UnitKind,
    ParameterEvaluationErrorKind ErrorKind,
    string? ErrorMessage,
    IReadOnlyList<string> CyclePath
);

public sealed record ParameterDagResult(
    IReadOnlyDictionary<Guid, ParameterEvaluationOutcome> OutcomesById,
    IReadOnlyDictionary<string, ExpressionValue> ResolvedVariables
);

/// <summary>
/// Evaluates named parameter expressions in topological DAG order (Kahn's algorithm) with cycle reporting.
/// </summary>
public static class ParameterDagEvaluator
{
    public static ParameterDagResult EvaluateAll(
        IEnumerable<ParameterInput> parameters,
        DisplayUnit defaultLengthUnit)
    {
        var list = parameters.ToList();
        var outcomes = new Dictionary<Guid, ParameterEvaluationOutcome>(list.Count);
        var byName = new Dictionary<string, ParameterInput>(StringComparer.Ordinal);
        var duplicateIds = new HashSet<Guid>();

        foreach (ParameterInput p in list)
        {
            if (ExpressionEvaluator.BuiltInConstants.ContainsKey(p.Name))
            {
                outcomes[p.Id] = new ParameterEvaluationOutcome(
                    p.Id, p.Name, false, null, p.ExpectedKind,
                    ParameterEvaluationErrorKind.EvaluationError,
                    $"Parameter name '{p.Name}' conflicts with built-in constant.", []);
                duplicateIds.Add(p.Id);
                continue;
            }

            if (!byName.TryAdd(p.Name, p))
            {
                outcomes[p.Id] = new ParameterEvaluationOutcome(
                    p.Id, p.Name, false, null, p.ExpectedKind,
                    ParameterEvaluationErrorKind.DuplicateName,
                    $"Duplicate parameter name '{p.Name}'.", []);
                duplicateIds.Add(p.Id);
            }
        }

        var asts = new Dictionary<Guid, ExprNode>();
        var depsById = new Dictionary<Guid, HashSet<string>>();

        foreach (ParameterInput p in list)
        {
            if (duplicateIds.Contains(p.Id))
            {
                continue;
            }

            try
            {
                ExprNode ast = ExpressionParser.Parse(p.Expression);
                asts[p.Id] = ast;

                var refs = new HashSet<string>(StringComparer.Ordinal);
                foreach (string name in ast.CollectReferencedIdentifiers())
                {
                    if (!ExpressionEvaluator.BuiltInConstants.ContainsKey(name))
                    {
                        refs.Add(name);
                    }
                }
                depsById[p.Id] = refs;
            }
            catch (ExpressionParseException ex)
            {
                outcomes[p.Id] = new ParameterEvaluationOutcome(
                    p.Id, p.Name, false, null, p.ExpectedKind,
                    ParameterEvaluationErrorKind.ParseError,
                    ex.Message, []);
            }
        }

        // Build adjacency list (dep -> dependents) and in-degree map for Kahn's topological sort
        var inDegree = new Dictionary<Guid, int>();
        var dependents = new Dictionary<Guid, List<Guid>>();
        foreach (Guid id in asts.Keys)
        {
            inDegree[id] = 0;
            dependents[id] = [];
        }

        foreach (var (id, depNames) in depsById)
        {
            foreach (string depName in depNames)
            {
                if (byName.TryGetValue(depName, out ParameterInput? depParam) && asts.ContainsKey(depParam.Id))
                {
                    dependents[depParam.Id].Add(id);
                    inDegree[id]++;
                }
            }
        }

        var queue = new Queue<Guid>();
        foreach (var (id, deg) in inDegree)
        {
            if (deg == 0)
            {
                queue.Enqueue(id);
            }
        }

        var topoOrder = new List<Guid>(asts.Count);
        while (queue.Count > 0)
        {
            Guid curr = queue.Dequeue();
            topoOrder.Add(curr);
            foreach (Guid next in dependents[curr])
            {
                inDegree[next]--;
                if (inDegree[next] == 0)
                {
                    queue.Enqueue(next);
                }
            }
        }

        // Any node with remaining inDegree > 0 participates in or depends on a cycle
        var cyclicOrBlocked = new HashSet<Guid>();
        foreach (var (id, deg) in inDegree)
        {
            if (deg > 0)
            {
                cyclicOrBlocked.Add(id);
            }
        }

        if (cyclicOrBlocked.Count > 0)
        {
            var idToParam = list.Where(p => asts.ContainsKey(p.Id)).ToDictionary(p => p.Id);
            foreach (Guid id in cyclicOrBlocked)
            {
                ParameterInput p = idToParam[id];
                IReadOnlyList<string> cyclePath = FindCyclePath(id, idToParam, byName, depsById, cyclicOrBlocked);
                string cycleText = cyclePath.Count > 0
                    ? string.Join(" -> ", cyclePath)
                    : p.Name;
                outcomes[id] = new ParameterEvaluationOutcome(
                    id,
                    p.Name,
                    false,
                    null,
                    p.ExpectedKind,
                    ParameterEvaluationErrorKind.CircularDependency,
                    $"Circular dependency detected: {cycleText}.",
                    cyclePath);
            }
        }

        var resolvedVars = new Dictionary<string, ExpressionValue>(StringComparer.Ordinal);
        var byId = list.ToDictionary(p => p.Id);

        foreach (Guid id in topoOrder)
        {
            ParameterInput p = byId[id];
            bool hasUpstreamError = false;
            string? failedDepName = null;
            foreach (string depName in depsById[id])
            {
                if (byName.TryGetValue(depName, out ParameterInput? depParam) &&
                    outcomes.TryGetValue(depParam.Id, out ParameterEvaluationOutcome? depOut) &&
                    !depOut.IsSuccess)
                {
                    hasUpstreamError = true;
                    failedDepName = depName;
                    break;
                }
            }

            if (hasUpstreamError)
            {
                outcomes[id] = new ParameterEvaluationOutcome(
                    id, p.Name, false, null, p.ExpectedKind,
                    ParameterEvaluationErrorKind.UpstreamError,
                    $"Depends on invalid parameter '{failedDepName}'.", []);
                continue;
            }

            try
            {
                var ctx = new ExpressionEvaluationContext(
                    defaultLengthUnit,
                    p.ExpectedKind,
                    resolvedVars,
                    p.AllowExplicitAngle);
                ExpressionValue val = ExpressionEvaluator.Evaluate(asts[id], ctx);
                resolvedVars[p.Name] = val;
                outcomes[id] = new ParameterEvaluationOutcome(
                    id, p.Name, true, val.CanonicalValue, val.Kind,
                    ParameterEvaluationErrorKind.None, null, []);
            }
            catch (ExpressionEvaluationException ex)
            {
                outcomes[id] = new ParameterEvaluationOutcome(
                    id, p.Name, false, null, p.ExpectedKind,
                    ParameterEvaluationErrorKind.EvaluationError,
                    ex.Message, []);
            }
        }

        return new ParameterDagResult(outcomes, resolvedVars);
    }

    private static IReadOnlyList<string> FindCyclePath(
        Guid startId,
        Dictionary<Guid, ParameterInput> idToParam,
        Dictionary<string, ParameterInput> byName,
        Dictionary<Guid, HashSet<string>> depsById,
        HashSet<Guid> cyclicSet)
    {
        var stack = new List<Guid>();
        var onStack = new Dictionary<Guid, int>();
        var visited = new HashSet<Guid>();

        IReadOnlyList<string>? Dfs(Guid current)
        {
            onStack[current] = stack.Count;
            stack.Add(current);

            if (depsById.TryGetValue(current, out var depNames))
            {
                foreach (string depName in depNames)
                {
                    if (!byName.TryGetValue(depName, out var depParam) || !cyclicSet.Contains(depParam.Id))
                    {
                        continue;
                    }

                    if (onStack.TryGetValue(depParam.Id, out int idx))
                    {
                        var path = new List<string>(stack.Count - idx + 1);
                        for (int k = idx; k < stack.Count; k++)
                        {
                            path.Add(idToParam[stack[k]].Name);
                        }
                        path.Add(depParam.Name);
                        return path;
                    }

                    if (!visited.Contains(depParam.Id))
                    {
                        var found = Dfs(depParam.Id);
                        if (found is not null)
                        {
                            return found;
                        }
                    }
                }
            }

            stack.RemoveAt(stack.Count - 1);
            onStack.Remove(current);
            visited.Add(current);
            return null;
        }

        return Dfs(startId) ?? [];
    }
}
