using System;
using System.Collections.Generic;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// The properties of a generated pair of values that matter for branch boundaries in comparisons and the remainder operator. They are determined from the
/// normalized values that were produced, not from the generator branch that produced them, so <see cref="BoundaryPairGenerator.Counts"/> shows what a
/// campaign actually covered.
/// </summary>
[Flags]
internal enum PairCategory
{
    None = 0,

    /// <summary>Both values are nonzero and have the same number of integer digits (the comparison has to align the mantissas).</summary>
    EqualIntegerDigits = 1 << 0,

    /// <summary>The exponent gap is within 2 of the precision of one of the values.</summary>
    GapNearPrecision = 1 << 1,

    /// <summary>The right value is a power of ten (mantissa ±1), i.e. a divisor of ±1, ±10, ±0.1 and so on.</summary>
    PowerOfTenRight = 1 << 2,

    /// <summary>A raw mantissa had at least 5 trailing zeros before normalization.</summary>
    TrailingZeros = 1 << 3,

    /// <summary>A mantissa magnitude is within 2 of 2^31, 2^32, 2^63, 2^64 or 2^96.</summary>
    NearPowerOfTwo = 1 << 4,

    /// <summary>An exponent is within 64 of <see cref="int.MinValue"/>.</summary>
    ExponentNearMin = 1 << 5,

    /// <summary>An exponent is within 64 of <see cref="int.MaxValue"/>.</summary>
    ExponentNearMax = 1 << 6,

    /// <summary>The left value is an exact multiple of the right value.</summary>
    ExactMultiple = 1 << 7,

    /// <summary>Both values have the same magnitude.</summary>
    EqualMagnitude = 1 << 8,

    /// <summary>The magnitudes differ by one unit in the last place of the value with the smaller exponent.</summary>
    AdjacentMagnitude = 1 << 9,

    /// <summary>The exponent gap does not fit in an <see cref="int"/>.</summary>
    HugeGap = 1 << 10,

    /// <summary>The values have different signs.</summary>
    DifferentSigns = 1 << 11,

    /// <summary>One of the values is zero.</summary>
    Zero = 1 << 12,
}

/// <summary>
/// Generates pairs of values biased toward the branch boundaries of comparisons and the remainder operator, and counts the categories that it produced (see
/// <see cref="PairCategory"/>). Every value is normalized with an exponent in the <see cref="int"/> range so it can be constructed.
/// </summary>
internal sealed class BoundaryPairGenerator
{
    public static readonly PairCategory[] AllCategories = [
        PairCategory.EqualIntegerDigits,
        PairCategory.GapNearPrecision,
        PairCategory.PowerOfTenRight,
        PairCategory.TrailingZeros,
        PairCategory.NearPowerOfTwo,
        PairCategory.ExponentNearMin,
        PairCategory.ExponentNearMax,
        PairCategory.ExactMultiple,
        PairCategory.EqualMagnitude,
        PairCategory.AdjacentMagnitude,
        PairCategory.HugeGap,
        PairCategory.DifferentSigns,
        PairCategory.Zero,
    ];

    private static readonly int[] PowerOfTwoExponents = [31, 32, 63, 64, 96];

    private readonly Random _random;
    private readonly int _maxDigits;
    private readonly Dictionary<PairCategory, int> _counts = [];

    public BoundaryPairGenerator(int seed, int maxDigits)
    {
        _random = new Random(seed);
        _maxDigits = maxDigits;

        foreach (var category in AllCategories)
            _counts[category] = 0;
    }

    public Random Random => _random;

    /// <summary>
    /// Gets the number of generated pairs in each category.
    /// </summary>
    public IReadOnlyDictionary<PairCategory, int> Counts => _counts;

    public int Pairs { get; private set; }

