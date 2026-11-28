using System;
using System.Collections.Generic;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// An independent specification of the conversion from <see cref="BigDecimal"/> to <see cref="decimal"/>, written from the behavior of the runtime's
/// <see cref="decimal.Parse(string)"/> (which the conversion matches, apart from .NET Framework misrounding long digit strings) with <see cref="BigInteger"/>
/// arithmetic only.
/// </summary>
/// <remarks>
/// <para>
/// The rule, observed on .NET 8 and .NET 11 (and on .NET Framework for digit strings it rounds correctly): digits are taken from the most significant one
/// for as long as the coefficient still fits in 96 bits and the scale stays at most 28, and the remaining digits are rounded half to even. If that rounding
/// carries the coefficient to 2^96, the result is 7922816251426433759354395034 (2^96 / 10, rounded) at one scale less, or an overflow at scale 0.
/// </para>
/// <para>
/// This is the nearest decimal value (ties to even) except in a narrow band: when |value| * 10^s is in [2^96 - 1/2, 2^96 + 3/2) for a scale s from 1 to
/// 28, the result is 7922816251426433759354395034 * 10^-(s - 1) although (2^96 - 1) * 10^-s is nearer, and for s = 0 the conversion overflows although
/// <see cref="decimal.MaxValue"/> is nearer. For example 7.92281625142643375935439503355 converts to 7.922816251426433759354395034 instead of
/// 7.9228162514264337593543950335.
/// </para>
/// <para>
/// The result has no trailing zeros in its coefficient unless the scale is zero, and a zero result is positive zero with scale 0, since the conversion
/// works from the normalized value. The runtime's parser keeps the trailing zeros and the negative sign of zero of its input instead.
/// </para>
/// </remarks>
internal static class DecimalOracle
{
    public const int MaxScale = 28;

    public static readonly BigInteger MaxCoefficient = (BigInteger.One << 96) - 1;

