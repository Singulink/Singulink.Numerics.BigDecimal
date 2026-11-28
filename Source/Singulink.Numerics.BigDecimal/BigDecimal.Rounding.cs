using System.Numerics;
using Singulink.Enums;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <content>
/// Contains the rounding methods for the <see cref="BigDecimal"/> struct.
/// </content>
partial struct BigDecimal
{
    /// <summary>
    /// Discards any fractional digits, effectively rounding towards zero.
    /// </summary>
#pragma warning disable SA1315 // Parameter names should match inherited names: public API, a rename would break callers using named arguments
    public static BigDecimal Truncate(BigDecimal value)
    {
        if (value._exponent >= 0)
            return value;

        // All the digits are fractional so the magnitude is below 1. This also avoids building an enormous power of ten for tiny values. The condition has a
        // margin of one digit so that it holds even if the stored precision is one digit too low (see CompareTo).
        if (-(long)value._exponent > value._precision)
            return Zero;

        // Otherwise the power of ten has at most as many digits as the mantissa (and one more if the stored precision is one digit too low).
        return new BigDecimal(value._mantissa / BigIntegerPow10.Get(-value._exponent), 0);
    }
#pragma warning restore SA1315

    /// <summary>
    /// Truncates the number to the given precision by removing any extra least significant digits.
    /// </summary>
    public static BigDecimal TruncateToPrecision(BigDecimal value, int precision)
    {
        if (precision < 1)
            Throw.ArgumentOutOfRangeEx(nameof(precision));

        int extraDigits = value.Precision - precision;

        if (extraDigits <= 0)
            return value;

        return Create(value._mantissa / BigIntegerPow10.Get(extraDigits), (long)value._exponent + extraDigits);
    }

    /// <summary>
    /// Rounds down to the nearest integral value.
    /// </summary>
#pragma warning disable SA1315 // Parameter names should match inherited names: public API, a rename would break callers using named arguments
    public static BigDecimal Floor(BigDecimal value)
    {
        var result = Truncate(value);

        if (value._mantissa.Sign < 0 && value != result)
            result -= 1;

        return result;
    }
#pragma warning restore SA1315

    /// <summary>
    /// Rounds up to the nearest integral value.
    /// </summary>
#pragma warning disable SA1315 // Parameter names should match inherited names: public API, a rename would break callers using named arguments
    public static BigDecimal Ceiling(BigDecimal value)
    {
        var result = Truncate(value);

        if (value._mantissa.Sign > 0 && value != result)
            result += 1;

        return result;
    }
#pragma warning restore SA1315

    /// <summary>
    /// Rounds the value to the nearest integer using the given rounding mode.
    /// </summary>
    public static BigDecimal Round(BigDecimal value, RoundingMode mode = RoundingMode.MidpointToEven) => Round(value, 0, mode);

    /// <summary>
    /// Rounds the value to the specified number of decimal places using the given rounding mode.
    /// </summary>
    /// <remarks>
    /// <para>A negative number of decimal places indicates rounding to a whole number digit, i.e. <c>-1</c> for the nearest 10, <c>-2</c> for the nearest 100, etc.</para>
    /// </remarks>
    public static BigDecimal Round(BigDecimal value, int decimals, RoundingMode mode = RoundingMode.MidpointToEven)
    {
        mode.ThrowIfNotDefined(nameof(mode));

        long extraDigits = -(long)value._exponent - decimals;

        if (extraDigits <= 0)
            return value;

        BigInteger mantissa;

        if (extraDigits > value._precision + 1L)
        {
            // Every digit is dropped and the scaled value is below 1/10 in magnitude, so every rounding mode rounds it the same way it rounds 1/3 with the
            // same sign. This avoids building an enormous power of ten for tiny values or very negative decimals. One digit fewer would be enough, but the
            // condition has a margin of one digit in case the stored precision is one digit too low (see CompareTo).
            mantissa = new BigInteger(value._mantissa.Sign).Divide(3, mode);
        }
        else
        {
            mantissa = value._mantissa.Divide(BigIntegerPow10.Get((int)extraDigits), mode);
        }

        // The result exponent is only out of range if the rounded value is nonzero.
        return Create(mantissa, -(long)decimals);
    }

    /// <summary>
    /// Rounds the value to the specified precision using the given rounding mode.
    /// </summary>
    public static BigDecimal RoundToPrecision(BigDecimal value, int precision, RoundingMode mode = RoundingMode.MidpointToEven)
    {
        if (precision < 1)
            Throw.ArgumentOutOfRangeEx(nameof(precision));

        mode.ThrowIfNotDefined(nameof(mode));

        int extraDigits = value.Precision - precision;

        if (extraDigits <= 0)
            return value;

        return Create(value._mantissa.Divide(BigIntegerPow10.Get(extraDigits), mode), (long)value._exponent + extraDigits);
    }
}