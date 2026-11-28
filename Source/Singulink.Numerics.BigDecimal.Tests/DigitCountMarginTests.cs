using System;
using System.Collections.Generic;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that results the library decides from a stored digit count (the precision, or the number of integer digits derived from it) without looking at the
/// mantissa stay right when that count is one too high or one too low. BigIntegerExtensions 2.4.1 counts one digit too many on .NET Framework for some values
/// whose leading digits are all nines (i.e. 10^964 - 101, which it counts as 965 digits), which made 10^964 - 101 compare greater than 10^964 - 10.
/// </summary>
/// <remarks>
/// The near power of ten tests use values the dependency actually miscounts on .NET Framework, and the forced count tests store a count one off in either
/// direction by reflection on every framework. A single count may be off in either direction and both counts of a pair may be too high (the failure mode of
/// the dependency, whose estimate is only ever too high), but the counts of a pair are not off in opposite directions at once.
/// </remarks>
[PrefixTestClass]
public class DigitCountMarginTests
{
    // Digit counts n at which BigIntegerExtensions 2.4.1 counts 10^n - k (for small k) as n + 1 digits on .NET Framework.
    private static readonly int[] MiscountedDigitCounts = [964, 3749, 4095, 7158, 7196, 7498, 7885, 8149, 8187, 14243];

    // Changes to the stored counts of a pair of values: exact, one count one off in either direction, or both one too high or both one too low.
    private static readonly (int First, int Second)[] CountErrors = [
        (0, 0),
        (1, 0),
        (0, 1),
        (-1, 0),
        (0, -1),
        (1, 1),
        (-1, -1),
    ];

    private static readonly int[] SingleCountErrors = [-1, 0, 1];

    [TestMethod]
    public void ReviewerCase()
    {
        // 10^964 - 101 < 10^964 - 10, with integer digit counts 965 (miscounted) and 964 on .NET Framework.
        var xMantissa = BigInteger.Pow(10, 964) - 101;
        var zMantissa = BigInteger.Pow(10, 963) - 1;
        var x = new BigDecimal(xMantissa, 0);
        var z = new BigDecimal(zMantissa, 1);

        Assert.AreEqual(-1, Math.Sign(x.CompareTo(z)));
        Assert.AreEqual(1, Math.Sign(z.CompareTo(x)));
        Assert.IsTrue(x < z);
        Assert.IsTrue(z > x);
        Assert.IsFalse(x >= z);
        Assert.IsTrue(BigDecimal.MaxMagnitude(x, z) == z);
        Assert.IsTrue(BigDecimal.MinMagnitude(x, z) == x);
        Assert.IsTrue(BigDecimal.MaxMagnitude(-x, -z) == -z);

        // (10^964 - 10) - (10^964 - 101) = 91.
        Oracle.AssertValue(91, 0, z % x, "z % x");
        Assert.IsTrue(x % z == x, "x % z");
        Assert.IsTrue((-z) % x == -91, "-z % x");
    }

    /// <summary>
    /// Compares values 10^n - k (with various exponents) with neighbours that have the same number of integer digits or one more or one fewer, on both
    /// sides, for every n up to 2000 and for the digit counts that BigIntegerExtensions 2.4.1 miscounts on .NET Framework.
    /// </summary>
    [TestMethod]
    public void NearPowersOfTenMatchExactOracle()
    {
        // Multiplying and dividing values with thousands of digits is slow on .NET Framework, so each digit count gets one combination of the offset k, the
        // exponent and the sign, which all cycle.
        int[] offsets = [1, 101, 2, 10, 9, 12345];
        var failures = new Oracle.Failures();

        // Above 1100 digits only the comparisons with the nearest neighbours are checked: the remainder computes a modular power, which takes up to a
        // millisecond for 2000 digits on .NET 11, and the powers of ten that comparisons with the next power of ten build are no longer cached.
        for (int n = 1; n <= 2000; n++)
            CheckNearPowerOfTen(n, offsets[n % offsets.Length], NearPowerExponent(n, n / offsets.Length), n % 4 < 2 ? 1 : -1, n <= 1100, failures);

        for (int i = 0; i < MiscountedDigitCounts.Length; i++)
        {
            int n = MiscountedDigitCounts[i];

            for (int j = 0; j < 3; j++)
                CheckNearPowerOfTen(n, offsets[(i + j) % offsets.Length], NearPowerExponent(n, i + j), j is 1 ? -1 : 1, true, failures);
        }

        failures.AssertNone(50000);

        static int NearPowerExponent(int n, int index) => (index % 3) switch {
            0 => 0,
            1 => -n,
            _ => 3 - (n / 2),
        };
    }