    private static readonly BigInteger CarryCoefficient = BigInteger.Parse("7922816251426433759354395034", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the result of converting m * 10^e to <see cref="decimal"/>, or <see langword="null"/> if the conversion overflows.
    /// </summary>
    public static decimal? Convert(BigInteger mantissa, int exponent)
    {
        if (mantissa.IsZero)
            return decimal.Zero;

        var magnitude = BigInteger.Abs(mantissa);

        // Take as many digits as fit: the largest scale (at most 28) for which the truncated coefficient fits in 96 bits.
        int scale = MaxScale;

        while (Truncate(magnitude, exponent, scale) > MaxCoefficient)
        {
            if (scale is 0)
                return null;

            scale--;
        }

        var coefficient = RoundHalfToEven(magnitude, exponent, scale);

        if (coefficient > MaxCoefficient)
        {
            if (scale is 0)
                return null;

            coefficient = CarryCoefficient;
            scale--;
        }

        // The conversion works from the normalized value, so the coefficient has no trailing zeros (other than those of an integer).
        while (scale > 0 && !coefficient.IsZero && (coefficient % 10).IsZero)
        {
            coefficient /= 10;
            scale--;
        }

        if (coefficient.IsZero)
            return decimal.Zero;

        return Create(coefficient, mantissa.Sign < 0, scale);
    }

    /// <summary>
    /// Gets a value indicating whether m * 10^e is in the band where the conversion does not give the nearest decimal value (see the remarks of <see
    /// cref="DecimalOracle"/>).
    /// </summary>
    public static bool IsInBand(BigInteger mantissa, int exponent)
    {
        // |m| * 10^(e + s) in [2^96 - 1/2, 2^96 + 3/2) is 2 * |m| * 10^(e + s) in [2^97 - 1, 2^97 + 3).
        var low = (ExactDecimal)((MaxCoefficient * 2) + 1);
        var high = low + 4;

        for (int scale = 0; scale <= MaxScale; scale++)
        {
            var twice = new ExactDecimal(BigInteger.Abs(mantissa) * 2, (long)exponent + scale);

            if (twice >= low && twice < high)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets every decimal value nearest to m * 10^e by brute force over all 29 scales (more than one for a tie), or an empty list if the magnitude is at least
    /// <see cref="decimal.MaxValue"/> + 1/2, where every conversion overflows.
    /// </summary>
    public static List<ExactDecimal> GetNearest(BigInteger mantissa, int exponent)
    {
        var value = new ExactDecimal(mantissa, exponent);
        var magnitude = BigInteger.Abs(mantissa);

        if (new ExactDecimal(magnitude * 2, exponent) >= (MaxCoefficient * 2) + 1)
            return [];

        var candidates = new List<ExactDecimal>();

        for (int scale = 0; scale <= MaxScale; scale++)
        {
            // The representable values around the value at this scale: floor and ceiling of |value| * 10^scale, clamped to the 96-bit range.
            var floor = Truncate(magnitude, exponent, scale);
            var ceiling = RoundUp(magnitude, exponent, scale);

            foreach (var coefficient in new[] { BigInteger.Min(floor, MaxCoefficient), BigInteger.Min(ceiling, MaxCoefficient) })
                candidates.Add(new ExactDecimal(mantissa.Sign < 0 ? -coefficient : coefficient, -scale));
        }

        var nearest = new List<ExactDecimal>();
        ExactDecimal? best = null;

        foreach (var candidate in candidates)
        {
            var distance = ExactDecimal.Abs(candidate - value);

            if (best is null || distance < best.Value)
            {
                best = distance;
                nearest.Clear();
            }

            if (distance == best.Value && !nearest.Contains(candidate))
                nearest.Add(candidate);
        }

        return nearest;
    }

    /// <summary>
    /// Asserts that two decimals have identical bits (coefficient, scale and sign), so the form of the result is checked along with its value.
    /// </summary>
    public static void AssertSameBits(decimal expected, decimal actual, string context)
    {
        if (!BitsEqual(expected, actual))
            Assert.Fail($"{context}: expected {Describe(expected)}, actual {Describe(actual)}");
    }

    public static bool BitsEqual(decimal x, decimal y)
    {
        int[] a = decimal.GetBits(x);
        int[] b = decimal.GetBits(y);
        return a[0] == b[0] && a[1] == b[1] && a[2] == b[2] && a[3] == b[3];
    }

    public static string Describe(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        var coefficient = (new BigInteger((uint)bits[2]) << 64) | (new BigInteger((uint)bits[1]) << 32) | (uint)bits[0];
        return $"{(bits[3] < 0 ? "-" : "+")}{coefficient} scale {(bits[3] >> 16) & 0xFF}";
    }

    public static decimal Create(BigInteger coefficient, bool negative, int scale)
    {
        int lo = unchecked((int)(uint)(coefficient & uint.MaxValue));
        int mid = unchecked((int)(uint)((coefficient >> 32) & uint.MaxValue));
        int hi = unchecked((int)(uint)(coefficient >> 64));
        return new decimal(lo, mid, hi, negative, (byte)scale);
    }

    /// <summary>
    /// Gets floor(magnitude * 10^(exponent + scale)) for a non-negative magnitude.
    /// </summary>
    private static BigInteger Truncate(BigInteger magnitude, int exponent, int scale)
    {
        long shift = (long)exponent + scale;
        return shift >= 0 ? magnitude * BigInteger.Pow(10, (int)shift) : BigInteger.Divide(magnitude, BigInteger.Pow(10, (int)-shift));
    }

    /// <summary>
    /// Gets ceiling(magnitude * 10^(exponent + scale)) for a non-negative magnitude.
    /// </summary>
    private static BigInteger RoundUp(BigInteger magnitude, int exponent, int scale)
    {
        long shift = (long)exponent + scale;

        if (shift >= 0)
            return magnitude * BigInteger.Pow(10, (int)shift);

        var quotient = BigInteger.DivRem(magnitude, BigInteger.Pow(10, (int)-shift), out var remainder);
        return remainder.IsZero ? quotient : quotient + 1;
    }

    private static BigInteger RoundHalfToEven(BigInteger magnitude, int exponent, int scale)
    {
        long shift = (long)exponent + scale;

        if (shift >= 0)
            return magnitude * BigInteger.Pow(10, (int)shift);

        var divisor = BigInteger.Pow(10, (int)-shift);
        var quotient = BigInteger.DivRem(magnitude, divisor, out var remainder);
        int half = (remainder * 2).CompareTo(divisor);

        return half > 0 || (half is 0 && !quotient.IsEven) ? quotient + 1 : quotient;
    }
}
