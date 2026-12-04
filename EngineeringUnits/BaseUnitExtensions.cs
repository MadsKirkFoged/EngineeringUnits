using Fractions;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace EngineeringUnits;

public static class BaseUnitExtensions
{
    internal static DecimalSafe ConvertValueInto(this BaseUnit To, BaseUnit From)
    {
        Fraction Factor = From.Unit.ConvertionFactor(To.Unit);

        // Conversions are always exact
        if (To.NEWValue.IsDecimal && TryFactorTimesDecimal(Factor, To.NEWValue.Value, out decimal exact))
            return exact;

        return (DecimalSafe)(Factor * (Fraction)To.NEWValue);
    }

    // (decimal)(Factor * (Fraction)value) without the Fraction math - the very same decimal.
    // A factor of exactly 1 gives the value back with the same numerator and denominator, so only the form of the decimal changes.
    private static bool TryFactorTimesDecimal(Fraction Factor, decimal value, out decimal result)
    {
        if (Factor.IsExactlyOne())
        {
            result = DecimalSafe.Normalize(value);
            return true;
        }

        return ExactProduct.TryMultiply(Factor, value, out result);
    }

    // ((a2*x) + b2 - b1) / a1 between units with an offset, as Factor*x + Offset - worked out once per pair of units
    private static UnitSystem.OffsetConversion GetOffsetConversion(UnitSystem From, UnitSystem To)
    {
        UnitSystem.OffsetConversion? last = From.lastOffsetConversion;
        if (last is not null && ReferenceEquals(last.Target, To))
            return last;

        Fraction a1 = To.SumConstant();
        Fraction a2 = From.SumConstant();
        Fraction b1 = To.SumOfBConstants();
        Fraction b2 = From.SumOfBConstants();

        // Only normalized constants give a result in lowest terms - else NaN, which ExactProduct turns down
        bool normalized = a1.State == FractionState.IsNormalized && a2.State == FractionState.IsNormalized &&
                          b1.State == FractionState.IsNormalized && b2.State == FractionState.IsNormalized;

        var conversion = normalized
            ? new UnitSystem.OffsetConversion(To, a2 / a1, (b2 - b1) / a1)
            : new UnitSystem.OffsetConversion(To, Fraction.NaN, Fraction.NaN);

        From.lastOffsetConversion = conversion;
        return conversion;
    }

    public static DecimalSafe GetValueAs2(this BaseUnit From, UnitSystem To)
    {
        // A value beyond decimal in the same unit: nothing to convert
        if (!From.NEWValue.IsDecimal && ReferenceEquals(From.Unit, To))
            return From.NEWValue;

        // The very same unit, also with an offset ((a*x + b - b) / a == x): the Fraction math would only normalize the decimal
        if (ReferenceEquals(From.Unit, To) && To.SelfFactorIsOne())
            return DecimalSafe.Normalize(From.NEWValue.Value);

        if (From.NEWValue.IsNotAValue())
            return From.NEWValue;

        Fraction b1 = To.SumOfBConstants();
        Fraction b2 = From.Unit.SumOfBConstants();

        Fraction y2test2;

        if (b1.IsZero && b2.IsZero)
        {
            Fraction Factor = To.ConvertionFactor(From.Unit);

            if (From.NEWValue.IsDecimal && TryFactorTimesDecimal(Factor, From.NEWValue.Value, out decimal exact))
                return exact;

            y2test2 = Factor * (Fraction)From.NEWValue;
        }
        else
        {
            if (ExactProduct.IsAvailable && From.NEWValue.IsDecimal)
            {
                UnitSystem.OffsetConversion conversion = GetOffsetConversion(From.Unit, To);

                if (ExactProduct.TryMultiplyAdd(conversion.Factor, From.NEWValue.Value, conversion.Offset, out decimal exact))
                    return exact;
            }

            b1 = To.SumOfBConstants();
            b2 = From.Unit.SumOfBConstants();

            Fraction a2 = From.Unit.SumConstant();
            var x2 = (Fraction)From.NEWValue;

            Fraction a1 = To.SumConstant();

            y2test2 = ((a2*x2) + b2-b1)/a1;

        }

        return (DecimalSafe)y2test2;
    }

