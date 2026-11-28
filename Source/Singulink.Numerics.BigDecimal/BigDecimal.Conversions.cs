using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <content>
/// Contains conversion operators and methods for <see cref="BigDecimal"/>.
/// </content>
partial struct BigDecimal
{
    private const string ToDecimalOrFloatFormat = "R";
    private const NumberStyles ToDecimalOrFloatStyle = NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign;

    private const string FromFloatFormat = "G";
    private const NumberStyles FromFloatStyle = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign;

    // The largest fixed-width integer value (UInt128.MaxValue) has 39 digits, so any value with more integer digits than that is out of range for every
    // fixed-width integer type. Conversions to those types substitute this sentinel (with the value's sign) instead of materializing the integer, for values
    // with at least two more integer digits so that a stored precision one digit off (see CompareTo) cannot substitute it for a value in range.
    private const int MaxFixedWidthIntegerDigits = 39;

    // The number of integer digits in decimal.MaxValue.
    private const int MaxDecimalIntegerDigits = 29;

    private static readonly BigInteger FixedWidthOverflowSentinel = BigInteger.Pow(10, MaxFixedWidthIntegerDigits);

    #region Conversions to BigDecimal

    /// <summary>
    /// Defines an implicit conversion from a <see cref="BigInteger"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(BigInteger value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="byte"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(byte value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="sbyte"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(sbyte value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="short"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(short value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="ushort"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(ushort value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="int"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(int value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="uint"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(uint value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="long"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(long value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="ulong"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(ulong value) => new BigDecimal(value, 0);

    /// <summary>
    /// Defines an implicit conversion from a <see cref="decimal"/> value to a <see cref="BigDecimal"/>.
    /// </summary>
    public static implicit operator BigDecimal(decimal value)
    {
        ref var decimalData = ref Unsafe.As<decimal, DecimalData>(ref value);

        var mantissa = (new BigInteger(decimalData.Hi) << 64) | decimalData.Lo;

        if (!decimalData.IsPositive)
            mantissa = -mantissa;

        return new BigDecimal(mantissa, -decimalData.Scale);
    }

