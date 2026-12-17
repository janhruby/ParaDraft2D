using ParaDraft.Core;
using ParaDraft.Expressions;
using Shouldly;
using Xunit;

namespace ParaDraft.Expressions.Tests;

public class ExpressionAndDagTests
{
    [Fact]
    public void Evaluate_PrecedenceAndRightAssociativePower_AreExact()
    {
        var ctx = new ExpressionEvaluationContext(
            DisplayUnit.Millimeters,
            ExpressionUnitKind.Dimensionless,
            new Dictionary<string, ExpressionValue>());

        ExpressionEvaluator.Evaluate("2 + 3 * 4 ^ 2", ctx).CanonicalValue.ShouldBe(50.0, 1e-12);
        ExpressionEvaluator.Evaluate("2 ^ 3 ^ 2", ctx).CanonicalValue.ShouldBe(512.0, 1e-12);
        ExpressionEvaluator.Evaluate("-3 ^ 2 + 10", ctx).CanonicalValue.ShouldBe(19.0, 1e-12); // (-3)^2 + 10 per grammar UnaryExpr inside PowExpr
        ExpressionEvaluator.Evaluate("-(3 ^ 2) + 10", ctx).CanonicalValue.ShouldBe(1.0, 1e-12);
    }

    [Fact]
    public void Evaluate_UnitConversionsAndTrigFunctions_WorkAcrossUnits()
    {
        var vars = new Dictionary<string, ExpressionValue>
        {
            ["plate_w"] = new(80.0, UnitDimension.Length)
        };

        var mmCtx = new ExpressionEvaluationContext(DisplayUnit.Millimeters, ExpressionUnitKind.Length, vars);
        ExpressionEvaluator.Evaluate("2.5 in", mmCtx).CanonicalValue.ShouldBe(63.5, 1e-12);
        ExpressionEvaluator.Evaluate("cos(45 deg) * 20 mm", mmCtx).CanonicalValue.ShouldBe(Math.Sqrt(2.0) * 10.0, 1e-12);
        ExpressionEvaluator.Evaluate("plate_w / 2 + 5", mmCtx).CanonicalValue.ShouldBe(45.0, 1e-12);
        ExpressionEvaluator.Evaluate("sqrt(30 mm ^ 2 + 40 mm ^ 2)", mmCtx).CanonicalValue.ShouldBe(50.0, 1e-12);

        var inchCtx = new ExpressionEvaluationContext(DisplayUnit.Inches, ExpressionUnitKind.Length, vars);
        ExpressionEvaluator.Evaluate("2", inchCtx).CanonicalValue.ShouldBe(50.8, 1e-12);

        var angleCtx = new ExpressionEvaluationContext(DisplayUnit.Millimeters, ExpressionUnitKind.Angle, vars);
        ExpressionEvaluator.Evaluate("90", angleCtx).CanonicalValue.ShouldBe(Math.PI * 0.5, 1e-12);
        ExpressionEvaluator.Evaluate("1.5707963267948966 rad", angleCtx).CanonicalValue.ShouldBe(Math.PI * 0.5, 1e-12);
        ExpressionEvaluator.Evaluate("(pi / 2) * 1 rad", angleCtx).CanonicalValue.ShouldBe(Math.PI * 0.5, 1e-12);
        ExpressionEvaluator.Evaluate("atan2(10 mm, 10 mm)", angleCtx).CanonicalValue.ShouldBe(Math.PI * 0.25, 1e-12);
    }

    [Fact]
    public void Evaluate_AllBuiltInFunctions_ReturnExpectedValues()
    {
        var ctx = new ExpressionEvaluationContext(
            DisplayUnit.Millimeters,
            ExpressionUnitKind.Dimensionless,
            new Dictionary<string, ExpressionValue>());

        ExpressionEvaluator.Evaluate("sin(pi / 6) + cos(0) + tan(45 deg)", ctx).CanonicalValue.ShouldBe(2.5, 1e-12);
        ExpressionEvaluator.Evaluate("abs(-7.5) + min(4, 2, 9) + max(4, 2, 9)", ctx).CanonicalValue.ShouldBe(18.5, 1e-12);
        ExpressionEvaluator.Evaluate("round(2.5) + floor(2.9) + ceil(2.1)", ctx).CanonicalValue.ShouldBe(8.0, 1e-12);
        ExpressionEvaluator.Evaluate("asin(1) / tau", ctx).CanonicalValue.ShouldBe(0.25, 1e-12);
        ExpressionEvaluator.Evaluate("acos(0)", ctx).CanonicalValue.ShouldBe(Math.PI * 0.5, 1e-12);
    }

    [Fact]
    public void DagEvaluator_MultiLevelDependencies_EvaluatesInTopologicalOrder()
    {
        var idW = Guid.NewGuid();
        var idHole = Guid.NewGuid();
        var idMargin = Guid.NewGuid();

        // Intentionally provide dependents before dependencies
        var result = ParameterDagEvaluator.EvaluateAll([
            new ParameterInput(idMargin, "margin", "hole_d * 1.5"),
            new ParameterInput(idHole, "hole_d", "plate_w / 8"),
            new ParameterInput(idW, "plate_w", "80 mm")
        ], DisplayUnit.Millimeters);

        result.OutcomesById[idW].IsSuccess.ShouldBeTrue();
        result.OutcomesById[idW].EvaluatedCanonicalValue!.Value.ShouldBe(80.0, 1e-12);

        result.OutcomesById[idHole].IsSuccess.ShouldBeTrue();
        result.OutcomesById[idHole].EvaluatedCanonicalValue!.Value.ShouldBe(10.0, 1e-12);

        result.OutcomesById[idMargin].IsSuccess.ShouldBeTrue();
        result.OutcomesById[idMargin].EvaluatedCanonicalValue!.Value.ShouldBe(15.0, 1e-12);
    }

    [Fact]
    public void DagEvaluator_CircularDependencyAndErrors_ReportCleanlyWithoutCrashing()
    {
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();
        var idC = Guid.NewGuid();
        var idDown = Guid.NewGuid();
        var idBad = Guid.NewGuid();

        var result = ParameterDagEvaluator.EvaluateAll([
            new ParameterInput(idA, "a", "b + 1"),
            new ParameterInput(idB, "b", "c + 1"),
            new ParameterInput(idC, "c", "a + 1"),
            new ParameterInput(idDown, "downstream", "a * 2"),
            new ParameterInput(idBad, "bad_expr", "10 + * 2")
        ], DisplayUnit.Millimeters);

        result.OutcomesById[idA].ErrorKind.ShouldBe(ParameterEvaluationErrorKind.CircularDependency);
        result.OutcomesById[idA].CyclePath.Count.ShouldBeGreaterThanOrEqualTo(3);
        result.OutcomesById[idB].ErrorKind.ShouldBe(ParameterEvaluationErrorKind.CircularDependency);
        result.OutcomesById[idC].ErrorKind.ShouldBe(ParameterEvaluationErrorKind.CircularDependency);
        result.OutcomesById[idDown].ErrorKind.ShouldBe(ParameterEvaluationErrorKind.CircularDependency);
        result.OutcomesById[idBad].ErrorKind.ShouldBe(ParameterEvaluationErrorKind.ParseError);
    }
}