    public static Fraction GetValueAs(this BaseUnit From, UnitSystem To)
    {



        Fraction b1 = To.SumOfBConstants();
        Fraction b2 = From.Unit.SumOfBConstants();

        Fraction y2test2;

        if (b1.IsZero && b2.IsZero)
        {
            Fraction Factor = To.ConvertionFactor(From.Unit);
            if (From.testValue is null)
            {
                y2test2 = Factor * (Fraction)From.NEWValue;
            }
            else
            {
                y2test2 = Factor * (Fraction)From.testValue;
            }
        }
        else
        {

            b1 = To.SumOfBConstants();
            b2 = From.Unit.SumOfBConstants();

            Fraction a2 = From.Unit.SumConstant();
            Fraction x2;

            if (From.testValue is not null)
            {
                x2 = (Fraction)From.testValue;
            }
            else
            {
                x2 = (Fraction)From.NEWValue;
            }

            Fraction a1 = To.SumConstant();

            y2test2 = ((a2 * x2) + b2 - b1) / a1;

        }

        return y2test2;
    }

    // (DecimalSafe)GetValueAs(To) - the value the comparison operators compare with - with the same shortcuts as GetValueAs2.
    // A factor of exactly 1 gives the Fraction of a unit created from a Fraction back with the same numerator and denominator.
    // (Not NEWValue: it is the same number, but JSON can bring it back with another scale - 5.0 instead of 5.)
    // For a hand-made unit whose offset Fraction is not normalized, the Fraction formula would round its unreduced result
    // differently from NEWValue - here the value equals itself instead.
    internal static DecimalSafe GetValueAsDecimalSafe(this BaseUnit From, UnitSystem To)
    {
        if (ReferenceEquals(From.Unit, To) && To.SelfFactorIsOne())
        {
            if (From.testValue is null)
            {
                if (From.NEWValue.IsDecimal)
                    return DecimalSafe.Normalize(From.NEWValue.Value);
            }
            // A Fraction that is not normalized would come back reduced through an offset
            else if (From.testValue is Fraction exact && (exact.State == FractionState.IsNormalized || To.SumOfBConstants().IsZero))
                return new DecimalSafe(exact);
        }
        else if (To.SumOfBConstants().IsZero && From.Unit.SumOfBConstants().IsZero)
        {
            Fraction Factor = To.ConvertionFactor(From.Unit);

            if (From.testValue is null)
            {
                if (From.NEWValue.IsDecimal && TryFactorTimesDecimal(Factor, From.NEWValue.Value, out decimal exact))
                    return exact;
            }
            else if (From.testValue is Fraction fraction && Factor.IsExactlyOne())
                return new DecimalSafe(fraction);
        }
        else if (ExactProduct.IsAvailable && From.testValue is null && From.NEWValue.IsDecimal)
        {
            UnitSystem.OffsetConversion conversion = GetOffsetConversion(From.Unit, To);

            if (ExactProduct.TryMultiplyAdd(conversion.Factor, From.NEWValue.Value, conversion.Offset, out decimal exact))
                return exact;
        }

        return From.GetValueAs(To);
    }

    public static double GetValueAsDouble(this BaseUnit From, UnitSystem To) => (double)From.GetValueAs2(To);

    public static string DisplaySymbol(this BaseUnit From, string? format = null) => From.Unit.ReduceUnits().ToString(format, null);

    /// <summary>
    /// Converts the BaseUnit to SI units and returns a string representation.
    /// </summary>
    /// <param name="unit">The BaseUnit to convert to SI.</param>
    /// <returns>String representation of the value in SI units with SI unit symbol.</returns>
    public static string ToSIString(this BaseUnit unit)
    {
        return unit.ToSIString("g4");
    }