    /// <summary>
    /// Defines an explicit conversion from a <see cref="float"/> value to a <see cref="BigDecimal"/> using the <see cref="FloatConversion.Truncate"/> mode.
    /// </summary>
    public static explicit operator BigDecimal(float value) => FromSingle(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="double"/> value to a <see cref="BigDecimal"/> using the <see cref="FloatConversion.Truncate"/> mode.
    /// </summary>
    public static explicit operator BigDecimal(double value) => FromDouble(value);

    #endregion

    #region Conversions from BigDecimal

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="BigInteger"/>.
    /// </summary>
    public static explicit operator BigInteger(BigDecimal value)
    {
        // Avoids building a power of ten (which can be enormous or fail for extreme exponents) when the result is known to be zero. The condition has a
        // margin of one digit so that it holds even if the stored precision is one digit too low (see CompareTo).
        if (GetIntegerDigitCount(value) < 0)
            return BigInteger.Zero;

        // The value has at least zero integer digits, so a negative exponent is at most the precision in magnitude.
        if (value._exponent < 0)
            return value._mantissa / BigIntegerPow10.Get(-value._exponent);

        return value._exponent is 0 ? value._mantissa : value._mantissa * BigIntegerPow10.Get(GetIntegerConversionScale(value));
    }

    /// <summary>
    /// Gets the number of places the mantissa is shifted to convert a value with a positive exponent to an integer, or throws <see
    /// cref="OverflowException"/> if the integer would have more than <see cref="MaxIntegerDigits"/> digits.
    /// </summary>
    private static int GetIntegerConversionScale(BigDecimal value)
    {
        Debug.Assert(value._exponent >= 0, "exponent must not be negative");

        ThrowIfTooManyDigits(GetIntegerDigitCount(value));
        return value._exponent;
    }

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="byte"/>.
    /// </summary>
    public static explicit operator byte(BigDecimal value) => (byte)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="sbyte"/>.
    /// </summary>
    public static explicit operator sbyte(BigDecimal value) => (sbyte)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="short"/>.
    /// </summary>
    public static explicit operator short(BigDecimal value) => (short)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="ushort"/>.
    /// </summary>
    public static explicit operator ushort(BigDecimal value) => (ushort)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="int"/>.
    /// </summary>
    public static explicit operator int(BigDecimal value) => (int)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="uint"/>.
    /// </summary>
    public static explicit operator uint(BigDecimal value) => (uint)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="long"/>.
    /// </summary>
    public static explicit operator long(BigDecimal value) => (long)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="ulong"/>.
    /// </summary>
    public static explicit operator ulong(BigDecimal value) => (ulong)GetFixedWidthIntegerPart(value);

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="float"/>.
    /// </summary>
    public static explicit operator float(BigDecimal value)
    {
        return float.Parse(value.ToString(ToDecimalOrFloatFormat), ToDecimalOrFloatStyle, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="double"/>.
    /// </summary>
    public static explicit operator double(BigDecimal value)
    {
        return double.Parse(value.ToString(ToDecimalOrFloatFormat), ToDecimalOrFloatStyle, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="decimal"/>.
    /// </summary>
    public static explicit operator decimal(BigDecimal value)
    {
        return decimal.Parse(value.ToString(ToDecimalOrFloatFormat), ToDecimalOrFloatStyle, CultureInfo.InvariantCulture);
    }

    #endregion

    #region Conversion Methods

    /// <summary>
    /// Gets a <see cref="BigDecimal"/> representation of a <see cref="float"/> value.
    /// </summary>
    public static BigDecimal FromSingle(float value, FloatConversion conversionMode = FloatConversion.Truncate)
    {
        return conversionMode switch {
            FloatConversion.Roundtrip => FromFloat(value, 9),
            FloatConversion.Truncate => FromFloat(value, 7),
            FloatConversion.Exact => FromFloat(value, 0),
            FloatConversion.ParseString => Parse(value.ToString(FromFloatFormat, CultureInfo.InvariantCulture).AsSpan(), FromFloatStyle, CultureInfo.InvariantCulture),
            _ => Throw.ArgumentOutOfRangeEx<BigDecimal>(nameof(conversionMode)),
        };
    }

    /// <summary>
    /// Gets a <see cref="BigDecimal"/> representation of a <see cref="double"/> value.
    /// </summary>
    public static BigDecimal FromDouble(double value, FloatConversion conversionMode = FloatConversion.Truncate)
    {
        return conversionMode switch {
            FloatConversion.Roundtrip => FromFloat(value, 17),
            FloatConversion.Truncate => FromFloat(value, 15),
            FloatConversion.Exact => FromFloat(value, 0),
            FloatConversion.ParseString => Parse(value.ToString(FromFloatFormat, CultureInfo.InvariantCulture).AsSpan(), FromFloatStyle, CultureInfo.InvariantCulture),
            _ => Throw.ArgumentOutOfRangeEx<BigDecimal>(nameof(conversionMode)),
        };
    }

    // Precision 3 is used for Half values by the generic math conversions.
    private static BigDecimal FromFloat(double value, int precision)
    {
        if (double.IsNaN(value))
            Throw.ArgumentOutOfRangeEx(nameof(value), "Floating point NaN values cannot be converted to BigDecimal.");

        if (double.IsNegativeInfinity(value) || double.IsPositiveInfinity(value))
            Throw.ArgumentOutOfRangeEx(nameof(value), "Floating point infinity values cannot be converted to BigDecimal.");

        Debug.Assert(precision is 0 or 3 or 7 or 9 or 15 or 17, "unexpected precision value");

        unchecked
        {
            // Based loosely on Jon Skeet's DoubleConverter:

            long bits = BitConverter.DoubleToInt64Bits(value);
            bool negative = bits < 0;
            int exponent = (int)((bits >> 52) & 0x7ffL);
            long mantissa = bits & 0xfffffffffffffL;

            // Subnormal numbers: exponent is effectively one higher, but there's no extra normalization bit in the mantissa Normal numbers.
            // Leave exponent as it is but add extra bit to the front of the mantissa
            if (exponent is 0)
                exponent++;
            else
                mantissa |= 1L << 52;

            if (mantissa is 0)
                return Zero;

            // Bias the exponent. It's actually biased by 1023, but we're treating the mantissa as m.0 rather than 0.m, so we need to subtract another 52
            // from it.
            exponent -= 1075;

            // Normalize

            while ((mantissa & 1) is 0)
            {
                // mantissa is even
                mantissa >>= 1;
                exponent++;
            }

            if (negative)
                mantissa = -mantissa;

            var resultMantissa = (BigInteger)mantissa;
            int resultExponent;
            bool trimTrailingZeros;

            if (exponent is 0)
            {
                resultExponent = 0;
                trimTrailingZeros = false;
            }
            else if (exponent < 0)
            {
                resultMantissa *= BigIntegerPow5.Get(-exponent);
                resultExponent = exponent;
                trimTrailingZeros = false;
            }
            else
            {
                // exponent > 0
                resultMantissa <<= exponent; // *= BigInteger.Pow(BigInt2, exponent);
                resultExponent = 0;
                trimTrailingZeros = true;
            }

            if (precision > 0)
            {
                int digits = resultMantissa.CountDigits();
                int extraDigits = digits - precision;

                if (extraDigits <= 0)
                {
                    // Integers with a positive binary exponent (e.g. 100) can have trailing zeros that must be removed so the value is normalized like
                    // every other BigDecimal (equality, hash codes and precision depend on it).
                    return trimTrailingZeros ? new BigDecimal(resultMantissa, resultExponent) : new BigDecimal(resultMantissa, resultExponent, digits);
                }

                resultMantissa = resultMantissa.Divide(GetPowerOfTen(extraDigits));
                resultExponent += extraDigits;
                trimTrailingZeros = true;
            }

            if (trimTrailingZeros)
                return new BigDecimal(resultMantissa, resultExponent);

            return new BigDecimal(resultMantissa, resultExponent, resultMantissa.CountDigits());
        }
    }

    /// <summary>
    /// Gets the number of digits before the decimal point, which is zero or negative if the magnitude of the value is less than 1. This is cheap since the
    /// precision is stored, and it uses <see langword="long"/> arithmetic because the sum can exceed the range of <see langword="int"/>.
    /// </summary>
    private static long GetIntegerDigitCount(BigDecimal value) => value._mantissa.IsZero ? 0 : (long)value._precision + value._exponent;

    /// <summary>
    /// Gets the integer part of the value (truncated toward zero) for a conversion to a fixed-width integer type, or a sentinel with the same sign that is
    /// out of range for every fixed-width integer type if the value has too many integer digits, so that the conversion throws or saturates promptly
    /// instead of building a potentially enormous integer first.
    /// </summary>
    private static BigInteger GetFixedWidthIntegerPart(BigDecimal value)
    {
        if (GetIntegerDigitCount(value) > MaxFixedWidthIntegerDigits + 1)
            return value._mantissa.Sign < 0 ? -FixedWidthOverflowSentinel : FixedWidthOverflowSentinel;

        return (BigInteger)value;
    }

    #endregion
}