    /// <summary>
    /// Checks that the operations whose shortcuts depend on the digit count give the same results for the near power of ten values as for the same values
    /// with their exact digit count stored, at the exponents where the shortcuts apply or nearly apply.
    /// </summary>
    [TestMethod]
    public void NearPowersOfTenMatchExactCount()
    {
        var failures = new Oracle.Failures();

        // The smaller digit counts only, since dividing values with thousands of digits is slow on .NET Framework.
        foreach (int n in new[] { MiscountedDigitCounts[0], MiscountedDigitCounts[1], MiscountedDigitCounts[2] })
        {
            var power = BigInteger.Pow(10, n);

            foreach (int k in new[] { 1, 101 })
            {
                // All digits fractional (Truncate, Round), and the integer digit counts at the thresholds of the conversions.
                int[] exponents = [-n, -n - 1, 1 - n, 309 - n, 310 - n, -323 - n, 39 - n, 40 - n, 29 - n, 30 - n, 28 - n];

                for (int i = 0; i < exponents.Length; i++)
                {
                    int sign = (i + k) % 2 is 0 ? 1 : -1;
                    var value = new BigDecimal(sign * (power - k), exponents[i]);
                    var exact = Oracle.WithStoredPrecision(value, n);
                    CheckSameResults(value, exact, $"{(sign < 0 ? "-" : string.Empty)}(10^{n} - {k})E{exponents[i]}", failures);
                }
            }
        }

        failures.AssertNone(3 * 2 * 11 * 16);
    }

