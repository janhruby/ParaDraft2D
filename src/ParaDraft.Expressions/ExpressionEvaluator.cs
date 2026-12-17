using ParaDraft.Core;

namespace ParaDraft.Expressions;

public enum ExpressionExpectedKind
{
    Dimensionless,
    Length,
    Angle,
    LengthOrExplicitAngle
}

public sealed record ExpressionEvaluationContext(
    DisplayUnit DefaultLengthUnit,
    ExpressionUnitKind ExpectedKind,
    IReadOnlyDictionary<string, ExpressionValue> Variables,
    bool AllowExplicitAngle = false
);

public static class ExpressionEvaluator
{
    public static readonly IReadOnlyDictionary<string, ExpressionValue> BuiltInConstants =
        new Dictionary<string, ExpressionValue>(StringComparer.Ordinal)
        {
            ["pi"] = new(Math.PI, UnitDimension.Dimensionless),
            ["tau"] = new(2.0 * Math.PI, UnitDimension.Dimensionless)
        };

    public static ExpressionValue Evaluate(string expression, ExpressionEvaluationContext context)
    {
        ExprNode ast = ExpressionParser.Parse(expression);
        return Evaluate(ast, context);
    }

    public static ExpressionValue Evaluate(ExprNode node, ExpressionEvaluationContext context)
    {
        ExpressionValue raw = EvaluateNode(node, context);

        if (context.ExpectedKind == ExpressionUnitKind.Length)
        {
            if (raw.Dimension == UnitDimension.Dimensionless)
            {
                double mm = UnitConverter.ToMillimeters(raw.CanonicalValue, context.DefaultLengthUnit);
                return new ExpressionValue(mm, UnitDimension.Length);
            }
            if (context.AllowExplicitAngle && raw.Dimension == UnitDimension.Angle)
            {
                return raw;
            }
            if (raw.Dimension != UnitDimension.Length)
            {
                throw new ExpressionEvaluationException(
                    $"Expression must evaluate to a Length or dimensionless number, got {raw.Dimension}.");
            }
            return raw;
        }

        if (context.ExpectedKind == ExpressionUnitKind.Angle)
        {
            if (raw.Dimension == UnitDimension.Dimensionless)
            {
                double rad = UnitConverter.DegreesToRadians(raw.CanonicalValue);
                return new ExpressionValue(rad, UnitDimension.Angle);
            }
            if (raw.Dimension != UnitDimension.Angle)
            {
                throw new ExpressionEvaluationException(
                    $"Expression must evaluate to an Angle or dimensionless number, got {raw.Dimension}.");
            }
            return raw;
        }

        return raw;
    }

    private static ExpressionValue EvaluateNode(ExprNode node, ExpressionEvaluationContext context) => node switch
    {
        NumberNode n => EvaluateNumber(n),
        IdentifierNode id => EvaluateIdentifier(id, context),
        UnaryNode u => EvaluateUnary(u, context),
        BinaryNode b => EvaluateBinary(b, context),
        CallNode c => EvaluateCall(c, context),
        _ => throw new ExpressionEvaluationException($"Unsupported AST node '{node.GetType().Name}'.")
    };

    private static ExpressionValue EvaluateNumber(NumberNode n)
    {
        if (n.UnitToken is null)
        {
            return new ExpressionValue(n.RawValue, UnitDimension.Dimensionless);
        }

        if (!UnitConverter.TryParseUnitToken(n.UnitToken, out UnitCategory category, out double mult))
        {
            throw new ExpressionEvaluationException($"Unknown unit token '{n.UnitToken}'.");
        }

        UnitDimension dim = category == UnitCategory.Length
            ? UnitDimension.Length
            : UnitDimension.Angle;
        return new ExpressionValue(n.RawValue * mult, dim);
    }

    private static ExpressionValue EvaluateIdentifier(IdentifierNode id, ExpressionEvaluationContext context)
    {
        if (BuiltInConstants.TryGetValue(id.Name, out ExpressionValue constant))
        {
            return constant;
        }

        if (context.Variables.TryGetValue(id.Name, out ExpressionValue val))
        {
            return val;
        }

        throw new ExpressionEvaluationException($"Unknown identifier '{id.Name}'.");
    }

    private static ExpressionValue EvaluateUnary(UnaryNode u, ExpressionEvaluationContext context)
    {
        ExpressionValue v = EvaluateNode(u.Operand, context);
        return u.Operator == UnaryOperator.Minus
            ? new ExpressionValue(-v.CanonicalValue, v.Dimension)
            : v;
    }

