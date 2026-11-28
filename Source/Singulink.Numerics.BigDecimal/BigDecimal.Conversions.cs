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
    private const string FromFloatFormat = "G";
    private const NumberStyles FromFloatStyle = NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign;

    // The largest fixed-width integer value (UInt128.MaxValue) has 39 digits, so any value with more integer digits than that is out of range for every
    // fixed-width integer type. Conversions to those types substitute this sentinel (with the value's sign) instead of materializing the integer, for values
    // with at least two more integer digits so that a stored precision one digit off (see CompareTo) cannot substitute it for a value in range.
    private const int MaxFixedWidthIntegerDigits = 39;

    // The number of integer digits in decimal.MaxValue.
    private const int MaxDecimalIntegerDigits = 29;

    // The maximum decimal scale (number of decimal places).
    private const int MaxDecimalScale = 28;

    // The message of the OverflowException that decimal.Parse throws.
    private const string DecimalOverflowMessage = "Value was either too large or too small for a Decimal.";

    private static readonly BigInteger FixedWidthOverflowSentinel = BigInteger.Pow(10, MaxFixedWidthIntegerDigits);

    // The largest decimal mantissa (96 bits).
    private static readonly BigInteger MaxDecimalMantissa = (BigInteger.One << 96) - 1;

    // The smallest 29 digit value, see RoundToDecimalPrecision.
    private static readonly BigInteger DecimalScaleCheckPower = BigInteger.Pow(10, MaxDecimalScale);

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
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="float"/>. The result is correctly rounded from the exact value
    /// (to the nearest representable value, ties to even), and values that are out of range produce an infinity with the sign of the value.
    /// </summary>
    public static explicit operator float(BigDecimal value)
    {
        uint bits = (uint)GetBinaryFloatBits(value, BinaryFloatFormat.Single);
        return Unsafe.As<uint, float>(ref bits);
    }

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="double"/>. The result is correctly rounded from the exact value
    /// (to the nearest representable value, ties to even), and values that are out of range produce an infinity with the sign of the value.
    /// </summary>
    public static explicit operator double(BigDecimal value) => BitConverter.Int64BitsToDouble(unchecked((long)GetBinaryFloatBits(value, BinaryFloatFormat.Double)));

    /// <summary>
    /// Defines an explicit conversion from a <see cref="BigDecimal"/> value to a <see cref="decimal"/>. Values that are not exactly representable are rounded
    /// half to even to the largest scale (at most 28) at which the rounded result fits, like <see cref="decimal.Parse(string)"/>. That is the nearest decimal
    /// value except for magnitudes from 2^96 - 1/2 to 2^96 + 3/2 units of some scale, which round to the next lower scale instead (e.g.
    /// 7.92281625142643375935439503355 converts to 7.922816251426433759354395034, not 7.9228162514264337593543950335). Values that are out of range throw an
    /// <see cref="OverflowException"/>.
    /// </summary>
    public static explicit operator decimal(BigDecimal value)
    {
        // Values that might not be exactly representable are rounded first. Values with up to 28 digits and decimal places are, and the precision condition
        // has a margin of one digit in case the stored precision is one digit too low (see CompareTo).
        if (value._exponent < -MaxDecimalScale || value._precision >= MaxDecimalScale)
            value = RoundToDecimalPrecision(value);

        return ToRepresentableDecimal(value);
    }

    /// <summary>
    /// Converts a value with at most 28 decimal places to the <see cref="decimal"/> with the same value and a scale of its number of decimal places, which is
    /// what <see cref="decimal.Parse(string)"/> produces from its "R" format output, or throws <see cref="OverflowException"/> if the magnitude does not fit
    /// in 96 bits. Unlike formatting, this does not depend on the stored precision.
    /// </summary>
    private static decimal ToRepresentableDecimal(BigDecimal value)
    {
        Debug.Assert(value._exponent >= -MaxDecimalScale, "the value should have at most 28 decimal places");

        var magnitude = BigInteger.Abs(value._mantissa);
        int scale = 0;

        if (value._exponent < 0)
        {
            scale = -value._exponent;
        }
        else if (value._exponent > 0)
        {
            // A nonzero value is at least 10^exponent, which is out of range for exponents above 28.
            if (value._exponent > MaxDecimalScale)
                Throw.OverflowEx(DecimalOverflowMessage);

            magnitude *= BigIntegerPow10.Get(value._exponent);
        }

        if (magnitude > MaxDecimalMantissa)
            Throw.OverflowEx(DecimalOverflowMessage);

        ulong low = (ulong)(magnitude & ulong.MaxValue);
        uint high = (uint)(magnitude >> 64);

        return new decimal(unchecked((int)low), unchecked((int)(low >> 32)), unchecked((int)high), value._mantissa.Sign < 0, (byte)scale);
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
            FloatConversion.ParseString => FromFloatString(value, value.ToString(FromFloatFormat, CultureInfo.InvariantCulture)),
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
            FloatConversion.ParseString => FromFloatString(value, value.ToString(FromFloatFormat, CultureInfo.InvariantCulture)),
            _ => Throw.ArgumentOutOfRangeEx<BigDecimal>(nameof(conversionMode)),
        };
    }

    /// <summary>
    /// Parses the string representation of a floating-point value, which must be the string representation of <paramref name="value"/>.
    /// </summary>
    private static BigDecimal FromFloatString(double value, string s)
    {
        // NaN and infinity strings do not parse, so they are checked first to throw the same exceptions as the other conversion modes.
        ThrowIfNotFinite(value);
        return Parse(s.AsSpan(), FromFloatStyle, CultureInfo.InvariantCulture);
    }

    private static void ThrowIfNotFinite(double value)
    {
        if (double.IsNaN(value))
            Throw.ArgumentOutOfRangeEx(nameof(value), "Floating point NaN values cannot be converted to BigDecimal.");

        if (double.IsNegativeInfinity(value) || double.IsPositiveInfinity(value))
            Throw.ArgumentOutOfRangeEx(nameof(value), "Floating point infinity values cannot be converted to BigDecimal.");
    }

    // Precision 3 is used for Half values by the generic math conversions.
    private static BigDecimal FromFloat(double value, int precision)
    {
        ThrowIfNotFinite(value);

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
    /// Rounds the value half to even to the largest scale (at most 28) at which the rounded mantissa fits in 96 bits, which is what decimal.Parse does on
    /// every runtime when it rounds correctly. Values with too many integer digits throw <see cref="OverflowException"/> or are rounded to an integer that is
    /// still out of range so that the conversion overflows.
    /// </summary>
    /// <remarks>
    /// The result is the nearest decimal value (ties to even) except in a narrow band: if the magnitude times 10^s is in [2^96 - 1/2, 2^96 + 3/2) for a scale
    /// s from 1 to 28, the mantissa rounded at scale s is at least 2^96, so the result is 7922816251426433759354395034 at scale s - 1 although 2^96 - 1 at
    /// scale s is nearer (i.e. 7.92281625142643375935439503355 gives 7.922816251426433759354395034, not 7.9228162514264337593543950335), and for s = 0 the
    /// conversion overflows although decimal.MaxValue is nearer.
    /// </remarks>
    private static BigDecimal RoundToDecimalPrecision(BigDecimal value)
    {
        long integerDigits = GetIntegerDigitCount(value);

        // Values with at least two more integer digits than decimal.MaxValue are out of range even if the stored precision is one digit off (see CompareTo).
        if (integerDigits > MaxDecimalIntegerDigits + 1)
            Throw.OverflowEx(DecimalOverflowMessage);

        // A 96-bit mantissa holds every 28 digit value and some 29 digit values, so try the scale for 29 digits first and use one less if it does not fit.
        // Every attempt rounds the original value so there is no double rounding.

        int scale = (int)Math.Min(MaxDecimalScale, MaxDecimalIntegerDigits - integerDigits);
        var rounded = Round(value, scale, RoundingMode.MidpointToEven);
        var scaledMagnitude = GetScaledMagnitude(rounded, scale);

        // With an exact digit count the scaled magnitude is at least 10^28 here, unless the scale is the maximum. If the stored precision is one digit too
        // high then the scale is one too low and the scaled magnitude is at most 10^28, so the next scale is tried as well. It never fits with an exact
        // digit count since its scaled magnitude is then at least 10^29.
        if (scale < MaxDecimalScale && scaledMagnitude <= DecimalScaleCheckPower)
        {
            var finer = Round(value, scale + 1, RoundingMode.MidpointToEven);
            return GetScaledMagnitude(finer, scale + 1) <= MaxDecimalMantissa ? finer : rounded;
        }

        // This takes one step with an exact digit count, and two if the stored precision is one digit too low and the scale is one too high. Values that
        // still do not fit at a scale of zero or less are out of range, which ToRepresentableDecimal reports.
        while (scale > 0 && scaledMagnitude > MaxDecimalMantissa)
        {
            scale--;
            rounded = Round(value, scale, RoundingMode.MidpointToEven);
            scaledMagnitude = GetScaledMagnitude(rounded, scale);
        }

        return rounded;

        static BigInteger GetScaledMagnitude(BigDecimal rounded, int scale) => BigInteger.Abs((BigInteger)ShiftDecimal(rounded, scale));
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

    /// <summary>
    /// Gets the bits of the IEEE 754 binary floating-point value nearest to the exact value (ties to even), with out of range magnitudes producing an
    /// infinity and magnitudes at or below half the smallest subnormal value producing a zero, both with the sign of the value.
    /// </summary>
    private static ulong GetBinaryFloatBits(BigDecimal value, BinaryFloatFormat format)
    {
        if (value._mantissa.IsZero)
            return 0;

        ulong signBit = value._mantissa.Sign < 0 ? 1UL << format.SignBitPosition : 0;

        // Values far outside the range of the format are decided by their number of integer digits alone, so huge exponents don't build huge integers. The
        // conditions have a margin of one digit so that they hold even if the stored precision is one digit off (see CompareTo).

        long integerDigits = GetIntegerDigitCount(value);

        if (integerDigits > format.InfinityIntegerDigits)
            return signBit | format.InfinityBits;

        if (integerDigits < format.ZeroIntegerDigits)
            return signBit;

        return signBit | GetBinaryFloatMagnitudeBits(BigInteger.Abs(value._mantissa), value._exponent, format);
    }

    private static ulong GetBinaryFloatMagnitudeBits(BigInteger mantissa, int exponent, BinaryFloatFormat format)
    {
        // value = mantissa * 10^exponent = numerator / denominator * 2^exponent, since 10^exponent = 5^exponent * 2^exponent. The callers bound the value's
        // magnitude, so the powers of five are bounded by the number of digits of the mantissa plus a constant.

        BigInteger numerator;
        BigInteger denominator;

        if (exponent >= 0)
        {
            numerator = mantissa * BigIntegerPow5.Get(exponent);
            denominator = BigInteger.One;
        }
        else
        {
            numerator = mantissa;
            denominator = BigIntegerPow5.Get(-exponent);
        }

        // numerator / denominator is in (2^(bitDifference - 1), 2^(bitDifference + 1)), so scaling it by 2^shift puts it in (2^p, 2^(p + 2)) and the integer
        // quotient has p + 1 or p + 2 bits: the p significand bits and at least one rounding bit. The remainder only matters for whether it is zero (sticky).

        int p = format.SignificandBits;
        long shift = p + 1 - (GetBitLength(numerator) - GetBitLength(denominator));

        BigInteger quotient;
        BigInteger remainder;

        if (shift >= 0)
            quotient = BigInteger.DivRem(numerator << (int)shift, denominator, out remainder);
        else
            quotient = BigInteger.DivRem(numerator, denominator << (int)-shift, out remainder);

        ulong q = (ulong)quotient;
        int quotientBits = (q >> (p + 1)) is 0 ? p + 1 : p + 2;
        Debug.Assert(q >> (p + 2) is 0 && q >> p is not 0, "unexpected quotient bit length");

        // The value is (q + remainder / divisor) * 2^unitExponent, and topExponent is the exponent of its most significant bit, i.e. floor(log2(value)).

        long unitExponent = exponent - shift;
        long topExponent = unitExponent + quotientBits - 1;

        if (topExponent > format.MaxExponent)
            return format.InfinityBits;

        // Subnormal values all share the quantum of the smallest normal exponent.

        long normalizedExponent = Math.Max(topExponent, format.MinExponent);
        long quantumExponent = normalizedExponent - (p - 1);
        long droppedBits = quantumExponent - unitExponent;

        Debug.Assert(droppedBits >= 1, "there should always be a rounding bit");

        // The value is below 2^(quantumExponent - 1), i.e. less than half of the smallest subnormal value.
        if (droppedBits > quotientBits)
            return 0;

        ulong significand = q >> (int)droppedBits;
        ulong half = 1UL << (int)(droppedBits - 1);
        ulong rest = q & ((half << 1) - 1);

        if (rest > half || (rest == half && (remainder.IsZero is false || (significand & 1) is not 0)))
            significand++;

        // The significand includes the implicit leading bit for normal values, which adds one to the biased exponent field (whose value is
        // normalizedExponent - MinExponent + 1). Subnormal significands have no leading bit and a zero exponent field. A carry out of the significand from
        // rounding up correctly moves to the next exponent (or from the largest subnormal to the smallest normal value, or from the largest finite value to
        // infinity).

        return ((ulong)(normalizedExponent - format.MinExponent) << (p - 1)) + significand;
    }

    /// <summary>
    /// Gets the number of bits of a positive value, excluding the sign bit.
    /// </summary>
    private static long GetBitLength(BigInteger value)
    {
#if NET
        return value.GetBitLength();
#else
        byte[] bytes = value.ToByteArray();
        int topIndex = bytes.Length - 1;
        int topBits = 0;

        for (int top = bytes[topIndex]; top is not 0; top >>= 1)
            topBits++;

        return (topIndex * 8L) + topBits;
#endif
    }

    #endregion

    /// <summary>
    /// Describes an IEEE 754 binary floating-point format for correctly rounded conversions from <see cref="BigDecimal"/>.
    /// </summary>
    private sealed class BinaryFloatFormat
    {
        // Integer digit count thresholds: a value with D integer digits is in [10^(D - 1), 10^D). Infinity: 10^(D - 1) >= 2^(MaxExponent + 1), which is
        // above the largest finite value plus half an ulp. Zero: 10^D <= 2^(MinExponent - SignificandBits), which is half of the smallest subnormal value.

        public static readonly BinaryFloatFormat Double = new(significandBits: 53, minExponent: -1022, maxExponent: 1023, infinityIntegerDigits: 310, zeroIntegerDigits: -324);

        public static readonly BinaryFloatFormat Single = new(significandBits: 24, minExponent: -126, maxExponent: 127, infinityIntegerDigits: 40, zeroIntegerDigits: -46);

        public static readonly BinaryFloatFormat Half = new(significandBits: 11, minExponent: -14, maxExponent: 15, infinityIntegerDigits: 6, zeroIntegerDigits: -8);

        private BinaryFloatFormat(int significandBits, int minExponent, int maxExponent, int infinityIntegerDigits, int zeroIntegerDigits)
        {
            SignificandBits = significandBits;
            MinExponent = minExponent;
            MaxExponent = maxExponent;
            InfinityIntegerDigits = infinityIntegerDigits;
            ZeroIntegerDigits = zeroIntegerDigits;

            // The exponent field is all ones for infinity, i.e. one above the field value of MaxExponent, which is MaxExponent - MinExponent + 1.
            InfinityBits = (ulong)(maxExponent - minExponent + 2) << (significandBits - 1);
            SignBitPosition = (significandBits - 1) + BitLength(maxExponent - minExponent + 2);
        }

        /// <summary>
        /// Gets the number of significand bits, including the implicit leading bit of normal values.
        /// </summary>
        public int SignificandBits { get; }

        /// <summary>
        /// Gets the exponent of the smallest normal values.
        /// </summary>
        public int MinExponent { get; }

        /// <summary>
        /// Gets the exponent of the largest finite values.
        /// </summary>
        public int MaxExponent { get; }

        /// <summary>
        /// Gets the number of integer digits at or above which values are always converted to an infinity.
        /// </summary>
        public int InfinityIntegerDigits { get; }

        /// <summary>
        /// Gets the number of integer digits at or below which values are always converted to a zero.
        /// </summary>
        public int ZeroIntegerDigits { get; }

        /// <summary>
        /// Gets the bits of positive infinity.
        /// </summary>
        public ulong InfinityBits { get; }

        /// <summary>
        /// Gets the position of the sign bit.
        /// </summary>
        public int SignBitPosition { get; }

        private static int BitLength(int value)
        {
            int bits = 0;

            for (; value is not 0; value >>= 1)
                bits++;

            return bits;
        }
    }
}