namespace ParaDraft.Core;

public enum DisplayUnit
{
    Millimeters,
    Centimeters,
    Meters,
    Inches,
    Feet
}

public enum UnitCategory
{
    Length,
    Angle
}

/// <summary>
/// Converts between supported display/input units and canonical world units (mm, rad).
/// </summary>
public static class UnitConverter
{
    public const double MmPerMillimeter = 1.0;
    public const double MmPerCentimeter = 10.0;
    public const double MmPerMeter = 1000.0;
    public const double MmPerInch = 25.4;
    public const double MmPerFoot = 304.8;
    public const double RadPerDegree = Math.PI / 180.0;
    public const double RadPerRadian = 1.0;

    public static double GetMillimetersPerUnit(DisplayUnit unit) => unit switch
    {
        DisplayUnit.Millimeters => MmPerMillimeter,
        DisplayUnit.Centimeters => MmPerCentimeter,
        DisplayUnit.Meters => MmPerMeter,
        DisplayUnit.Inches => MmPerInch,
        DisplayUnit.Feet => MmPerFoot,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null)
    };

    public static string GetUnitSymbol(DisplayUnit unit) => unit switch
    {
        DisplayUnit.Millimeters => "mm",
        DisplayUnit.Centimeters => "cm",
        DisplayUnit.Meters => "m",
        DisplayUnit.Inches => "in",
        DisplayUnit.Feet => "ft",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null)
    };

    public static bool TryParseUnitToken(string token, out UnitCategory category, out double multiplierToCanonical)
    {
        switch (token)
        {
            case "mm":
                category = UnitCategory.Length;
                multiplierToCanonical = MmPerMillimeter;
                return true;
            case "cm":
                category = UnitCategory.Length;
                multiplierToCanonical = MmPerCentimeter;
                return true;
            case "m":
                category = UnitCategory.Length;
                multiplierToCanonical = MmPerMeter;
                return true;
            case "in":
                category = UnitCategory.Length;
                multiplierToCanonical = MmPerInch;
                return true;
            case "ft":
                category = UnitCategory.Length;
                multiplierToCanonical = MmPerFoot;
                return true;
            case "deg":
                category = UnitCategory.Angle;
                multiplierToCanonical = RadPerDegree;
                return true;
            case "rad":
                category = UnitCategory.Angle;
                multiplierToCanonical = RadPerRadian;
                return true;
            default:
                category = default;
                multiplierToCanonical = 0.0;
                return false;
        }
    }

    public static double ToMillimeters(double value, DisplayUnit unit) =>
        value * GetMillimetersPerUnit(unit);

    public static double FromMillimeters(double millimeters, DisplayUnit unit) =>
        millimeters / GetMillimetersPerUnit(unit);

    public static double DegreesToRadians(double degrees) => degrees * RadPerDegree;

    public static double RadiansToDegrees(double radians) => radians / RadPerDegree;

    /// <summary>
    /// Wraps an angle in radians into (-pi, pi].
    /// </summary>
    public static double WrapAngleMinusPiToPi(double radians)
    {
        double wrapped = (radians + Math.PI) % (2.0 * Math.PI);
        if (wrapped <= 0.0)
        {
            wrapped += 2.0 * Math.PI;
        }
        return wrapped - Math.PI;
    }

    /// <summary>
    /// Normalizes an angle in radians into [0, 2*pi).
    /// </summary>
    public static double NormalizeAngleZeroToTwoPi(double radians)
    {
        const double twoPi = 2.0 * Math.PI;
        double result = radians % twoPi;
        if (result < 0.0)
        {
            result += twoPi;
        }
        if (result >= twoPi)
        {
            result -= twoPi;
        }
        return result;
    }
}