    /// <summary>
    /// Converts the BaseUnit to SI units and returns a string representation with the specified format.
    /// </summary>
    /// <param name="unit">The BaseUnit to convert to SI.</param>
    /// <param name="format">The format string for the value (e.g., "g4", "f2", "e3").</param>
    /// <returns>String representation of the value in SI units with SI unit symbol.</returns>
    public static string ToSIString(this BaseUnit unit, string format)
    {
        // Get the SI unit system for this unit
        var siUnitSystem = unit.Unit.GetSIUnitsystem();

        // Convert the value to SI
        DecimalSafe siValue = unit.GetValueAs(siUnitSystem);

        // Get the SI unit symbol
        var siSymbol = unit.GetStandardSymbol(siUnitSystem) ?? siUnitSystem.ToString();

        // Format the value
        var formattedValue = format[0] switch
        {
            'V' or 'v' => siValue.DisplaySignificantDigits(int.Parse(format.Remove(0, 1))),
            'S' or 's' => siValue.DisplaySignificantDigits(int.Parse(format.Remove(0, 1))),
            _ => siValue.ToString(format, System.Globalization.CultureInfo.InvariantCulture)
        };

        // Return formatted string with SI unit
        return $"{formattedValue} {siSymbol}".Trim();
    }

    internal static DecimalSafe GetBaseValue(this BaseUnit From)
    {
        if (From.Unit.IsSIUnit())
            return From.NEWValue;

        if (From.NEWValue.IsDecimal &&
            ExactProduct.TryMultiplyAdd(From.Unit.SumConstant(), From.NEWValue.Value, From.Unit.SumOfBConstants(), out decimal exact))
            return exact;

        return (DecimalSafe)((From.Unit.SumConstant() * (Fraction)From.NEWValue) + From.Unit.SumOfBConstants());
    }

    /// <summary>
    /// Converts the value of the <paramref name="From"/> BaseUnit to the specified <paramref name="UnitSystem"/>.
    /// </summary>
    /// <param name="From">The source BaseUnit.</param>
    /// <param name="b">The target UnitSystem.</param>
    /// <returns>The converted value as a double.</returns>
    public static double As(this BaseUnit From, UnitSystem b) => From.GetValueAsDouble(b);

    /// <summary>
    /// Converts the <paramref name="From"/> Unit to specified <paramref name="UnitSystem"/>.
    /// </summary>
    /// <param name="From">The source BaseUnit.</param>
    /// <param name="selectedUnit">The target UnitSystem.</param>
    /// <returns>The orginal unit converted into a new.</returns>
    [return: NotNullIfNotNull(nameof(From))]
    [return: DimensionOf(nameof(From))]
    public static UnknownUnit? ToUnit(this BaseUnit? From, UnitSystem selectedUnit)
    {
        if (From is null)
            return null;

        GuardAgainst.DifferentUnits(From, selectedUnit);

        return new UnknownUnit(From.GetValueAs(selectedUnit), selectedUnit);
    }

    /// <summary>
    /// Raises the <paramref name="a"/> BaseUnit to the power of <paramref name="toPower"/>.
    /// </summary>
    /// <param name="a">The source BaseUnit.</param>
    /// <param name="toPower">The power to raise the BaseUnit to.</param>
    /// <returns>The result of raising the BaseUnit to the specified power.</returns>
    [return: NotNullIfNotNull(nameof(a))]
    [return: DimensionOf(nameof(a), PowerParameter = nameof(toPower))]
    public static UnknownUnit? Pow(this BaseUnit? a, int toPower)
    {
        if (a is null)
            return null;

        return toPower switch
        {
            0 => new(1d, new UnitSystem()),
            1 => new(a),
            > 1 => a.Pow(toPower - 1) * a,
            < 0 => a.Pow(toPower + 1) / a
        };
    }

    /// <summary>
    /// Clamps the value of the <paramref name="Clamped"/> between the <paramref name="Lower"/> and <paramref name="Upper"/> limits.
    /// </summary>
    /// <param name="Clamped">The value to be clamped.</param>
    /// <param name="Lower">The lower limit BaseUnit.</param>
    /// <param name="Upper">The upper limit BaseUnit.</param>
    /// <returns>The clamped value between lower and upper limits.</returns>
    [return: NotNullIfNotNull(nameof(Clamped))]
    [return: DimensionOf(nameof(Clamped))]
    public static UnknownUnit? Clamp([SameDimension] this BaseUnit? Clamped, [SameDimension] BaseUnit? Lower, [SameDimension] BaseUnit? Upper)
    {
        if (Clamped is null)
            return null;

        if (Lower is null && Upper is null)
            return Clamped.ToUnknownUnit();

        GuardAgainst.DifferentUnitsButIgnoreNull(Clamped, Lower, Upper);

        if (Lower is null)
        {
            if (Clamped > Upper)
                return Upper.ToUnknownUnit();

            return Clamped.ToUnknownUnit();
        }

        if (Upper is null)
        {
            if (Clamped < Lower)
                return Lower.ToUnknownUnit();

            return Clamped.ToUnknownUnit();
        }

        if (Upper < Lower)
        {
            //TODO you need max to be larger then min
            return Clamped.ToUnknownUnit();
        }

        if (Clamped < Lower)
            return Lower.ToUnknownUnit();

        if (Clamped > Upper)
            return Upper.ToUnknownUnit();

        return Clamped.ToUnknownUnit();
    }

