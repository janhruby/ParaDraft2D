using ParaDraft.Expressions;
using ParaDraft.Solver;

namespace ParaDraft.Document;

/// <summary>
/// Manages a CadDocument with undoable command history, parameter expression evaluation, and constraint solving.
/// </summary>
public sealed class DocumentSession
{
    private readonly IConstraintSolver _solver;
    private readonly Dictionary<Guid, ParameterEvaluationOutcome> _parameterDiagnostics = new();
    private readonly Dictionary<Guid, string> _constraintExpressionErrors = new();

    public DocumentSession(CadDocument document, IConstraintSolver? solver = null)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        _solver = solver ?? new ConstraintSolver();
        History = new CommandHistory(Document, _ => Recompute());
        Recompute();
    }

    public CadDocument Document { get; }
    public CommandHistory History { get; }
    public SolveResult? LastSolveResult { get; private set; }
    public IReadOnlyDictionary<Guid, ParameterEvaluationOutcome> ParameterDiagnostics => _parameterDiagnostics;
    public IReadOnlyDictionary<Guid, string> ConstraintExpressionErrors => _constraintExpressionErrors;

    public SolveResult Recompute()
    {
        _parameterDiagnostics.Clear();
        _constraintExpressionErrors.Clear();

        // 1. Evaluate Parameter DAG
        var inputs = Document.Parameters.Select(p =>
            new ParameterInput(p.Id, p.Name, p.Expression, ExpressionUnitKind.Length));
        ParameterDagResult dagResult = ParameterDagEvaluator.EvaluateAll(inputs, Document.DefaultUnit);

        foreach (ParameterDefinition param in Document.Parameters)
        {
            if (dagResult.OutcomesById.TryGetValue(param.Id, out ParameterEvaluationOutcome? outcome))
            {
                _parameterDiagnostics[param.Id] = outcome;
                if (outcome.IsSuccess && outcome.EvaluatedCanonicalValue is { } val)
                {
                    param.EvaluatedMm = val;
                }
            }
        }

        // 2. Evaluate constraint expressions
        foreach (ConstraintDefinition constraint in Document.Constraints)
        {
            if (!constraint.IsDimensional || !constraint.IsDriving || string.IsNullOrWhiteSpace(constraint.Expression))
            {
                continue;
            }

            ExpressionUnitKind expected = constraint.Kind == ConstraintKind.Angle
                ? ExpressionUnitKind.Angle
                : ExpressionUnitKind.Length;

            try
            {
                var ctx = new ExpressionEvaluationContext(
                    Document.DefaultUnit,
                    expected,
                    dagResult.ResolvedVariables);
                ExpressionValue val = ExpressionEvaluator.Evaluate(constraint.Expression, ctx);
                constraint.Value = val.CanonicalValue;
            }
            catch (Exception ex) when (ex is ExpressionParseException or ExpressionEvaluationException)
            {
                _constraintExpressionErrors[constraint.Id] = ex.Message;
            }
        }

        // 3. Solve constraints
        SolverSystem system = DocumentSolverBridge.BuildSolverSystem(Document);
        SolveResult result = _solver.Solve(system, new SolveOptions());
        DocumentSolverBridge.ApplySolveResult(Document, result);
        LastSolveResult = result;
        return result;
    }

    public SolveResult PreviewDrag(DragTarget dragTarget)
    {
        SolverSystem system = DocumentSolverBridge.BuildSolverSystem(Document);
        SolveResult result = _solver.Solve(system, new SolveOptions(
            ComputeDiagnostics: false,
            DragTarget: dragTarget));
        DocumentSolverBridge.ApplySolveResult(Document, result);
        LastSolveResult = result;
        return result;
    }

    public void CommitDrag(
        IReadOnlyDictionary<Guid, (double X, double Y)> preDragPositions,
        string description = "Drag Geometry")
    {
        var deltas = new Dictionary<Guid, (double OldX, double OldY, double NewX, double NewY)>();
        foreach (var (id, oldPos) in preDragPositions)
        {
            PointEntity? pt = Document.GetPoint(id);
            if (pt is null || pt.IsOrigin)
            {
                continue;
            }

            double newX = pt.X;
            double newY = pt.Y;
            if (Math.Abs(newX - oldPos.X) > 1e-12 || Math.Abs(newY - oldPos.Y) > 1e-12)
            {
                deltas[id] = (oldPos.X, oldPos.Y, newX, newY);
                pt.X = oldPos.X;
                pt.Y = oldPos.Y;
            }
        }

        if (deltas.Count > 0)
        {
            History.Execute(new MovePointsCommand(deltas, description));
        }
        else
        {
            Recompute();
        }
    }
}
