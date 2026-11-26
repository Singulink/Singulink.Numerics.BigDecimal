#if NET

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Minimal number type standing in for third-party number types that BigDecimal and BigInteger know nothing about. Its behavior is configured by
/// <typeparamref name="TKind"/> so one implementation covers integer, fixed-point, modulo 2 and "probe throws" types. Values are stored as a whole number
/// of units (value * <see cref="ITestNumberKind.Scale"/>), with integer parts limited to the <see cref="int"/> range.
/// </summary>
public readonly struct TestNumber<TKind> : INumberBase<TestNumber<TKind>>
    where TKind : ITestNumberKind
{
    [ThreadStatic]
    private static BigInteger? _lastBigIntegerConvertedFrom;

    private readonly long _units;

    public TestNumber(int value) : this((long)value * TKind.Scale, true)
    {
    }

    private TestNumber(long units, bool normalize)
    {
        _units = normalize && TKind.Modulus is not 0 ? ((units % TKind.Modulus) + TKind.Modulus) % TKind.Modulus : units;
    }

    public static TestNumber<TKind> One => new(1);

    public static TestNumber<TKind> Zero => new(0);

    public static int Radix => 10;

    public static TestNumber<TKind> AdditiveIdentity => Zero;

    public static TestNumber<TKind> MultiplicativeIdentity => One;

    /// <summary>
    /// Gets the integer part of the value.
    /// </summary>
    public long Value => _units / TKind.Scale;

    /// <summary>
    /// Gets the last <see cref="BigInteger"/> value (on the current thread) that this type was asked to convert from, so tests can check that the exact
    /// value arrived even though the result saturates to the <see cref="int"/> range.
    /// </summary>
    public static BigInteger? LastBigIntegerConvertedFrom => _lastBigIntegerConvertedFrom;

    public static TestNumber<TKind> operator +(TestNumber<TKind> value) => value;

    public static TestNumber<TKind> operator +(TestNumber<TKind> left, TestNumber<TKind> right) => FromUnits(left._units + right._units);

    public static TestNumber<TKind> operator -(TestNumber<TKind> value) => FromUnits(-value._units);

    public static TestNumber<TKind> operator -(TestNumber<TKind> left, TestNumber<TKind> right) => FromUnits(left._units - right._units);

    public static TestNumber<TKind> operator ++(TestNumber<TKind> value) => value + One;

    public static TestNumber<TKind> operator --(TestNumber<TKind> value) => value - One;

    public static TestNumber<TKind> operator *(TestNumber<TKind> left, TestNumber<TKind> right) => FromUnits(left._units * right._units / TKind.Scale);

    public static TestNumber<TKind> operator /(TestNumber<TKind> left, TestNumber<TKind> right)
    {
        if (TKind.ThrowingProbe)
            throw new NotImplementedException();

        // Modulo arithmetic types are not required to throw on division by zero; returning zero means BigDecimal's integer type probe must check for
        // one plus one being zero rather than rely on an exception.
        if (TKind.Modulus is not 0 && right._units is 0)
            return Zero;

        return FromUnits(left._units * TKind.Scale / right._units);
    }

    public static bool operator ==(TestNumber<TKind> left, TestNumber<TKind> right) => left._units == right._units;

    public static bool operator !=(TestNumber<TKind> left, TestNumber<TKind> right) => left._units != right._units;

    public static TestNumber<TKind> Abs(TestNumber<TKind> value) => FromUnits(Math.Abs(value._units));

    public static bool IsCanonical(TestNumber<TKind> value) => true;

    public static bool IsComplexNumber(TestNumber<TKind> value) => false;

    public static bool IsEvenInteger(TestNumber<TKind> value) => IsInteger(value) && long.IsEvenInteger(value._units / TKind.Scale);

    public static bool IsFinite(TestNumber<TKind> value) => true;

    public static bool IsImaginaryNumber(TestNumber<TKind> value) => false;

    public static bool IsInfinity(TestNumber<TKind> value) => false;

    public static bool IsInteger(TestNumber<TKind> value)
    {
        if (TKind.ThrowingProbe)
            throw new NotImplementedException();

        return value._units % TKind.Scale is 0;
    }

    public static bool IsNaN(TestNumber<TKind> value) => false;

    public static bool IsNegative(TestNumber<TKind> value) => value._units < 0;

    public static bool IsNegativeInfinity(TestNumber<TKind> value) => false;

    public static bool IsNormal(TestNumber<TKind> value) => value._units is not 0;

    public static bool IsOddInteger(TestNumber<TKind> value) => IsInteger(value) && long.IsOddInteger(value._units / TKind.Scale);

    public static bool IsPositive(TestNumber<TKind> value) => value._units >= 0;

    public static bool IsPositiveInfinity(TestNumber<TKind> value) => false;

    public static bool IsRealNumber(TestNumber<TKind> value) => true;

    public static bool IsSubnormal(TestNumber<TKind> value) => false;

    public static bool IsZero(TestNumber<TKind> value) => value._units is 0;

    public static TestNumber<TKind> MaxMagnitude(TestNumber<TKind> x, TestNumber<TKind> y) => Math.Abs(x._units) >= Math.Abs(y._units) ? x : y;

    public static TestNumber<TKind> MaxMagnitudeNumber(TestNumber<TKind> x, TestNumber<TKind> y) => MaxMagnitude(x, y);

    public static TestNumber<TKind> MinMagnitude(TestNumber<TKind> x, TestNumber<TKind> y) => Math.Abs(x._units) <= Math.Abs(y._units) ? x : y;

    public static TestNumber<TKind> MinMagnitudeNumber(TestNumber<TKind> x, TestNumber<TKind> y) => MinMagnitude(x, y);

    public static TestNumber<TKind> Parse(string s, IFormatProvider? provider) => FromDecimal(decimal.Parse(s, provider));

    public static TestNumber<TKind> Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => FromDecimal(decimal.Parse(s, provider));

    public static TestNumber<TKind> Parse(string s, NumberStyles style, IFormatProvider? provider) => FromDecimal(decimal.Parse(s, style, provider));

    public static TestNumber<TKind> Parse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider)
    {
        return FromDecimal(decimal.Parse(s, style, provider));
    }

    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out TestNumber<TKind> result)
    {
        return TryParse(s.AsSpan(), NumberStyles.Number, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out TestNumber<TKind> result)
    {
        return TryParse(s, NumberStyles.Number, provider, out result);
    }

    public static bool TryParse([NotNullWhen(true)] string? s, NumberStyles style, IFormatProvider? provider, out TestNumber<TKind> result)
    {
        return TryParse(s.AsSpan(), style, provider, out result);
    }

    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out TestNumber<TKind> result)
    {
        bool success = decimal.TryParse(s, style, provider, out decimal value);
        result = success ? FromDecimal(value) : default;
        return success;
    }

    public bool Equals(TestNumber<TKind> other) => _units == other._units;

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is TestNumber<TKind> other && Equals(other);

    public override int GetHashCode() => _units.GetHashCode();

    public override string ToString() => ToDecimal().ToString(CultureInfo.InvariantCulture);

    public string ToString(string? format, IFormatProvider? formatProvider) => ToDecimal().ToString(format, formatProvider);

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return ToDecimal().TryFormat(destination, out charsWritten, format, provider);
    }

    // Conversions only support BigInteger (for integral values) and, if configured, conversion to BigDecimal, so BigDecimal has to go through BigInteger
    // and this type's own conversion methods or use its own conversion to BigDecimal.

    static bool INumberBase<TestNumber<TKind>>.TryConvertFromChecked<TOther>(TOther value, out TestNumber<TKind> result)
    {
        return TryConvertFrom(value, x => checked((int)x), out result);
    }

    static bool INumberBase<TestNumber<TKind>>.TryConvertFromSaturating<TOther>(TOther value, out TestNumber<TKind> result)
    {
        return TryConvertFrom(value, int.CreateSaturating, out result);
    }

    static bool INumberBase<TestNumber<TKind>>.TryConvertFromTruncating<TOther>(TOther value, out TestNumber<TKind> result)
    {
        return TryConvertFrom(value, int.CreateTruncating, out result);
    }

    static bool INumberBase<TestNumber<TKind>>.TryConvertToChecked<TOther>(TestNumber<TKind> value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, out result);
    }

    static bool INumberBase<TestNumber<TKind>>.TryConvertToSaturating<TOther>(TestNumber<TKind> value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, out result);
    }

    static bool INumberBase<TestNumber<TKind>>.TryConvertToTruncating<TOther>(TestNumber<TKind> value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, out result);
    }

    private static TestNumber<TKind> FromUnits(long units) => new(units, true);

    private static TestNumber<TKind> FromDecimal(decimal value) => FromUnits((long)(value * TKind.Scale));

    private static bool TryConvertFrom<TOther>(TOther value, Func<BigInteger, int> fromBigInteger, out TestNumber<TKind> result)
    {
        if (value is BigInteger bigInteger)
        {
            _lastBigIntegerConvertedFrom = bigInteger;
            result = new(fromBigInteger(bigInteger + TKind.BigIntegerOffset));
            return true;
        }

        result = default;
        return false;
    }

    private static bool TryConvertTo<TOther>(TestNumber<TKind> value, [MaybeNullWhen(false)] out TOther result)
    {
        if (typeof(TOther) == typeof(BigInteger) && value._units % TKind.Scale is 0)
        {
            result = (TOther)(object)(new BigInteger(value._units / TKind.Scale) + TKind.BigIntegerOffset);
            return true;
        }

        if (TKind.ConvertsToBigDecimal && typeof(TOther) == typeof(BigDecimal))
        {
            result = (TOther)(object)((BigDecimal)value._units / TKind.Scale);
            return true;
        }

        result = default;
        return false;
    }

    private decimal ToDecimal() => (decimal)_units / TKind.Scale;
}