    [Obsolete($"This is changing name to: {nameof(Clamp)} to follow System.Math syntax")]
    [return: DimensionOf(nameof(a))]
    public static UnknownUnit? InRangeOf([SameDimension] this BaseUnit? a, [SameDimension] BaseUnit? Min, [SameDimension] BaseUnit? Max) => a.Clamp(Min, Max);

    /// <summary>
    /// Determines whether the specified Unit is equal to zero.
    /// </summary>
    /// <param name="a">The BaseUnit to check.</param>
    /// <returns>True if the BaseUnit is equal to zero; otherwise, false.</returns>
    public static bool IsZero(this BaseUnit? a)
    {
        if (a is null)
            return false;

        return a.GetBaseValue() == 0m;
    }

    /// <summary>
    /// Determines whether the specified Unit is not equal to zero.
    /// </summary>
    /// <param name="a">The BaseUnit to check.</param>
    /// <returns>True if the BaseUnit is not equal to zero; otherwise, false.</returns>
    public static bool IsNotZero(this BaseUnit? a)
    {
        if (a is null)
            return false;

        return !a.IsZero();
    }

    /// <summary>
    /// Determines whether the specified Unit is above zero.
    /// </summary>
    /// <param name="a">The BaseUnit to check.</param>
    /// <returns>True if the BaseUnit is above zero; otherwise, false.</returns>
    public static bool IsAboveZero(this BaseUnit? a)
    {
        if (a is null)
            return false;

        return a.GetBaseValue() > 0;
    }

    /// <summary>
    /// Determines whether the specified Unit is below zero.
    /// </summary>
    /// <param name="a">The BaseUnit to check.</param>
    /// <returns>True if the BaseUnit is below zero; otherwise, false.</returns>
    public static bool IsBelowZero(this BaseUnit? a)
    {
        if (a is null)
            return false;

        return a.GetBaseValue() < 0;
    }

    /// <summary>
    /// Determines whether the specified Unit is NaN.
    /// </summary>
    /// <param name="a">The BaseUnit to check.</param>
    /// <returns>True if the BaseUnit is NaN; otherwise, false.</returns>
    public static bool IsNaN(this BaseUnit? a)
    {
        if (a is null)
            return false;

        return a.NEWValue.IsNaN;
    }

    /// <summary>
    /// Finds the value in the list closest and above to the specified reference value. <br></br>
    /// <example>
    /// <br></br> Simple example: <br></br>
    ///[1,2,4,7].RoundUpToNearest(5) <br></br>
    ///--> returns 7; <br></br>
    /// </example>
    /// </summary> 
    /// <param name="list">The collection of BaseUnits.</param>
    /// <param name="valueToBeRoundedUp">The reference value.</param>
    [return: DimensionOf(nameof(valueToBeRoundedUp))]
    public static UnknownUnit? RoundUpToNearest([SameDimension] this IEnumerable<BaseUnit?> list, [SameDimension] BaseUnit? valueToBeRoundedUp)
    {
        if (valueToBeRoundedUp is null)
            return null;

        if (list.Any() is false)
            return null;

        if (list.Any(x => x is null))
            return null;

        if (valueToBeRoundedUp > list.Max())
            return list.Max().ToUnknownUnit();

        return list.Where(x => x >= valueToBeRoundedUp)
                         .OrderBy(x => x)
                         .First()
                         .ToUnknownUnit();
    }