    /// <summary>
    /// Generates the next pair along with its categories, as the values constructed from raw mantissas and exponents (which can have trailing zeros) and as
    /// their normalized mantissas and exponents for the oracles.
    /// </summary>
    public (BigDecimal Left, BigDecimal Right, BigInteger M1, int E1, BigInteger M2, int E2, PairCategory Categories) Next(bool allowZeroRight = true)
    {
        var (m1, e1) = NextValue();
        BigInteger m2;
        long e2;

        switch (_random.Next(12))
        {
            case 0:
                // Same number of integer digits.
                m2 = NextMantissa();
                e2 = IntegerDigits(m1, e1) - Oracle.DigitCount(m2);
                break;
            case 1:
                // Exponent gap equal to the precision of one value, plus or minus 2.
                m2 = NextMantissa();
                int precision = Oracle.DigitCount(_random.Next(2) is 0 ? m1 : m2);
                e2 = (long)e1 + ((_random.Next(2) is 0 ? 1 : -1) * (precision + _random.Next(-2, 3)));
                break;
            case 2:
                // Powers of ten, including ±1.
                m2 = _random.Next(2) is 0 ? BigInteger.One : BigInteger.MinusOne;
                e2 = _random.Next(3) is 0 ? 0 : (long)e1 + _random.Next(-40, 41);
                break;
            case 3:
                // Exact multiples (as a dividend) of a random divisor.
                (m2, e2) = NextValue();

                if (m2.IsZero)
                    m2 = 7;

                m1 = m2 * NextMantissa(20) * Oracle.Pow10(_random.Next(0, 4));
                e1 = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue - 100, e2 + _random.Next(0, 3)));
                break;
            case 4:
                // Same or adjacent magnitudes.
                m2 = _random.Next(2) is 0 ? m1 : -m1;
                e2 = e1;

                if (_random.Next(2) is 0)
                    m2 += _random.Next(2) is 0 ? 1 : -1;