    /// <summary>
    /// Compares pairs of values with integer digit counts that differ by up to two, with the stored counts one too high or one too low.
    /// </summary>
    [TestMethod]
    public void ForcedCountComparisonsMatchExactOracle()
    {
        var failures = new Oracle.Failures();

        foreach (int p1 in new[] { 1, 2, 5, 25 })
        {
            foreach (var m1 in EdgeMantissas(p1))
            {
                foreach (int integerDigits in new[] { -2, 0, 3 })
                {
                    int e1 = integerDigits - p1;

                    for (int difference = -2; difference <= 2; difference++)
                    {
                        foreach (int p2 in new[] { 1, 2, 5, 25 })
                        {
                            foreach (var m2 in EdgeMantissas(p2))
                            {
                                int e2 = integerDigits + difference - p2;

                                foreach (int sign in new[] { 1, -1 })
                                {
                                    var a = new BigDecimal(sign * m1, e1);
                                    var b = new BigDecimal(sign * m2, e2);

                                    foreach (var (error1, error2) in CountErrors)
                                    {
                                        if (p1 + error1 < 1 || p2 + error2 < 1)
                                            continue;

                                        CheckPair(Oracle.WithStoredPrecision(a, p1 + error1), Oracle.WithStoredPrecision(b, p2 + error2), failures);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        failures.AssertNone(50000);
    }

    /// <summary>
    /// Checks Truncate, Floor, Ceiling and Round where all or nearly all digits are dropped, with the stored count one too high or one too low.
    /// </summary>
    [TestMethod]
    public void ForcedCountRoundingMatchesExactOracle()
    {
        var failures = new Oracle.Failures();

        foreach (int p in new[] { 1, 2, 3, 6 })
        {
            foreach (var m in EdgeMantissas(p))
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    for (int fractionalDigits = p - 1; fractionalDigits <= p + 2; fractionalDigits++)
                    {
                        foreach (int error in SingleCountErrors)
                        {
                            if (p + error < 1)
                                continue;

                            var mantissa = sign * m;
                            int exponent = -fractionalDigits;
                            var value = Oracle.WithStoredPrecision(new BigDecimal(mantissa, exponent), p + error);
                            string context = $"{mantissa}E{exponent} stored precision {p + error}";

                            CheckValue(Oracle.RoundToDecimals(mantissa, exponent, 0, RoundingMode.ToZero), 0, BigDecimal.Truncate(value), $"Truncate({context})", failures);
                            CheckValue(Oracle.RoundToDecimals(mantissa, exponent, 0, RoundingMode.ToNegativeInfinity), 0, BigDecimal.Floor(value), $"Floor({context})", failures);
                            CheckValue(Oracle.RoundToDecimals(mantissa, exponent, 0, RoundingMode.ToPositiveInfinity), 0, BigDecimal.Ceiling(value), $"Ceiling({context})", failures);

                            foreach (int decimals in new[] { 0, 1, -1 })
                            {
                                foreach (var mode in Oracle.AllModes)
                                {
                                    var expected = Oracle.RoundToDecimals(mantissa, exponent, decimals, mode);
                                    CheckValue(expected, -decimals, BigDecimal.Round(value, decimals, mode), $"Round({context}, {decimals}, {mode})", failures);
                                }
                            }
                        }
                    }
                }
            }
        }

        failures.AssertNone(4000);
    }

    /// <summary>
    /// Checks DivideRounded where the quotient is near or below the tenth of a unit that its shortcut decides without dividing, with either stored count one
    /// too high or one too low.
    /// </summary>
    [TestMethod]
    public void ForcedCountDivideRoundedMatchesExactOracle()
    {
        var failures = new Oracle.Failures();

        foreach (int p in new[] { 1, 2, 4 })
        {
            foreach (var m1 in EdgeMantissas(p))
            {
                foreach (int q in new[] { 1, 2, 4 })
                {
                    foreach (var m2 in EdgeMantissas(q))
                    {
                        // shift = e1 - e2 + decimals, and the shortcut applies if -shift + q > p + 1 for exact counts.
                        for (int negatedShift = p - q - 1; negatedShift <= p - q + 4; negatedShift++)
                        {
                            if (negatedShift <= 0)
                                continue;

                            int e1 = 3;
                            int decimals = 2;
                            int e2 = e1 + decimals + negatedShift;

                            foreach (var (error1, error2) in CountErrors)
                            {
                                if (p + error1 < 1 || q + error2 < 1)
                                    continue;

                                var dividend = Oracle.WithStoredPrecision(new BigDecimal(m1, e1), p + error1);
                                var divisor = Oracle.WithStoredPrecision(new BigDecimal(-m2, e2), q + error2);

                                foreach (var mode in Oracle.AllModes)
                                {
                                    // dividend / divisor * 10^decimals = m1 / (-m2 * 10^negatedShift).
                                    var expected = Oracle.RoundQuotient(m1, -m2 * BigInteger.Pow(10, negatedShift), mode);
                                    string context = $"DivideRounded({m1}E{e1} p{p + error1}, {-m2}E{e2} p{q + error2}, {decimals}, {mode})";
                                    CheckValue(expected, -decimals, BigDecimal.DivideRounded(dividend, divisor, decimals, mode), context, failures);
                                }
                            }
                        }
                    }
                }
            }
        }

        failures.AssertNone(2000);
    }

    /// <summary>
    /// Checks the integer, binary floating-point and decimal conversions at the integer digit counts where they decide the result without converting, with
    /// the stored count one too high or one too low, against the same values with their exact count.
    /// </summary>
    [TestMethod]
    public void ForcedCountConversionsMatchExactCount()
    {
        var failures = new Oracle.Failures();

        // Integer digit counts around: zero integer part, the fixed-width sentinel (39), decimal (28 and 29), double (309 and -323) and float (39 and -45).
        int[] integerDigitCounts = [
            -1, 0, 1, 2,
            27, 28, 29, 30, 31,
            38, 39, 40, 41,
            -44, -45, -46, -47,
            307, 308, 309, 310, 311,
            -322, -323, -324, -325, -326,
        ];

        foreach (int p in new[] { 1, 3, 17, 27, 28, 29, 30 })
        {
            foreach (var m in EdgeMantissas(p))
            {
                foreach (int integerDigits in integerDigitCounts)
                {
                    foreach (int sign in new[] { 1, -1 })
                    {
                        var exact = new BigDecimal(sign * m, integerDigits - p);

                        foreach (int error in new[] { -1, 1 })
                        {
                            if (p + error < 1)
                                continue;

                            var value = Oracle.WithStoredPrecision(exact, p + error);
                            CheckSameResults(value, exact, $"{sign * m}E{integerDigits - p} stored precision {p + error}", failures);
                        }
                    }
                }
            }
        }

        failures.AssertNone(5000);
    }

    /// <summary>
    /// Pins the digit count itself and the operations that use it as part of their result (rounding and truncating to a precision) for values that
    /// BigIntegerExtensions 2.4.1 miscounts on .NET Framework, against the exact digit count.
    /// </summary>
    [TestMethod]
    public void NearPowersOfTenHaveExactPrecision()
    {
        RequireExactDependencyDigitCounts();

        var failures = new Oracle.Failures();

        foreach (int n in MiscountedDigitCounts)
        {
            var power = BigInteger.Pow(10, n);

            foreach (int k in new[] { 1, 2, 9, 11, 99, 101, 12345 })
            {
                var mantissa = power - k;
                var value = new BigDecimal(mantissa, -5);

                failures.Check(value.Precision == n, () => $"(10^{n} - {k}).Precision: expected {n}, actual {value.Precision}");
                failures.Check(Oracle.GetStoredPrecision(value) == n, () => $"10^{n} - {k}: stored precision {Oracle.GetStoredPrecision(value)}");

                // Nothing to round or truncate at the exact precision, and one digit fewer rounds or truncates the last digit.
                CheckValue(mantissa, -5, BigDecimal.RoundToPrecision(value, n), $"RoundToPrecision(10^{n} - {k}, {n})", failures);
                CheckValue(mantissa, -5, BigDecimal.TruncateToPrecision(value, n), $"TruncateToPrecision(10^{n} - {k}, {n})", failures);

                foreach (var mode in Oracle.AllModes)
                {
                    var expected = Oracle.RoundQuotient(mantissa, 10, mode);
                    CheckValue(expected, -4, BigDecimal.RoundToPrecision(value, n - 1, mode), $"RoundToPrecision(10^{n} - {k}, {n - 1}, {mode})", failures);
                }

                CheckValue(mantissa / 10, -4, BigDecimal.TruncateToPrecision(value, n - 1), $"TruncateToPrecision(10^{n} - {k}, {n - 1})", failures);
                CheckValue(BigInteger.One, n - 5, BigDecimal.RoundToPrecision(value, 1), $"RoundToPrecision(10^{n} - {k}, 1)", failures);
            }
        }

        failures.AssertNone(MiscountedDigitCounts.Length * 7 * (6 + Oracle.AllModes.Length));
    }

    /// <summary>
    /// Marks the test inconclusive if the referenced BigIntegerExtensions is older than 2.4.2, whose digit counts are one too high on .NET Framework for some
    /// values (2.4.2 fixes that). Setting the environment variable BIGDECIMAL_TESTS_FORCE_DIGIT_COUNT_TESTS to 1 runs the test anyway.
    /// </summary>
    /// <remarks>
    /// This guard can be deleted once the package reference is 2.4.2 or later.
    /// </remarks>
    private static void RequireExactDependencyDigitCounts()
    {
        var version = typeof(BigIntegerExtensions).Assembly.GetName().Version!;

        if (version < new Version(2, 4, 2) && Environment.GetEnvironmentVariable("BIGDECIMAL_TESTS_FORCE_DIGIT_COUNT_TESTS") is not "1")
            Assert.Inconclusive($"BigIntegerExtensions {version} miscounts the digits of some values on .NET Framework; 2.4.2 or later is required.");
    }

    private static void CheckNearPowerOfTen(int n, int k, int exponent, int sign, bool full, Oracle.Failures failures)
    {
        var power = BigInteger.Pow(10, n);

        if (k >= power)
            return;

        var mantissa = sign * (power - k);
        int integerDigits = n + exponent;

        // Neighbours with the same number of integer digits on both sides of the value and with fewer or more digits of precision, and the nearest values
        // with one integer digit fewer or more (including the next power of ten).
        var neighbours = new List<(BigInteger Mantissa, int Exponent)> {
            ((power / 10) - 1, exponent + 1),
            ((power * 10) - (10 * k) - 1, exponent - 1),
            ((power * 10) - (10 * k) + 1, exponent - 1),
            ((power / 10) - 1, exponent),
            ((power * 100) - 1, exponent - 1),
        };

        if (full)
        {
            neighbours.Add(((power * 10) - 1, exponent - 1));
            neighbours.Add((BigInteger.One, integerDigits));
            neighbours.Add(((power / 100) - 1, exponent + 2));

            if (k > 1)
                neighbours.Add((power - k + 1, exponent));
        }

        var value = new BigDecimal(mantissa, exponent);

        foreach (var (neighbourMantissa, neighbourExponent) in neighbours)
        {
            if (neighbourMantissa.Sign <= 0)
                continue;

            // The remainder of a power of ten by the value is computed with a modular power that is slow for thousands of digits on .NET Framework, and
            // the remainder does not depend on digit counts there.
            var neighbour = new BigDecimal(sign * neighbourMantissa, neighbourExponent);
            CheckPair(value, neighbour, failures, full && Math.Abs(neighbourExponent - exponent) <= 2);
        }
    }

    /// <summary>
    /// Checks the comparisons, the magnitude functions and the remainder of a pair of values in both orders against exact BigInteger arithmetic on their
    /// mantissas and exponents.
    /// </summary>
    private static void CheckPair(BigDecimal a, BigDecimal b, Oracle.Failures failures, bool includeRemainder = true)
    {
        var (m1, e1) = Oracle.DecomposeIgnoringPrecision(a);
        var (m2, e2) = Oracle.DecomposeIgnoringPrecision(b);
        int expected = Oracle.Compare(m1, e1, m2, e2);
        int expectedMagnitude = Oracle.Compare(BigInteger.Abs(m1), e1, BigInteger.Abs(m2), e2);

        failures.Check(ComparisonsAgree(a, b, expected) && Math.Sign(b.CompareTo(a)) == -expected, () => $"{Context()}: expected {expected}, CompareTo {a.CompareTo(b)}");

        // MaxMagnitude returns the positive value of a tie in magnitude and MinMagnitude the negative one.
        var expectedMax = expectedMagnitude > 0 || (expectedMagnitude is 0 && m1.Sign > 0) ? a : b;
        var expectedMin = expectedMagnitude < 0 || (expectedMagnitude is 0 && m1.Sign < 0) ? a : b;
        failures.Check(SameFields(BigDecimal.MaxMagnitude(a, b), expectedMax), () => $"MaxMagnitude({Context()})");
        failures.Check(SameFields(BigDecimal.MinMagnitude(a, b), expectedMin), () => $"MinMagnitude({Context()})");

#if NET
        failures.Check(SameFields(Max(a, b), expected >= 0 ? a : b), () => $"Max({Context()})");
        failures.Check(SameFields(Min(a, b), expected <= 0 ? a : b), () => $"Min({Context()})");
#endif

        if (includeRemainder)
        {
            CheckRemainder(a, m1, e1, b, m2, e2, Context, failures);
            CheckRemainder(b, m2, e2, a, m1, e1, Context, failures);
        }

        // Formatting values with thousands of digits is slow, so the description is only built for failures.
        string Context() => $"{Describe(m1, e1, a)} vs {Describe(m2, e2, b)}";
    }

    private static void CheckRemainder(BigDecimal a, BigInteger m1, int e1, BigDecimal b, BigInteger m2, int e2, Func<string> context, Oracle.Failures failures)
    {
        int exponent = Math.Min(e1, e2);
        var remainder = BigInteger.Remainder(m1 * BigInteger.Pow(10, e1 - exponent), m2 * BigInteger.Pow(10, e2 - exponent));
        CheckValue(remainder, exponent, a % b, () => $"remainder of {context()}", failures);
    }

    private static void CheckValue(BigInteger mantissa, int exponent, BigDecimal actual, string context, Oracle.Failures failures) =>
        CheckValue(mantissa, exponent, actual, () => context, failures);

    /// <summary>
    /// Checks that a result is the normalized form of mantissa * 10^exponent without normalizing the expected value (which can have many trailing zeros).
    /// Only the mantissa and exponent are checked, since the stored precision of a result is miscounted the same way as that of the inputs.
    /// </summary>
    private static void CheckValue(BigInteger mantissa, int exponent, BigDecimal actual, Func<string> context, Oracle.Failures failures)
    {
        var (actualMantissa, actualExponent) = Oracle.DecomposeIgnoringPrecision(actual);
        bool equal = mantissa.IsZero ? actualMantissa.IsZero : Oracle.Compare(mantissa, exponent, actualMantissa, actualExponent) is 0;
        failures.Check(equal, () => $"{context()}: actual {Describe(actualMantissa, actualExponent, actual)}");
    }

    /// <summary>
    /// Checks that the operations whose shortcuts depend on the stored digit count give the same results (or exceptions) for a value as for the same value
    /// with its exact digit count stored.
    /// </summary>
    private static void CheckSameResults(BigDecimal value, BigDecimal exact, string context, Oracle.Failures failures)
    {
        foreach (var (name, operation) in DigitCountShortcutOperations)
        {
            var actual = Outcome.Of(() => operation(value));
            var expected = Outcome.Of(() => operation(exact));
            failures.Check(actual.Equals(expected), () => $"{name}({context}): expected {expected}, actual {actual}");
        }
    }

    private static readonly (string Name, Func<BigDecimal, object> Operation)[] DigitCountShortcutOperations = [
        ("Truncate", v => BigDecimal.Truncate(v)),
        ("Floor", v => BigDecimal.Floor(v)),
        ("Ceiling", v => BigDecimal.Ceiling(v)),
        ("Round", v => BigDecimal.Round(v, 0, RoundingMode.MidpointToEven)),
        ("Round ToPositiveInfinity", v => BigDecimal.Round(v, 0, RoundingMode.ToPositiveInfinity)),
        ("Round -1 AwayFromZero", v => BigDecimal.Round(v, -1, RoundingMode.AwayFromZero)),
        ("Round 1 MidpointAwayFromZero", v => BigDecimal.Round(v, 1, RoundingMode.MidpointAwayFromZero)),
        ("DivideRounded by 3", v => BigDecimal.DivideRounded(v, 3, 0, RoundingMode.MidpointToEven)),
        ("DivideRounded 7 by", v => BigDecimal.DivideRounded(7, v, 2, RoundingMode.AwayFromZero)),
        ("BigInteger", v => (BigInteger)v),
        ("long", v => (long)v),
        ("double", v => BitConverter.DoubleToInt64Bits((double)v)),
        ("float", v => BitConverter.DoubleToInt64Bits((float)v)),
        ("decimal", v => (decimal)v),
        ("CompareTo 1E308", v => v.CompareTo(new BigDecimal(1, 308))),
        ("remainder by 7", v => v % 7),
#if NET
        ("Half", v => BitConverter.HalfToUInt16Bits(Half.CreateChecked(v))),
        ("UInt128", v => UInt128.CreateChecked(v)),
        ("Int128 saturating", v => Int128.CreateSaturating(v)),
        ("decimal saturating", v => decimal.CreateSaturating(v)),
        ("decimal truncating", v => decimal.CreateTruncating(v)),
#endif
    ];

    private static bool ComparisonsAgree(BigDecimal a, BigDecimal b, int expected)
    {
        expected = Math.Sign(expected);

        return Math.Sign(a.CompareTo(b)) == expected && (a < b) == (expected < 0) && (a > b) == (expected > 0) && (a <= b) == (expected <= 0) &&
            (a >= b) == (expected >= 0) && (a == b) == (expected is 0) && (a != b) == (expected is not 0);
    }

    private static bool SameFields(BigDecimal actual, BigDecimal expected) => Oracle.DecomposeIgnoringPrecision(actual) == Oracle.DecomposeIgnoringPrecision(expected);

    private static string Describe(BigInteger mantissa, int exponent, BigDecimal value)
    {
        string digits = BigInteger.Abs(mantissa).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string shown = digits.Length > 24 ? $"{digits.Substring(0, 8)}..({digits.Length} digits)..{digits.Substring(digits.Length - 8)}" : digits;
        return $"{(mantissa.Sign < 0 ? "-" : string.Empty)}{shown}E{exponent} (stored precision {Oracle.GetStoredPrecision(value)})";
    }

    /// <summary>
    /// Gets mantissas with the given number of digits and no trailing zeros at the low and high ends of that digit count, near its midpoint and in between.
    /// </summary>
    private static IEnumerable<BigInteger> EdgeMantissas(int digits)
    {
        if (digits is 1)
        {
            yield return 1;
            yield return 5;
            yield return 9;
            yield break;
        }

        var power = BigInteger.Pow(10, digits - 1);

        yield return power + 1;
        yield return (power * 5) + 1;
        yield return (power * 10) - 1;
        yield return (power * 10) - 3;
        yield return (power * 3) + 7;
    }

#if NET
    private static T Max<T>(T x, T y) where T : INumber<T> => T.Max(x, y);

    private static T Min<T>(T x, T y) where T : INumber<T> => T.Min(x, y);
#endif

    /// <summary>
    /// The result of an operation (compared by mantissa and exponent for <see cref="BigDecimal"/> results, ignoring the stored precision) or the type of the
    /// exception it threw.
    /// </summary>
    private readonly struct Outcome : IEquatable<Outcome>
    {
        private readonly object? _value;
        private readonly Type? _exception;

        private Outcome(object? value, Type? exception)
        {
            _value = value is BigDecimal d ? Oracle.DecomposeIgnoringPrecision(d) : value;
            _exception = exception;
        }

        public static Outcome Of(Func<object> operation)
        {
            try
            {
                return new Outcome(operation(), null);
            }
            catch (Exception ex) when (ex is OverflowException or ArgumentException or DivideByZeroException)
            {
                return new Outcome(null, ex.GetType());
            }
        }

        public bool Equals(Outcome other) => _exception == other._exception && Equals(_value, other._value);

        public override bool Equals(object? obj) => obj is Outcome other && Equals(other);

        public override int GetHashCode() => _exception?.GetHashCode() ?? _value?.GetHashCode() ?? 0;

        public override string ToString()
        {
            if (_exception is not null)
                return _exception.Name;

            if (_value is ValueTuple<BigInteger, int> parts)
                return Oracle.ToRoundTripString(parts.Item1, parts.Item2);

            return _value?.ToString() ?? "null";
        }
    }
}