    /// <summary>
    /// Finds the value in the list closest and below to the specified reference value. <br></br>
    /// <example>
    /// <br></br> Simple example: <br></br>
    ///[1,2,4,7].RoundDownToNearest(5) <br></br>
    ///--> returns 4; <br></br>
    /// </example>
    /// </summary> 
    /// <param name="list">The collection of BaseUnits.</param>
    /// <param name="valueToBeRoundedDown">The reference value.</param>
    [return: DimensionOf(nameof(valueToBeRoundedDown))]
    public static UnknownUnit? RoundDownToNearest([SameDimension] this IEnumerable<BaseUnit?> list, [SameDimension] BaseUnit? valueToBeRoundedDown)
    {
        if (valueToBeRoundedDown is null)
            return null;

        if (list.Any() is false)
            return null;

        if (list.Any(x => x is null))
            return null;

        if (valueToBeRoundedDown < list.Min())
            return list.Min().ToUnknownUnit();

        return list.Where(x => x <= valueToBeRoundedDown)
                         .OrderByDescending(x => x)
                         .First()
                         .ToUnknownUnit();
    }

    /// <summary>
    /// Finds the value in the list closest to the specified reference value. <br></br>
    /// <example>
    /// <br></br> Simple example: <br></br>
    ///[1,2,4,7].RoundToNearest(5) <br></br>
    ///--> returns 4; <br></br>
    /// </example>
    /// </summary> 
    /// <param name="list">The collection of BaseUnits.</param>
    /// <param name="valueToBeRounded">The reference value.</param>
    [return: DimensionOf(nameof(valueToBeRounded))]
    public static UnknownUnit? RoundToNearest([SameDimension] this IEnumerable<BaseUnit> list, [SameDimension] BaseUnit? valueToBeRounded)
    {
        if (valueToBeRounded is null)
            return null;

        if (list.Any() is false)
            return null;

        if (list.Any(x => x is null))
            return null;

        if (valueToBeRounded > list.Max())
            return list.Max().ToUnknownUnit();

        if (valueToBeRounded < list.Min())
            return list.Min().ToUnknownUnit();

        BaseUnit? test = list.OrderBy(x => (x - valueToBeRounded).Abs())
                             .First();

        return test.ToUnknownUnit();
    }

    [Obsolete("Name has changed to: LowerLimitAt")]
    [return: DimensionOf(nameof(unit))]
    public static UnknownUnit? Minimum([SameDimension] this BaseUnit? unit, [SameDimension] BaseUnit? minimum) => unit.LowerLimitAt(minimum);
    [Obsolete("Name has changed to: UpperLimitAt")]
    [return: DimensionOf(nameof(unit))]
    public static UnknownUnit? Maximum([SameDimension] this BaseUnit? unit, [SameDimension] BaseUnit? maximum) => unit.UpperLimitAt(maximum);

    /// <summary>
    /// Set a upper limit on a value/calculation.<br></br>
    /// <example>
    ///var l1 = Length.FromMeter(1); <br></br>
    ///var l2 = Length.FromMeter(1); <br></br>
    ///var l3 = (l1 + l2).UpperLimitAt(Length.FromMeter(1)); <br></br>
    ///Sets result to a maximum value of 1 meters
    /// </example>
    /// </summary>
    /// <param name="value">The source value or calculation result.</param>
    /// <param name="limit">The Upper limit to be applied.</param>
    /// <returns>The lesser of the source value or the specified limit. </returns>
    /// <exception cref="WrongUnitException">Thrown when the unit of value and limit are different</exception>
    [return: NotNullIfNotNull(nameof(unit))]
    [return: DimensionOf(nameof(unit))]
    public static UnknownUnit? UpperLimitAt([SameDimension] this BaseUnit? unit, [SameDimension] BaseUnit? limit)
    {
        if (unit is null || limit is null)
            return null;

        if (unit < limit)
            return unit.ToUnknownUnit();

        return limit.ToUnknownUnit();
    }

    /// <summary>
    /// Set a lower limit on a value/calculation.<br></br>
    /// <example>
    ///var l1 = Length.FromMeter(1); <br></br>
    ///var l2 = Length.FromMeter(1); <br></br>
    ///var l3 = (l1 + l2).LowerLimitAt(Length.FromMeter(5)); <br></br>
    ///Sets result to a minimum value of 5 meters
    /// </example>
    /// </summary>
    /// <param name="value">The source value or calculation result.</param>
    /// <param name="limit">The lower limit to be applied.</param>
    /// <returns>The greater of the source value or the specified limit. </returns>
    /// <exception cref="WrongUnitException">Thrown when the unit of value and limit are different</exception>

