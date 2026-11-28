using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Exact reference implementations used to check <see cref="BigDecimal"/> results. Values are represented as a <see cref="BigInteger"/> mantissa and a
/// power of ten exponent and everything is computed with <see cref="BigInteger"/> arithmetic, independently of the library.
/// </summary>
internal static class Oracle
{
    public static readonly RoundingMode[] AllModes = (RoundingMode[])Enum.GetValues(typeof(RoundingMode));

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly FieldInfo MantissaField = GetBigDecimalField("_mantissa");

    private static readonly FieldInfo ExponentField = GetBigDecimalField("_exponent");

    private static readonly FieldInfo PrecisionField = GetBigDecimalField("_precision");

    /// <summary>
    /// Gets 10^exponent.
    /// </summary>
    public static BigInteger Pow10(int exponent) => BigInteger.Pow(10, exponent);

    /// <summary>
    /// Removes trailing zeros from the mantissa (zero is represented as 0E0).
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) Normalize(BigInteger mantissa, long exponent)
    {
        if (mantissa.IsZero)
            return (BigInteger.Zero, 0);

        while (true)
        {
            var quotient = BigInteger.DivRem(mantissa, 10, out var remainder);

            if (!remainder.IsZero)
                break;

            mantissa = quotient;
            exponent++;
        }

        return (mantissa, checked((int)exponent));
    }

    /// <summary>
    /// Gets the number of decimal digits in the magnitude of the value (1 for zero).
    /// </summary>
    public static int DigitCount(BigInteger value) => BigInteger.Abs(value).ToString(Invariant).Length;

    /// <summary>
    /// Parses an invariant culture string of the form [-]digits[.digits][(E|e)[+|-]digits] (or [-].digits) into an exact mantissa and exponent.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) ParseScientific(string s)
    {
        int position = 0;
        bool negative = false;

        if (position < s.Length && s[position] is '-' or '+')
            negative = s[position++] is '-';

        var mantissa = BigInteger.Zero;
        long exponent = 0;
        bool hasDigits = false;
        bool hasPoint = false;

        for (; position < s.Length; position++)
        {
            char c = s[position];

            if (c is >= '0' and <= '9')
            {
                mantissa = (mantissa * 10) + (c - '0');
                hasDigits = true;

                if (hasPoint)
                    exponent--;
            }
            else if (c is '.' && !hasPoint)
            {
                hasPoint = true;
            }
            else
            {
                break;
            }
        }

        if (!hasDigits)
            throw new FormatException($"No digits in '{s}'.");

        if (position < s.Length)
        {
            if (s[position] is not ('E' or 'e'))
                throw new FormatException($"Unexpected character in '{s}'.");

            exponent += long.Parse(s.Substring(position + 1), NumberStyles.AllowLeadingSign, Invariant);
        }

        return Normalize(negative ? -mantissa : mantissa, exponent);
    }

    /// <summary>
    /// Gets the exact mantissa and exponent of a <see cref="BigDecimal"/> by reading its private fields, so that no formatting, parsing or arithmetic of the
    /// library is involved, and checks that the value is normalized (no trailing zeros in the mantissa, zero has a zero exponent) and that its stored
    /// precision is the digit count of the mantissa.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) Decompose(BigDecimal value)
    {
        var (mantissa, exponent) = DecomposeIgnoringPrecision(value);
        int precision = GetStoredPrecision(value);

        if (mantissa.IsZero ? precision is not (0 or 1) : precision != DigitCount(mantissa))
            throw new InvalidOperationException($"Value is not normalized: mantissa {mantissa}, exponent {exponent}, precision {precision}");

        return (mantissa, exponent);
    }

    /// <summary>
    /// Gets the exact mantissa and exponent of a <see cref="BigDecimal"/> like <see cref="Decompose(BigDecimal)"/> and checks that it is normalized, but does
    /// not check its stored precision, which can be off by one for values whose digit count the BigIntegerExtensions dependency gets wrong (see <see
    /// cref="DigitCountMarginTests"/>).
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) DecomposeIgnoringPrecision(BigDecimal value)
    {
        object boxed = value;
        var mantissa = (BigInteger)MantissaField.GetValue(boxed)!;
        int exponent = (int)ExponentField.GetValue(boxed)!;

        if (mantissa.IsZero ? exponent is not 0 : (mantissa % 10).IsZero)
            throw new InvalidOperationException($"Value is not normalized: mantissa {mantissa}, exponent {exponent}");

        return (mantissa, exponent);
    }

    /// <summary>
    /// Gets the digit count stored in a <see cref="BigDecimal"/>.
    /// </summary>
    public static int GetStoredPrecision(BigDecimal value) => (int)PrecisionField.GetValue(value)!;

    /// <summary>
    /// Gets a copy of a <see cref="BigDecimal"/> with a different stored digit count and the same mantissa and exponent, to check that results do not depend
    /// on the stored count being exact where they must not.
    /// </summary>
    public static BigDecimal WithStoredPrecision(BigDecimal value, int precision)
    {
        object boxed = value;
        PrecisionField.SetValue(boxed, precision);
        return (BigDecimal)boxed;
    }

    /// <summary>
    /// Gets the exact mantissa and exponent from the "R" format output of a <see cref="BigDecimal"/>, which is parsed independently of the library. Only
    /// used to check the "R" format against <see cref="Decompose(BigDecimal)"/>; every other oracle uses the latter so that it does not depend on formatting.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) DecomposeRoundTripString(BigDecimal value)
    {
        string s = value.ToString("R", Invariant);
        int e = s.IndexOf('E');
        var mantissa = BigInteger.Parse(e < 0 ? s : s.Substring(0, e), NumberStyles.AllowLeadingSign, Invariant);
        int exponent = e < 0 ? 0 : int.Parse(s.Substring(e + 1), NumberStyles.AllowLeadingSign, Invariant);

        if (mantissa.IsZero ? exponent is not 0 : (mantissa % 10).IsZero)
            throw new InvalidOperationException($"Value is not normalized: {s}");

        return (mantissa, exponent);
    }

    /// <summary>
    /// Gets the exact value of a <see cref="decimal"/> as a normalized mantissa and exponent from its bits.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) DecomposeDecimal(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        var mantissa = (new BigInteger((uint)bits[2]) << 64) | (new BigInteger((uint)bits[1]) << 32) | (uint)bits[0];
        int scale = (bits[3] >> 16) & 0xFF;

        return Normalize(bits[3] < 0 ? -mantissa : mantissa, -scale);
    }

    /// <summary>
    /// Asserts that a value is exactly equal to a <see cref="decimal"/> value, comparing the mantissa and exponent of both directly.
    /// </summary>
    public static void AssertValue(decimal expected, BigDecimal actual, string context)
    {
        var (m, e) = DecomposeDecimal(expected);
        AssertValue(m, e, actual, context);
    }

    /// <summary>
    /// Asserts that a value is exactly equal to another one, comparing the mantissa and exponent of both directly instead of using the library's equality.
    /// </summary>
    public static void AssertValue(BigDecimal expected, BigDecimal actual, string context)
    {
        var (m, e) = Decompose(expected);
        AssertValue(m, e, actual, context);
    }

    /// <summary>
    /// Creates the "R" format string that a normalized value with the given mantissa and exponent is expected to produce.
    /// </summary>
    public static string ToRoundTripString(BigInteger mantissa, long exponent)
    {
        var (m, e) = Normalize(mantissa, exponent);
        string digits = m.ToString(Invariant);
        return e is 0 ? digits : digits + "E" + e.ToString(Invariant);
    }

    /// <summary>
    /// Compares m1 * 10^e1 with m2 * 10^e2 exactly. Exponent differences must be reasonably small.
    /// </summary>
    public static int Compare(BigInteger m1, int e1, BigInteger m2, int e2)
    {
        int min = Math.Min(e1, e2);
        return (m1 * Pow10(e1 - min)).CompareTo(m2 * Pow10(e2 - min));
    }

    /// <summary>
    /// Rounds numerator / denominator to an integer with the given mode by comparing twice the remainder of a floor division with the denominator.
    /// </summary>
    public static BigInteger RoundQuotient(BigInteger numerator, BigInteger denominator, RoundingMode mode)
    {
        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        var floor = BigInteger.DivRem(numerator, denominator, out var remainder);

        if (remainder.Sign < 0)
        {
            floor--;
            remainder += denominator;
        }

        if (remainder.IsZero)
            return floor;

        var ceiling = floor + 1;
        bool positive = floor.Sign >= 0;
        int half = (remainder * 2).CompareTo(denominator);

        return mode switch {
            RoundingMode.ToZero => positive ? floor : ceiling,
            RoundingMode.AwayFromZero => positive ? ceiling : floor,
            RoundingMode.ToNegativeInfinity => floor,
            RoundingMode.ToPositiveInfinity => ceiling,
            _ when half < 0 => floor,
            _ when half > 0 => ceiling,
            RoundingMode.MidpointToEven => floor.IsEven ? floor : ceiling,
            RoundingMode.MidpointAwayFromZero => positive ? ceiling : floor,
            RoundingMode.MidpointToZero => positive ? floor : ceiling,
            RoundingMode.MidpointToNegativeInfinity => floor,
            RoundingMode.MidpointToPositiveInfinity => ceiling,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    /// <summary>
    /// Rounds m * 10^e to the given number of decimal places, returning the result as a mantissa with exponent -decimals.
    /// </summary>
    public static BigInteger RoundToDecimals(BigInteger mantissa, int exponent, int decimals, RoundingMode mode)
    {
        int shift = exponent + decimals;
        return shift >= 0 ? mantissa * Pow10(shift) : RoundQuotient(mantissa, Pow10(-shift), mode);
    }

    /// <summary>
    /// Rounds m * 10^e to the given number of significant digits, returning the normalized result.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) RoundToPrecision(BigInteger mantissa, int exponent, int precision, RoundingMode mode)
    {
        int extraDigits = DigitCount(mantissa) - precision;

        if (mantissa.IsZero || extraDigits <= 0)
            return Normalize(mantissa, exponent);

        return Normalize(RoundQuotient(mantissa, Pow10(extraDigits), mode), (long)exponent + extraDigits);
    }

    /// <summary>
    /// Gets the exact value of a double as a normalized mantissa and power of ten exponent from its IEEE bits.
    /// </summary>
    public static (BigInteger Mantissa, int Exponent) ExactDouble(double value)
    {
        long bits = BitConverter.DoubleToInt64Bits(value);
        int biasedExponent = (int)((bits >> 52) & 0x7FF);
        long fraction = bits & 0xFFFFFFFFFFFFFL;

        if (biasedExponent is 0x7FF)
            throw new ArgumentException("Not a finite value.", nameof(value));

        var significand = new BigInteger(biasedExponent is 0 ? fraction : fraction | (1L << 52));
        int binaryExponent = (biasedExponent is 0 ? 1 : biasedExponent) - 1075;

        if (bits < 0)
            significand = -significand;

        // m * 2^k = m * 5^-k * 10^k for negative k.
        return binaryExponent >= 0
            ? Normalize(significand << binaryExponent, 0)
            : Normalize(significand * BigInteger.Pow(5, -binaryExponent), binaryExponent);
    }

    /// <summary>
    /// Asserts that a value is the normalized representation of m * 10^e: equal to (and with the same hash code as) the value produced by other means, with
    /// the expected precision and "R" format output.
    /// </summary>
    public static void AssertValue(BigInteger mantissa, long exponent, BigDecimal actual, string context)
    {
        var (m, e) = Normalize(mantissa, exponent);
        var (actualMantissa, actualExponent) = Decompose(actual);

        if (actualMantissa != m || actualExponent != e)
            Assert.Fail($"{context}: expected {ToRoundTripString(m, e)}, actual {ToRoundTripString(actualMantissa, actualExponent)}");

        var expected = new BigDecimal(m, e);
        Assert.IsTrue(actual == expected && actual.Equals(expected) && actual.Equals((object)expected), context);
        Assert.AreEqual(expected.GetHashCode(), actual.GetHashCode(), context);
        Assert.AreEqual(DigitCount(m), actual.Precision, context);
    }

    private static FieldInfo GetBigDecimalField(string name)
    {
        return typeof(BigDecimal).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) ??
            throw new MissingFieldException(typeof(BigDecimal).FullName, name);
    }

    /// <summary>
    /// Generates values with a deliberately nasty distribution: zero, ±1, powers of ten, mantissas with trailing zeros (before normalization), lengths from 1
    /// to several hundred digits, nines and midpoint digit patterns, and exponents from small to large in both directions.
    /// </summary>
    public sealed class ValueGenerator
    {
        private readonly Random _random;

        public ValueGenerator(int seed)
        {
            _random = new Random(seed);
        }

        public Random Random => _random;

        public (BigInteger Mantissa, int Exponent) NextParts(int maxDigits = 300, int maxExponent = 60)
        {
            var mantissa = NextMantissa(maxDigits);
            int exponent = _random.Next(10) switch {
                0 => 0,
                < 7 => _random.Next(-12, 13),
                _ => _random.Next(-maxExponent, maxExponent + 1),
            };

            return (mantissa, exponent);
        }

        public BigDecimal Next(int maxDigits = 300, int maxExponent = 60)
        {
            var (m, e) = NextParts(maxDigits, maxExponent);
            return new BigDecimal(m, e);
        }

        public BigInteger NextMantissa(int maxDigits = 300)
        {
            BigInteger mantissa;

            switch (_random.Next(16))
            {
                case 0:
                    return BigInteger.Zero;
                case 1:
                    mantissa = BigInteger.One;
                    break;
                case 2:
                    mantissa = Pow10(_random.Next(1, 30));
                    break;
                case 3:
                    // 999...9
                    mantissa = Pow10(_random.Next(1, Math.Min(maxDigits, 40) + 1)) - 1;
                    break;
                case 4:
                    // Midpoint patterns like 12345 or 1250000.
                    mantissa = (NextDigits(_random.Next(1, Math.Min(maxDigits, 20) + 1)) * 10) + 5;
                    break;
                case 5:
                    mantissa = NextDigits(_random.Next(1, maxDigits + 1));
                    break;
                default:
                    mantissa = NextDigits(_random.Next(1, Math.Min(maxDigits, 25) + 1));
                    break;
            }

            if (_random.Next(4) is 0)
                mantissa *= Pow10(_random.Next(1, 8));

            return _random.Next(2) is 0 ? -mantissa : mantissa;
        }

        /// <summary>
        /// Gets a random value with the given number of digits (the first digit is nonzero).
        /// </summary>
        public BigInteger NextDigits(int digits)
        {
            var chars = new char[digits];
            chars[0] = (char)('1' + _random.Next(9));

            for (int i = 1; i < digits; i++)
                chars[i] = (char)('0' + _random.Next(10));

            return BigInteger.Parse(new string(chars), Invariant);
        }
    }

    /// <summary>
    /// Collects failures so that a test can report how many cases failed along with the first few of them.
    /// </summary>
    public sealed class Failures
    {
        private readonly List<string> _failures = [];

        public int Cases { get; private set; }

        public void Check(bool success, Func<string> message)
        {
            Cases++;

            if (!success)
                _failures.Add(message());
        }

        public void Add(string message)
        {
            Cases++;
            _failures.Add(message);
        }

        public void Pass() => Cases++;

        /// <summary>
        /// Asserts that there were no failures and that at least the given number of cases (at least one) were checked, so that an edit cannot silently turn
        /// the test into a no-op.
        /// </summary>
        public void AssertNone(int minCases = 1)
        {
            if (_failures.Count > 0)
            {
                string first = string.Join(Environment.NewLine, _failures.GetRange(0, Math.Min(15, _failures.Count)));
                Assert.Fail($"{_failures.Count} of {Cases} cases failed. First failures:{Environment.NewLine}{first}");
            }

            Assert.IsTrue(Cases >= Math.Max(1, minCases), $"only {Cases} cases were checked, expected at least {Math.Max(1, minCases)}");
        }
    }
}