/// <summary>
/// Configures the behavior of <see cref="TestNumber{TKind}"/>.
/// </summary>
public interface ITestNumberKind
{
    /// <summary>
    /// Gets the number of units per 1, i.e. 1 for an integer type and e.g. 100 for a fixed-point type with two decimal places.
    /// </summary>
    static abstract int Scale { get; }

    /// <summary>
    /// Gets the modulus that values wrap around at, or 0 for normal arithmetic.
    /// </summary>
    static abstract int Modulus { get; }

    /// <summary>
    /// Gets a value indicating whether division and <c>IsInteger</c> throw <see cref="NotImplementedException"/>.
    /// </summary>
    static abstract bool ThrowingProbe { get; }

    /// <summary>
    /// Gets a value indicating whether the type implements its own conversion to (but not from) <see cref="BigDecimal"/>.
    /// </summary>
    static abstract bool ConvertsToBigDecimal { get; }

    /// <summary>
    /// Gets an offset that is added to values when converting to or from <see cref="BigInteger"/>, so tests can tell which conversion route was used.
    /// </summary>
    static virtual int BigIntegerOffset => 0;
}

/// <summary>
/// An integer type.
/// </summary>
public readonly struct IntegerKind : ITestNumberKind
{
    public static int Scale => 1;

    public static int Modulus => 0;

    public static bool ThrowingProbe => false;

    public static bool ConvertsToBigDecimal => false;
}

