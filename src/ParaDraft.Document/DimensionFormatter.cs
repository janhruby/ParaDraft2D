using System.Globalization;
using ParaDraft.Core;
using ParaDraft.Solver;

namespace ParaDraft.Document;

/// <summary>
/// Formats dimensional constraints with unit overrides, precision, prefixes/suffixes, and tolerances (SPEC 8.1).
/// </summary>
public static class DimensionFormatter
{
    public static string Format(
        ConstraintDefinition constraint,
        CadDocument document,
        SolveResult? solveResult = null)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        ArgumentNullException.ThrowIfNull(document);

        double rawCanonical = !constraint.IsDriving &&
                               solveResult is not null &&
                               solveResult.DrivenDimensionValues.TryGetValue(constraint.Id, out double dv)
            ? dv
            : constraint.Value;

        DimensionFormatSettings fmt = constraint.Format;
        int decimals = Math.Clamp(fmt.DecimalPlaces, 0, 6);

        string valueText;
        if (constraint.Kind == ConstraintKind.Angle)
        {
            double deg = UnitConverter.RadiansToDegrees(rawCanonical);
            string num = FormatNumber(deg, decimals, fmt.SuppressTrailingZeros);
            valueText = ApplyTolerance(num, deg, fmt, decimals, 1.0, "°");
        }
        else
        {
            DisplayUnit unit = fmt.DisplayUnitOverride ?? document.DefaultUnit;
            double displayVal = UnitConverter.FromMillimeters(rawCanonical, unit);
            double factor = 1.0 / UnitConverter.GetMillimetersPerUnit(unit);
            string num = FormatNumber(displayVal, decimals, fmt.SuppressTrailingZeros);
            valueText = ApplyTolerance(num, displayVal, fmt, decimals, factor, string.Empty);
        }

        string core = $"{fmt.Prefix}{valueText}{fmt.Suffix}";
        if (fmt.ShowExpressionName && !string.IsNullOrWhiteSpace(constraint.Expression))
        {
            core = $"{constraint.Expression} = {core}";
        }

        return constraint.IsDriving ? core : $"({core})";
    }

    private static string ApplyTolerance(
        string formattedNominal,
        double nominalDisplay,
        DimensionFormatSettings fmt,
        int decimals,
        double mmToDisplayFactor,
        string unitSuffix)
    {
        switch (fmt.ToleranceMode)
        {
            case ToleranceMode.Symmetric:
            {
                double tol = Math.Abs(fmt.UpperToleranceMm) * mmToDisplayFactor;
                string tolStr = FormatNumber(tol, decimals, fmt.SuppressTrailingZeros);
                return $"{formattedNominal}{unitSuffix} ±{tolStr}{unitSuffix}";
            }

            case ToleranceMode.Deviation:
            {
                double up = fmt.UpperToleranceMm * mmToDisplayFactor;
                double low = Math.Abs(fmt.LowerToleranceMm) * mmToDisplayFactor;
                string upStr = FormatNumber(up, decimals, fmt.SuppressTrailingZeros);
                string lowStr = FormatNumber(low, decimals, fmt.SuppressTrailingZeros);
                return $"{formattedNominal}{unitSuffix} +{upStr} / -{lowStr}";
            }

            case ToleranceMode.Limits:
            {
                double minVal = nominalDisplay - Math.Abs(fmt.LowerToleranceMm) * mmToDisplayFactor;
                double maxVal = nominalDisplay + Math.Abs(fmt.UpperToleranceMm) * mmToDisplayFactor;
                string minStr = FormatNumber(minVal, decimals, fmt.SuppressTrailingZeros);
                string maxStr = FormatNumber(maxVal, decimals, fmt.SuppressTrailingZeros);
                return $"{minStr}{unitSuffix} – {maxStr}{unitSuffix}";
            }

            default:
                return $"{formattedNominal}{unitSuffix}";
        }
    }

    private static string FormatNumber(double value, int decimals, bool suppressTrailingZeros)
    {
        string str = value.ToString($"F{decimals}", CultureInfo.InvariantCulture);
        if (suppressTrailingZeros && decimals > 0 && str.Contains('.'))
        {
            str = str.TrimEnd('0').TrimEnd('.');
        }
        return str;
    }
}