    private static ExpressionValue EvaluateBinary(BinaryNode b, ExpressionEvaluationContext context)
    {
        ExpressionValue left = EvaluateNode(b.Left, context);
        ExpressionValue right = EvaluateNode(b.Right, context);

        switch (b.Operator)
        {
            case BinaryOperator.Add:
            case BinaryOperator.Subtract:
            {
                var (alignedL, alignedR, dim) = AlignAddSubOperands(left, right, context.DefaultLengthUnit);
                double res = b.Operator == BinaryOperator.Add ? alignedL + alignedR : alignedL - alignedR;
                return new ExpressionValue(res, dim);
            }

            case BinaryOperator.Multiply:
            {
                var dim = new UnitDimension(
                    left.Dimension.LengthPower + right.Dimension.LengthPower,
                    left.Dimension.AnglePower + right.Dimension.AnglePower
                );
                return new ExpressionValue(left.CanonicalValue * right.CanonicalValue, dim);
            }

            case BinaryOperator.Divide:
            {
                if (Math.Abs(right.CanonicalValue) <= 1e-15)
                {
                    throw new ExpressionEvaluationException("Division by zero.");
                }
                var dim = new UnitDimension(
                    left.Dimension.LengthPower - right.Dimension.LengthPower,
                    left.Dimension.AnglePower - right.Dimension.AnglePower
                );
                return new ExpressionValue(left.CanonicalValue / right.CanonicalValue, dim);
            }

            case BinaryOperator.Power:
            {
                if (right.Dimension != UnitDimension.Dimensionless)
                {
                    throw new ExpressionEvaluationException("Exponent must be dimensionless.");
                }

                double result = Math.Pow(left.CanonicalValue, right.CanonicalValue);
                if (double.IsNaN(result) || double.IsInfinity(result))
                {
                    throw new ExpressionEvaluationException("Power operation produced a non-finite value.");
                }

                if (left.Dimension == UnitDimension.Dimensionless)
                {
                    return new ExpressionValue(result, UnitDimension.Dimensionless);
                }

                double newLenPow = left.Dimension.LengthPower * right.CanonicalValue;
                double newAngPow = left.Dimension.AnglePower * right.CanonicalValue;
                int lenInt = (int)Math.Round(newLenPow);
                int angInt = (int)Math.Round(newAngPow);
                if (Math.Abs(newLenPow - lenInt) > 1e-9 || Math.Abs(newAngPow - angInt) > 1e-9)
                {
                    throw new ExpressionEvaluationException("Fractional exponent on dimensional quantity produced non-integer unit power.");
                }

                return new ExpressionValue(result, new UnitDimension(lenInt, angInt));
            }

            default:
                throw new ExpressionEvaluationException($"Unsupported binary operator '{b.Operator}'.");
        }
    }

    private static (double Left, double Right, UnitDimension Dimension) AlignAddSubOperands(
        ExpressionValue left,
        ExpressionValue right,
        DisplayUnit defaultLengthUnit)
    {
        if (left.Dimension == right.Dimension)
        {
            return (left.CanonicalValue, right.CanonicalValue, left.Dimension);
        }

        if (left.Dimension == UnitDimension.Length && right.Dimension == UnitDimension.Dimensionless)
        {
            return (left.CanonicalValue, UnitConverter.ToMillimeters(right.CanonicalValue, defaultLengthUnit), UnitDimension.Length);
        }

        if (left.Dimension == UnitDimension.Dimensionless && right.Dimension == UnitDimension.Length)
        {
            return (UnitConverter.ToMillimeters(left.CanonicalValue, defaultLengthUnit), right.CanonicalValue, UnitDimension.Length);
        }

        if (left.Dimension == UnitDimension.Angle && right.Dimension == UnitDimension.Dimensionless)
        {
            return (left.CanonicalValue, UnitConverter.DegreesToRadians(right.CanonicalValue), UnitDimension.Angle);
        }

        if (left.Dimension == UnitDimension.Dimensionless && right.Dimension == UnitDimension.Angle)
        {
            return (UnitConverter.DegreesToRadians(left.CanonicalValue), right.CanonicalValue, UnitDimension.Angle);
        }

        throw new ExpressionEvaluationException(
            $"Incompatible units for addition/subtraction: {left.Dimension} and {right.Dimension}.");
    }

