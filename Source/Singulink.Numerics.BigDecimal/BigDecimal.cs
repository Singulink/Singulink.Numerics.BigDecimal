using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <summary>
/// Represents an arbitrary precision decimal.
/// </summary>
/// <remarks>
/// <para>
/// This implementation of big decimal always stores values with the minimum precision possible to accurately represent the value in order to conserve memory
/// and maintain optimal performance of operations on values.</para>
/// <para>
/// All operations on <see cref="BigDecimal"/> values are exact except division in the case of a repeating decimal result. If the result of the division cannot
/// be exactly represented in decimal form then the largest of the dividend precision, divisor precision and the specified maximum extended precision determines
/// the precision of the result (which can have one more digit, see <see cref="Divide(BigDecimal, BigDecimal, int, RoundingMode)"/>). You can specify the
/// maximum extended precision to use for each division operation by calling the <see cref="Divide(BigDecimal, BigDecimal, int, RoundingMode)"/> method. The
/// <see cref="DivideExact(BigDecimal, BigDecimal)"/> and <see cref="TryDivideExact(BigDecimal, BigDecimal, out BigDecimal)"/> methods can be used for
/// division operations that are expected to return exact results, and the <see cref="DivideRounded(BigDecimal, BigDecimal, int, RoundingMode)"/> and <see
/// cref="DivideToPrecision(BigDecimal, BigDecimal, int, RoundingMode)"/> methods round the result once to a number of decimal places or significant digits.</para>
/// <para>
/// The standard division operator (<c>/</c>) first attempts to do an exact division and falls back to extended precision division using <see
/// cref="MaxExtendedDivisionPrecision"/> as the maximum extended precision parameter. It is recommended that you always use the division methods and specify
/// the maximum extended precision instead of depending on the default of the operator.</para>
/// <para>
/// Addition and subtraction are fully commutative and associative for all converted data types. Combined with its arbitrary precision, that makes <see
/// cref="BigDecimal"/> a great data type to store aggregate totals that can freely add and subtract values in any order without accruing inaccuracies over time
/// or overflowing.</para>
/// <para>
/// Operations that would have to materialize an integer with more than 646,456,974 digits (the most a <see cref="BigInteger"/> can hold on .NET 9 and
/// later), such as adding values whose exponents are about a billion apart, throw <see cref="OverflowException"/> on all runtimes. Formatting writes zeros
/// out without materializing them and throws <see cref="OverflowException"/> if the output would be longer than a string can be, such as all the digits of
/// 1E-2147483648.</para>
/// <para>
/// Conversions from floating-point types (<see cref="float"/>/<see cref="double"/>) default to <see cref="FloatConversion.Truncate"/> mode in order to match
/// the behavior of floating point to <see cref="decimal"/> conversions on .NET Framework and .NET 10 and earlier (.NET 11 changed those conversions, see
/// <see cref="FloatConversion.Truncate"/>), but there are several conversion modes available that are each suitable in different situations. You can use the <see cref="FromSingle(float, FloatConversion)"/> or <see cref="FromDouble(double, FloatConversion)"/> methods to specify a
/// different conversion mode.</para>
/// </remarks>
[DebuggerDisplay("{DebuggerDisplay,nq}")]
public readonly partial struct BigDecimal : IComparable<BigDecimal>, IEquatable<BigDecimal>, IComparable
{
    #region Static Contants/Fields/Properties

    // A max size of 1024 conveniently fits all the base2 double exponent ranges needed for the base5 cache to do fast double => BigDecimal conversions
    // and also happens to be a good limit for the base10 cache.

    // Num bytes needed to store a number with d digits = d * Log(10)/Log(2)/8 = d * 0.415
    // 1024 entries * 512 avg entry digits = max 524k digits in memory * 0.415 = ~220kb max memory usage if cache grows to max size

    // The number of digits of the largest BigInteger magnitude on .NET 9 and later (2^2147483584 - 1), where BigInteger holds at most 2147483584 bits
    // (BigInteger.MaxLength is 67108862 32-bit limbs, or 33554431 64-bit limbs on .NET 11). Operations that would have to materialize an integer with more
    // digits than this (i.e. a power of ten or an aligned mantissa for an exponent gap of billions) throw OverflowException up front on every runtime
    // instead of attempting a computation that cannot succeed there and that .NET Framework and .NET 8 (which allows far larger values) would attempt
    // with unbounded time and memory.
    private const int MaxIntegerDigits = 646456974;

    // How close (in log10 terms) to 10^MaxIntegerDigits a floating-point estimate of the size of a power may be before the power is rejected without an
    // exact decision, see IsPowerTooLarge.
    private const double PowDigitEstimateMargin = 1E-4;

    // How close (relative to the magnitude of the logs) the floating-point estimate of the decimal exponent of a quotient may be to an integer before it is
    // decided exactly, see GetPrecisionDivisionShift.
    private const double QuotientExponentEstimateMargin = 1E-10;

    private static readonly BigIntegerPowCache BigIntegerPow10 = BigIntegerPowCache.GetCache(10);
    private static readonly BigIntegerPowCache BigIntegerPow5 = BigIntegerPowCache.GetCache(5);

    // 10^0 to 10^19, all the powers of ten that fit in a ulong.
    private static readonly ulong[] UInt64PowersOfTen = [
        1, 10, 100, 1000, 10000, 100000, 1000000, 10000000, 100000000, 1000000000, 10000000000, 100000000000, 1000000000000, 10000000000000,
        100000000000000, 1000000000000000, 10000000000000000, 100000000000000000, 1000000000000000000, 10000000000000000000,
    ];

    /// <summary>
    /// Gets the maximum extended precision used by the division operator if the result is not exact (i.e. has repeating decimals). If the dividend or
    /// divisor precision is greater then that value is used instead. The current value is 50 but is subject to change.
    /// </summary>
    /// <remarks>
    /// <para>For better control over the result of each division operation see the <see cref="Divide(BigDecimal, BigDecimal, int, RoundingMode)"/>,
    /// <see cref="DivideExact(BigDecimal, BigDecimal)"/> and <see cref="TryDivideExact(BigDecimal, BigDecimal, out BigDecimal)"/> methods.</para>
    /// </remarks>
    public static int MaxExtendedDivisionPrecision => 50;

    /// <summary>
    /// Gets a value representing zero (0).
    /// </summary>
    public static BigDecimal Zero => default;

    /// <summary>
    /// Gets a value representing one (1).
    /// </summary>
    public static BigDecimal One => new BigDecimal(BigInteger.One, 0, 1);

    /// <summary>
    /// Gets a value representing negative one (-1).
    /// </summary>
    public static BigDecimal MinusOne => new BigDecimal(BigInteger.MinusOne, 0, 1);

    #endregion

    private readonly BigInteger _mantissa;
    private readonly int _exponent;
    private readonly int _precision;

    /// <summary>
    /// Initializes a new instance of the <see cref="BigDecimal"/> struct.
    /// </summary>
    public BigDecimal(BigInteger mantissa, int exponent)
    {
        if (mantissa.IsZero)
        {
            this = default;
            return;
        }

        var (precision, trailingZeros) = mantissa.CountDigitsAndTrailingZeros();

        // The parameter is not assigned so that the JIT can pass it on without copying it first.
        if (trailingZeros > 0)
        {
            // The trailing zeros are part of the mantissa, so this power of ten is smaller than it.
            _mantissa = mantissa / BigIntegerPow10.Get(trailingZeros);
            _exponent = ToExponent((long)exponent + trailingZeros);
            _precision = precision - trailingZeros;
        }
        else
        {
            _mantissa = mantissa;
            _exponent = exponent;
            _precision = precision;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BigDecimal"/> struct. Trusted private constructor.
    /// </summary>
    private BigDecimal(BigInteger mantissa, int exponent, int precision)
    {
        _mantissa = mantissa;
        _exponent = exponent;
        _precision = precision;
    }

    /// <summary>
    /// Gets the number of digits that appear after the decimal point.
    /// </summary>
    public int DecimalPlaces => _exponent >= 0 ? 0 : -_exponent;

    /// <summary>
    /// Gets a value indicating whether the current value is 1.
    /// </summary>
    public bool IsOne => _mantissa.IsOne && _exponent is 0;

    /// <summary>
    /// Gets a value indicating whether the current value is a power of 10 (i.e. 0.1, 1, 10, 100, etc.).
    /// </summary>
    public bool IsPowerOfTen => _mantissa.IsOne;

    /// <summary>
    /// Gets a value indicating whether the current value is 0.
    /// </summary>
    public bool IsZero => _mantissa.IsZero;

    /// <summary>
    /// Gets the precision of this value, i.e. the total number of digits it contains (excluding any leading/trailing zeros). Zero values have a precision of 1.
    /// </summary>
    public int Precision => _precision is 0 ? 1 : _precision;

    /// <summary>
    /// Gets a number indicating the sign (negative, positive, or zero) of the current value.
    /// </summary>
    public int Sign => _mantissa.Sign;

    private bool IsPowerOfTenIgnoringSign => _precision is 1 && BigInteger.Abs(_mantissa).IsOne;

    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private string DebuggerDisplay => ToString("G100", CultureInfo.InvariantCulture);

    #region Equality and Comparison Methods

    /// <summary>
    /// Compares this to another <see cref="BigDecimal"/>.
    /// </summary>
    public int CompareTo(BigDecimal other)
    {
        if (_exponent == other._exponent)
            return _mantissa.CompareTo(other._mantissa);

        int sign = _mantissa.Sign;
        int otherSign = other._mantissa.Sign;

        if (sign != otherSign)
            return sign > otherSign ? 1 : -1;

        if (sign is 0)
            return 0;

        // With the same sign, the value with more integer digits has the greater magnitude. Comparing those first avoids aligning the mantissas across a
        // potentially enormous exponent difference. The counts are only trusted if they differ by at least two, so that the result is right even if a stored
        // precision is one digit off (the digit count of BigIntegerExtensions 2.4.1 can be one too high on .NET Framework for values just below a power of
        // ten).

        long integerDigitDifference = ((long)_precision + _exponent) - ((long)other._precision + other._exponent);

        if (integerDigitDifference is > 1 or < -1)
            return integerDigitDifference > 0 ? sign : -sign;

        // The exponent difference is at most the larger precision, so the power of ten is no larger than the larger mantissa.
        return _exponent > other._exponent
            ? (_mantissa * BigIntegerPow10.Get(_exponent - other._exponent)).CompareTo(other._mantissa)
            : _mantissa.CompareTo(other._mantissa * BigIntegerPow10.Get(other._exponent - _exponent));
    }

    /// <inheritdoc cref="IComparable.CompareTo(object?)"/>
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not a <see cref="BigDecimal"/>.</exception>
    int IComparable.CompareTo(object? obj)
    {
        // Like the BCL numeric types, any value is greater than null and values of other types (even other numeric types) are not comparable.
        return obj switch {
            null => 1,
            BigDecimal other => CompareTo(other),
            _ => Throw.ArgumentEx<int>("Object must be of type BigDecimal.", nameof(obj)),
        };
    }

    /// <summary>
    /// Indicates whether this value and the specified other value are equal.
    /// </summary>
    public bool Equals(BigDecimal other) => other._mantissa.Equals(_mantissa) && other._exponent == _exponent;

    /// <summary>
    /// Indicates whether this value and the specified object are equal.
    /// </summary>
    public override bool Equals(object? obj) => obj is BigDecimal bigDecimal && Equals(bigDecimal);

    /// <summary>
    /// Returns the hash code for this value.
    /// </summary>
    public override int GetHashCode() => HashCode.Combine(_mantissa, _exponent);

    #endregion

    /// <summary>
    /// Creates a normalized value (no trailing zeros in the mantissa) from a mantissa and an exponent. The exponent can be out of range before normalization
    /// (i.e. 10E-2147483649 is 1E-2147483648), and only the normalized exponent of a nonzero value must fit in an <see langword="int"/>.
    /// </summary>
    /// <exception cref="OverflowException">The value is nonzero and its normalized exponent is out of range.</exception>
    private static BigDecimal Create(BigInteger mantissa, long exponent)
    {
        // Almost every exponent is in range before normalization, which the constructor handles without long arithmetic.
        if (exponent is >= int.MinValue and <= int.MaxValue)
            return new BigDecimal(mantissa, unchecked((int)exponent));

        if (mantissa.IsZero)
            return Zero;

        var (precision, trailingZeros) = mantissa.CountDigitsAndTrailingZeros();

        if (trailingZeros > 0)
        {
            mantissa /= BigIntegerPow10.Get(trailingZeros);
            exponent += trailingZeros;
            precision -= trailingZeros;
        }

        return new BigDecimal(mantissa, ToExponent(exponent), precision);
    }

    /// <summary>
    /// Converts the exponent of a normalized nonzero value to an <see langword="int"/>, or throws <see cref="OverflowException"/> if the value cannot be
    /// represented because the exponent is out of range.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ToExponent(long exponent)
    {
        if (exponent is < int.MinValue or > int.MaxValue)
            ThrowExponentOutOfRange();

        return unchecked((int)exponent);
    }

    [DoesNotReturn]
    private static void ThrowExponentOutOfRange() => Throw.OverflowEx("The exponent of the result is out of range.");

    /// <summary>
    /// Gets 10^<paramref name="exponent"/>, or throws <see cref="OverflowException"/> if it has more than <see cref="MaxIntegerDigits"/> digits. Operations
    /// check the digit limit once for everything they materialize and then read powers of ten from <see cref="BigIntegerPow10"/> directly, so this is for
    /// callers that have not.
    /// </summary>
    private static BigInteger GetPowerOfTen(long exponent)
    {
        Debug.Assert(exponent >= 0, "exponent must not be negative");

        ThrowIfTooManyDigits(exponent + 1);
        return BigIntegerPow10.Get((int)exponent);
    }

    /// <summary>
    /// Throws <see cref="OverflowException"/> if an integer with the given number of digits would have to be materialized, see <see
    /// cref="MaxIntegerDigits"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ThrowIfTooManyDigits(long digits)
    {
        if (digits > MaxIntegerDigits)
            ThrowTooManyDigits();
    }

    [DoesNotReturn]
    private static void ThrowTooManyDigits() => Throw.OverflowEx($"The operation requires a value with more than {MaxIntegerDigits} digits.");

    /// <summary>
    /// Gets the number of places the mantissa of <paramref name="value"/> must be shifted to align it with the exponent of <paramref name="reference"/>, or
    /// throws <see cref="OverflowException"/> if the aligned mantissa would have more than <see cref="MaxIntegerDigits"/> digits.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetAlignmentShift(in BigDecimal value, in BigDecimal reference)
    {
        long shift = (long)value._exponent - reference._exponent;
        ThrowIfTooManyDigits(value._precision + shift);

        return unchecked((int)shift);
    }
}