                break;
            case 5:
                // The other end of the exponent range.
                (m2, e2) = NextValue();
                e2 = e1 > 0 ? int.MinValue + _random.Next(0, 64) : int.MaxValue - 20 - _random.Next(0, 44);
                break;
            default:
                (m2, e2) = NextValue();
                break;
        }

        if (!allowZeroRight && m2.IsZero)
            m2 = 3;

        var (r1, re1, n1, x1) = Fit(m1, e1);
        var (r2, re2, n2, x2) = Fit(m2, e2);
        var categories = Categorize(n1, x1, n2, x2);

        // The constructor removes the trailing zeros of the raw mantissas.
        if (Oracle.DigitCount(r1) - Oracle.DigitCount(n1) >= 5 || Oracle.DigitCount(r2) - Oracle.DigitCount(n2) >= 5)
            categories |= PairCategory.TrailingZeros;

        foreach (var category in AllCategories)
        {
            if ((categories & category) is not 0)
                _counts[category]++;
        }

        Pairs++;
        return (new BigDecimal(r1, re1), new BigDecimal(r2, re2), n1, x1, n2, x2, categories);
    }

    /// <summary>
    /// Asserts that every category was produced at least the given number of times, so that an edit to the generator cannot silently turn a campaign into
    /// a no-op for some branch.
    /// </summary>
    public void AssertCoverage(int minimumPerCategory)
    {
        Console.WriteLine($"{Pairs} pairs: {string.Join(", ", Array.ConvertAll(AllCategories, c => $"{c} {_counts[c]}"))}");

        foreach (var category in AllCategories)
            Assert.IsTrue(_counts[category] >= minimumPerCategory, $"{category} was produced {_counts[category]} times in {Pairs} pairs, expected at least {minimumPerCategory}");
    }

    private static long IntegerDigits(BigInteger mantissa, long exponent) => mantissa.IsZero ? 0 : Oracle.DigitCount(mantissa) + exponent;

    private static PairCategory Categorize(BigInteger m1, int e1, BigInteger m2, int e2)
    {
        var categories = PairCategory.None;
        long gap = Math.Abs((long)e1 - e2);
        int p1 = Oracle.DigitCount(m1);
        int p2 = Oracle.DigitCount(m2);

        if (m1.IsZero || m2.IsZero)
        {
            categories |= PairCategory.Zero;
        }
        else
        {
            if (IntegerDigits(m1, e1) == IntegerDigits(m2, e2))
                categories |= PairCategory.EqualIntegerDigits;

            if (m1.Sign != m2.Sign)
                categories |= PairCategory.DifferentSigns;

            var a1 = new ExactDecimal(BigInteger.Abs(m1), e1);
            var a2 = new ExactDecimal(BigInteger.Abs(m2), e2);

            if (a1 == a2)
                categories |= PairCategory.EqualMagnitude;
            else if (gap <= 1000 && ExactDecimal.Abs(a1 - a2) == ExactDecimal.Pow10(Math.Min(e1, e2)))
                categories |= PairCategory.AdjacentMagnitude;

            if (e1 >= e2 && gap <= 10000 && BigInteger.Remainder(m1 * BigInteger.Pow(10, (int)gap), m2).IsZero)
                categories |= PairCategory.ExactMultiple;
        }

        if (Math.Abs(gap - p1) <= 2 || Math.Abs(gap - p2) <= 2)
            categories |= PairCategory.GapNearPrecision;

        if (BigInteger.Abs(m2).IsOne)
            categories |= PairCategory.PowerOfTenRight;

        foreach (int k in PowerOfTwoExponents)
        {
            var power = BigInteger.One << k;

            if (BigInteger.Abs(BigInteger.Abs(m1) - power) <= 2 || BigInteger.Abs(BigInteger.Abs(m2) - power) <= 2)
                categories |= PairCategory.NearPowerOfTwo;
        }

        if (Math.Min(e1, e2) - (long)int.MinValue < 64)
            categories |= PairCategory.ExponentNearMin;

        if (int.MaxValue - (long)Math.Max(e1, e2) < 64)
            categories |= PairCategory.ExponentNearMax;

        if (gap > int.MaxValue)
            categories |= PairCategory.HugeGap;

        return categories;
    }

    private (BigInteger Mantissa, int Exponent) NextValue()
    {
        var mantissa = NextMantissa();

        int exponent = _random.Next(10) switch {
            < 4 => _random.Next(-12, 13),
            < 6 => _random.Next(-400, 401),
            6 => int.MinValue + _random.Next(0, 64),
            7 => int.MaxValue - 20 - _random.Next(0, 44),
            _ => _random.Next(-60, 61),
        };

        return (mantissa, exponent);
    }

    private BigInteger NextMantissa(int maxDigits = -1)
    {
        if (maxDigits < 0)
            maxDigits = _maxDigits;

        BigInteger mantissa = _random.Next(14) switch {
            0 => BigInteger.Zero,
            1 => BigInteger.One,
            2 => (BigInteger.One << PowerOfTwoExponents[_random.Next(PowerOfTwoExponents.Length)]) + _random.Next(-2, 3),
            3 => Oracle.Pow10(_random.Next(1, 30)) - 1,
            4 => (Digits(_random.Next(1, Math.Min(maxDigits, 30) + 1)) * 10) + 5,
            5 => Digits(_random.Next(1, maxDigits + 1)),
            _ => Digits(_random.Next(1, Math.Min(maxDigits, 25) + 1)),
        };

        // Raw mantissas with many trailing zeros exercise the normalization of the constructor.
        if (_random.Next(5) is 0)
            mantissa *= Oracle.Pow10(_random.Next(5, 40));

        return _random.Next(2) is 0 ? -mantissa : mantissa;
    }

    private BigInteger Digits(int digits)
    {
        var value = new BigInteger(_random.Next(1, 10));

        for (int i = 1; i < digits; i++)
            value = (value * 10) + _random.Next(10);

        return value;
    }

    /// <summary>
    /// Moves the normalized exponent of the value into the <see cref="int"/> range and gets the raw mantissa and exponent to construct it from: with the
    /// trailing zeros of the raw mantissa (so the constructor's normalization is part of every campaign) when the raw exponent fits, or normalized otherwise.
    /// </summary>
    private static (BigInteger Raw, int RawExponent, BigInteger Mantissa, int Exponent) Fit(BigInteger mantissa, long exponent)
    {
        if (mantissa.IsZero)
            return (mantissa, (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, exponent)), BigInteger.Zero, 0);

        var (normalized, normalizedExponent) = new ExactDecimal(mantissa, exponent).Normalize();
        long trailingZeros = normalizedExponent - exponent;
        normalizedExponent = Math.Max(int.MinValue, Math.Min(int.MaxValue, normalizedExponent));
        long rawExponent = normalizedExponent - trailingZeros;

        if (trailingZeros > 0 && rawExponent >= int.MinValue)
            return (normalized * Oracle.Pow10((int)trailingZeros), (int)rawExponent, normalized, (int)normalizedExponent);

        return (normalized, (int)normalizedExponent, normalized, (int)normalizedExponent);
    }
}