/// <summary>
/// A fixed-point type with two decimal places that can convert its integral values to <see cref="BigInteger"/>.
/// </summary>
public readonly struct FixedPointKind : ITestNumberKind
{
    public static int Scale => 100;

    public static int Modulus => 0;

    public static bool ThrowingProbe => false;

    public static bool ConvertsToBigDecimal => false;
}

/// <summary>
/// An integer type with modulo 2 arithmetic, i.e. one plus one is zero.
/// </summary>
public readonly struct Modulo2Kind : ITestNumberKind
{
    public static int Scale => 1;

    public static int Modulus => 2;

    public static bool ThrowingProbe => false;

    public static bool ConvertsToBigDecimal => false;
}

/// <summary>
/// An integer type that does not implement division or <c>IsInteger</c> but implements its own conversion to <see cref="BigDecimal"/>. Its conversions
/// to and from <see cref="BigInteger"/> are deliberately off by 1000 so a result that went through <see cref="BigInteger"/> is detectable.
/// </summary>
public readonly struct ThrowingProbeKind : ITestNumberKind
{
    public static int Scale => 1;

    public static int Modulus => 0;

    public static bool ThrowingProbe => true;

    public static bool ConvertsToBigDecimal => true;

    public static int BigIntegerOffset => 1000;
}

#endif