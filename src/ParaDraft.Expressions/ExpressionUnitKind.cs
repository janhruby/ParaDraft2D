namespace ParaDraft.Expressions;

public enum ExpressionUnitKind
{
    Dimensionless,
    Length,
    Angle
}

public readonly record struct UnitDimension(int LengthPower, int AnglePower)
{
    public static UnitDimension Dimensionless => new(0, 0);
    public static UnitDimension Length => new(1, 0);
    public static UnitDimension Angle => new(0, 1);

    public ExpressionUnitKind ToUnitKind()
    {
        if (LengthPower == 1 && AnglePower == 0) return ExpressionUnitKind.Length;
        if (LengthPower == 0 && AnglePower == 1) return ExpressionUnitKind.Angle;
        return ExpressionUnitKind.Dimensionless;
    }
}

public readonly record struct ExpressionValue(double CanonicalValue, UnitDimension Dimension)
{
    public ExpressionUnitKind Kind => Dimension.ToUnitKind();
}

public sealed class ExpressionParseException(string message, int position) : Exception(message)
{
    public int Position { get; } = position;
}

public sealed class ExpressionEvaluationException(string message) : Exception(message);