    [return: NotNullIfNotNull(nameof(value))]
    [return: DimensionOf(nameof(value))]
    public static UnknownUnit? LowerLimitAt([SameDimension] this BaseUnit? value, [SameDimension] BaseUnit? limit)
    {
        if (value is null || limit is null)
            return null;

        if (value > limit)
            return value.ToUnknownUnit();

        return limit.ToUnknownUnit();
    }

    /// <summary>
    /// Only use this if you are creating new extension functions!<br></br>
    /// Converting from BaseUnit => UnknownUnit
    /// </summary>
    [return: NotNullIfNotNull(nameof(unit))]
    [return: DimensionOf(nameof(unit))]
    public static UnknownUnit? ToUnknownUnit(this BaseUnit? unit)
    {
        if (unit is null)
            return null;

        return new(unit);
    }

    /// <summary>
    /// Checks if the Unit has a value.
    /// </summary>
    /// <param name="unit">The Unit to check.</param>
    /// <returns>True if the BaseUnit has a value; false if null, inf or NaN.</returns>
    public static bool HasValue([NotNullWhen(true)] this BaseUnit? unit)
    {
        if (unit is null)
            return false;

        return unit.NEWValue.HasValue();
    }

    /// <summary>
    /// Checks if the Unit has a value.
    /// </summary>
    /// <param name="unit">The Unit to check.</param>
    /// <returns>False if the BaseUnit has a value; True if null, inf or NaN.</returns>
    public static bool HasNoValue([NotNullWhen(false)] this BaseUnit? unit) => !unit.HasValue();


    [return: NotNullIfNotNull(nameof(unit))]
    [return: DimensionOf(nameof(unit))]
    public static UnknownUnit? ConvertToSI(this BaseUnit? unit)
    {
        if (unit is null)
            return null;

        if (unit.Unit.IsSIUnit())
            return unit.ToUnknownUnit();


        var unitsystem = unit.Unit.GetSIUnitsystem();
        var value = unit.GetBaseValue();


        return new(value, unitsystem);
    }

    /// <summary>
    /// Round a <paramref name="value"/> to the nearest <paramref name="roundVal"/>
    /// </summary>
    /// <param name="value">Value to round</param>
    /// <param name="roundVal"></param>
    [return: NotNullIfNotNull(nameof(value))]
    [return: DimensionOf(nameof(value))]
    public static UnknownUnit? RoundTo<T>([SameDimension] this T? value, [SameDimension] T? roundVal) where T : BaseUnit
    {
        if (value is null)
            return null;
        if (roundVal is null)
            return new(value);

        return Math.Round((double)(Ratio)(value / roundVal)) * roundVal;
    }

    /// <summary>
    /// Round a <paramref name="value"/> up to the nearest <paramref name="roundVal"/>
    /// </summary>
    /// <param name="value">Value to round</param>
    /// <param name="roundVal"></param>
    [return: NotNullIfNotNull(nameof(value))]
    [return: DimensionOf(nameof(value))]
    public static UnknownUnit? CeilingTo<T>([SameDimension] this T? value, [SameDimension] T? roundVal) where T : BaseUnit
    {
        if (value is null)
            return null;
        if (roundVal is null)
            return new(value);

        return Math.Ceiling((double)(Ratio)(value / roundVal)) * roundVal;
    }

    /// <summary>
    /// Round a <paramref name="value"/> down to the nearest <paramref name="roundVal"/>
    /// </summary>
    /// <param name="value">Value to round</param>
    /// <param name="roundVal"></param>
    [return: NotNullIfNotNull(nameof(value))]
    [return: DimensionOf(nameof(value))]
    public static UnknownUnit? FloorTo<T>([SameDimension] this T? value, [SameDimension] T? roundVal) where T : BaseUnit
    {
        if (value is null)
            return null;
        if (roundVal is null)
            return new(value);

        return Math.Floor((double)(Ratio)(value / roundVal)) * roundVal;
    }



    [return: DimensionOf(nameof(local))]
    public static BaseUnit TryCastToKnownUnit(this UnknownUnit local)
    {

        var Hit = local.IntelligentCast();

        if (Hit is null)
        {
            return local;
        }

        return Hit;
    }


}
