using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// An exact decimal value mantissa * 10^exponent with <see cref="BigInteger"/> arithmetic, so that tests can build inputs and compute expected values without
/// using any <see cref="BigDecimal"/> operator, comparison, parser or formatter. The exponent is a <see langword="long"/> and values are not normalized.
/// </summary>
internal readonly struct ExactDecimal : IComparable<ExactDecimal>, IEquatable<ExactDecimal>
{
    public ExactDecimal(BigInteger mantissa, long exponent)
    {
        Mantissa = mantissa;
        Exponent = exponent;
    }

    public static ExactDecimal Zero => default;

    public static ExactDecimal One => new(BigInteger.One, 0);

    public BigInteger Mantissa { get; }

    public long Exponent { get; }

    public int Sign => Mantissa.Sign;

    public bool IsZero => Mantissa.IsZero;

    /// <summary>
    /// Gets the number of digits before the decimal point, which is zero or negative for magnitudes below one (and zero for zero).
    /// </summary>
    public long IntegerDigits => Mantissa.IsZero ? 0 : Oracle.DigitCount(Mantissa) + Exponent;

    public static implicit operator ExactDecimal(BigInteger value) => new(value, 0);

    public static implicit operator ExactDecimal(int value) => new(value, 0);

    public static implicit operator ExactDecimal(long value) => new(value, 0);

    public static ExactDecimal operator -(ExactDecimal value) => new(-value.Mantissa, value.Exponent);

    public static ExactDecimal operator +(ExactDecimal left, ExactDecimal right)
    {
        long exponent = Math.Min(left.Exponent, right.Exponent);
        return new(Align(left, exponent) + Align(right, exponent), exponent);
    }

    public static ExactDecimal operator -(ExactDecimal left, ExactDecimal right) => left + -right;

    public static ExactDecimal operator *(ExactDecimal left, ExactDecimal right) => new(left.Mantissa * right.Mantissa, left.Exponent + right.Exponent);

    public static bool operator ==(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) is 0;

    public static bool operator !=(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) is not 0;

    public static bool operator <(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) < 0;

    public static bool operator >(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) > 0;

    public static bool operator <=(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ExactDecimal left, ExactDecimal right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Gets the exact value of a <see cref="BigDecimal"/> from its fields (see <see cref="Oracle.Decompose(BigDecimal)"/>).
    /// </summary>
    public static ExactDecimal Of(BigDecimal value)
    {
        var (mantissa, exponent) = Oracle.Decompose(value);
        return new(mantissa, exponent);
    }

    /// <summary>
    /// Parses an invariant culture number like "-1.25E-3" with <see cref="Oracle.ParseScientific(string)"/>.
    /// </summary>
    public static ExactDecimal Parse(string s)
    {
        var (mantissa, exponent) = Oracle.ParseScientific(s);
        return new(mantissa, exponent);
    }

    public static ExactDecimal Pow10(long exponent) => new(BigInteger.One, exponent);

    /// <summary>
    /// Gets 2^exponent exactly (2^-k = 5^k * 10^-k).
    /// </summary>
    public static ExactDecimal Pow2(int exponent) => exponent >= 0 ? new(BigInteger.Pow(2, exponent), 0) : new(BigInteger.Pow(5, -exponent), exponent);

    public static ExactDecimal Abs(ExactDecimal value) => new(BigInteger.Abs(value.Mantissa), value.Exponent);

    public static int Compare(ExactDecimal left, ExactDecimal right) => left.CompareTo(right);

    /// <summary>
    /// Gets the half of the sum of two values exactly.
    /// </summary>
    public static ExactDecimal Midpoint(ExactDecimal a, ExactDecimal b) => (a + b) * new ExactDecimal(5, -1);

    /// <summary>
    /// Compares exactly. Values with different integer digit counts are decided without aligning the mantissas, so huge exponent gaps are cheap.
    /// </summary>
    public int CompareTo(ExactDecimal other)
    {
        if (Sign != other.Sign)
            return Sign.CompareTo(other.Sign);

        if (Sign is 0)
            return 0;

        long digits = IntegerDigits;
        long otherDigits = other.IntegerDigits;

        if (digits != otherDigits)
            return digits > otherDigits ? Sign : -Sign;

        long exponent = Math.Min(Exponent, other.Exponent);
        return Align(this, exponent).CompareTo(Align(other, exponent));
    }

    public bool Equals(ExactDecimal other) => CompareTo(other) is 0;

    public override bool Equals(object? obj) => obj is ExactDecimal other && Equals(other);

    public override int GetHashCode()
    {
        var (mantissa, exponent) = Normalize();
        return mantissa.GetHashCode() ^ exponent.GetHashCode();
    }

    /// <summary>
    /// Gets the normalized mantissa and exponent (no trailing zeros, zero is 0E0).
    /// </summary>
    public (BigInteger Mantissa, long Exponent) Normalize()
    {
        if (Mantissa.IsZero)
            return (BigInteger.Zero, 0);

        var mantissa = Mantissa;
        long exponent = Exponent;

        while (true)
        {
            var quotient = BigInteger.DivRem(mantissa, 10, out var remainder);

            if (!remainder.IsZero)
                return (mantissa, exponent);

            mantissa = quotient;
            exponent++;
        }
    }

    /// <summary>
    /// Creates the <see cref="BigDecimal"/> with this value through the public constructor, whose normalization the oracles check separately.
    /// </summary>
    public BigDecimal ToBigDecimal()
    {
        var (mantissa, exponent) = Normalize();
        return new BigDecimal(mantissa, checked((int)exponent));
    }

    public override string ToString()
    {
        var (mantissa, exponent) = Normalize();
        string digits = mantissa.ToString(CultureInfo.InvariantCulture);
        return exponent is 0 ? digits : digits + "E" + exponent.ToString(CultureInfo.InvariantCulture);
    }

    private static BigInteger Align(ExactDecimal value, long exponent) => value.Mantissa * BigInteger.Pow(10, checked((int)(value.Exponent - exponent)));
}