    private static ExpressionValue EvaluateCall(CallNode call, ExpressionEvaluationContext context)
    {
        var args = new ExpressionValue[call.Arguments.Count];
        for (int i = 0; i < call.Arguments.Count; i++)
        {
            args[i] = EvaluateNode(call.Arguments[i], context);
        }

        switch (call.FunctionName)
        {
            case "sin":
                RequireArgCount(call, 1);
                RequireAngleOrDimensionless(call.FunctionName, args[0]);
                return new ExpressionValue(Math.Sin(args[0].CanonicalValue), UnitDimension.Dimensionless);

            case "cos":
                RequireArgCount(call, 1);
                RequireAngleOrDimensionless(call.FunctionName, args[0]);
                return new ExpressionValue(Math.Cos(args[0].CanonicalValue), UnitDimension.Dimensionless);

            case "tan":
                RequireArgCount(call, 1);
                RequireAngleOrDimensionless(call.FunctionName, args[0]);
                return new ExpressionValue(Math.Tan(args[0].CanonicalValue), UnitDimension.Dimensionless);

            case "asin":
                RequireArgCount(call, 1);
                RequireDimensionless(call.FunctionName, args[0]);
                if (args[0].CanonicalValue < -1.0 || args[0].CanonicalValue > 1.0)
                    throw new ExpressionEvaluationException("asin argument must be in [-1, 1].");
                return new ExpressionValue(Math.Asin(args[0].CanonicalValue), UnitDimension.Angle);

            case "acos":
                RequireArgCount(call, 1);
                RequireDimensionless(call.FunctionName, args[0]);
                if (args[0].CanonicalValue < -1.0 || args[0].CanonicalValue > 1.0)
                    throw new ExpressionEvaluationException("acos argument must be in [-1, 1].");
                return new ExpressionValue(Math.Acos(args[0].CanonicalValue), UnitDimension.Angle);

            case "atan2":
            {
                RequireArgCount(call, 2);
                var (y, x, _) = AlignAddSubOperands(args[0], args[1], context.DefaultLengthUnit);
                return new ExpressionValue(Math.Atan2(y, x), UnitDimension.Angle);
            }

            case "sqrt":
            {
                RequireArgCount(call, 1);
                if (args[0].CanonicalValue < 0.0)
                    throw new ExpressionEvaluationException("sqrt argument cannot be negative.");
                if (args[0].Dimension.LengthPower % 2 != 0 || args[0].Dimension.AnglePower % 2 != 0)
                    throw new ExpressionEvaluationException("sqrt requires even unit powers.");
                var dim = new UnitDimension(args[0].Dimension.LengthPower / 2, args[0].Dimension.AnglePower / 2);
                return new ExpressionValue(Math.Sqrt(args[0].CanonicalValue), dim);
            }

            case "abs":
                RequireArgCount(call, 1);
                return new ExpressionValue(Math.Abs(args[0].CanonicalValue), args[0].Dimension);

            case "round":
                RequireArgCount(call, 1);
                return new ExpressionValue(Math.Round(args[0].CanonicalValue, MidpointRounding.AwayFromZero), args[0].Dimension);

            case "floor":
                RequireArgCount(call, 1);
                return new ExpressionValue(Math.Floor(args[0].CanonicalValue), args[0].Dimension);

            case "ceil":
                RequireArgCount(call, 1);
                return new ExpressionValue(Math.Ceiling(args[0].CanonicalValue), args[0].Dimension);

            case "min":
            {
                if (args.Length < 1)
                    throw new ExpressionEvaluationException("Function 'min' requires at least 1 argument.");
                ExpressionValue best = args[0];
                for (int i = 1; i < args.Length; i++)
                {
                    var (a, b, dim) = AlignAddSubOperands(best, args[i], context.DefaultLengthUnit);
                    best = new ExpressionValue(Math.Min(a, b), dim);
                }
                return best;
            }

            case "max":
            {
                if (args.Length < 1)
                    throw new ExpressionEvaluationException("Function 'max' requires at least 1 argument.");
                ExpressionValue best = args[0];
                for (int i = 1; i < args.Length; i++)
                {
                    var (a, b, dim) = AlignAddSubOperands(best, args[i], context.DefaultLengthUnit);
                    best = new ExpressionValue(Math.Max(a, b), dim);
                }
                return best;
            }

            default:
                throw new ExpressionEvaluationException($"Unknown function '{call.FunctionName}'.");
        }
    }

    private static void RequireArgCount(CallNode call, int expected)
    {
        if (call.Arguments.Count != expected)
        {
            throw new ExpressionEvaluationException(
                $"Function '{call.FunctionName}' expects {expected} argument(s), got {call.Arguments.Count}.");
        }
    }

    private static void RequireDimensionless(string fnName, ExpressionValue val)
    {
        if (val.Dimension != UnitDimension.Dimensionless)
        {
            throw new ExpressionEvaluationException($"Function '{fnName}' expects a dimensionless argument.");
        }
    }

    private static void RequireAngleOrDimensionless(string fnName, ExpressionValue val)
    {
        if (val.Dimension != UnitDimension.Angle && val.Dimension != UnitDimension.Dimensionless)
        {
            throw new ExpressionEvaluationException($"Function '{fnName}' expects an angle (radians) or dimensionless argument.");
        }
    }
}
