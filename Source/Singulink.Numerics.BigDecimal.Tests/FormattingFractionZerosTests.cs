using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that the decimal form of values with many zeros after the decimal point is written in time proportional to its length: the zeros are padded as
/// characters instead of splitting the mantissa with a division by an enormous power of ten (which effectively hung for 1E-600000000).
/// </summary>
[PrefixTestClass]
public class FormattingFractionZerosTests
{
    // Several times the duration of the slowest test on a slow configuration (Debug .NET 8), tight enough that a hang in grouping fails fast.
    private const int TestTimeout = 20000;

    private const int MaxMillisecondsPerCase = 3000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void FractionalValuesMatchOracle()
    {
        var failures = new Oracle.Failures();
        BigInteger[] mantissas = [
            1,
            -1,
            5,
            -15,
            999,
            -123456789,
            BigInteger.Parse("1234567890123456789", Invariant),
            -BigInteger.Parse("99999999999999999999999999999", Invariant),
            BigInteger.Parse("314159265358979323846264338327950288419716939937510", Invariant),
        ];

        for (int exponent = -1; exponent >= -60; exponent--)
            CheckAll(mantissas, exponent, everyFormat: true);

        foreach (int exponent in new[] { -63, -64, -100, -997, -1000, -4097, -65536 })
            CheckAll(mantissas, exponent, everyFormat: true);

        // Hundreds of thousands to millions of zeros after the decimal point.
        foreach (int exponent in new[] { -250001, -1000003, -3000000 })
            CheckAll([1, -98765, mantissas[8]], exponent, everyFormat: false);

        failures.AssertNone(30000);

        void CheckAll(BigInteger[] mantissas, int exponent, bool everyFormat)
        {
            foreach (var mantissa in mantissas)
            {
                var value = new BigDecimal(mantissa, exponent);
                int digits = Oracle.DigitCount(mantissa);
                int fractionDigits = -Oracle.Normalize(mantissa, exponent).Exponent;

                foreach (var (name, info) in FormattingTestData.FormatInfos)
                {
                    // The full decimal form, fixed decimals that include every digit (with and without extra zeros), and fixed decimals that round within
                    // the mantissa digits, before the first digit or far before it.
                    Check(value, mantissa, exponent, "G", 'G', -1, name, info);
                    Check(value, mantissa, exponent, "F" + fractionDigits, 'F', fractionDigits, name, info);
                    Check(value, mantissa, exponent, "N" + (fractionDigits + 3), 'N', fractionDigits + 3, name, info);
                    Check(value, mantissa, exponent, "C" + fractionDigits, 'C', fractionDigits, name, info);
                    Check(value, mantissa, exponent, "P" + Math.Max(0, fractionDigits - 2), 'P', Math.Max(0, fractionDigits - 2), name, info);

                    if (!everyFormat)
                        continue;

                    Check(value, mantissa, exponent, string.Empty, 'G', -1, name, info);

                    foreach (int decimals in new[] { fractionDigits - 1, fractionDigits - (digits / 2), fractionDigits - digits, fractionDigits - digits - 1, 0, 2 })
                    {
                        if (decimals < 0)
                            continue;

                        Check(value, mantissa, exponent, "F" + decimals, 'F', decimals, name, info);
                        Check(value, mantissa, exponent, "N" + decimals, 'N', decimals, name, info);
                        Check(value, mantissa, exponent, "C" + decimals, 'C', decimals, name, info);
                        Check(value, mantissa, exponent, "P" + decimals, 'P', decimals, name, info);
                    }

                    Check(value, mantissa, exponent, "F", 'F', info.NumberDecimalDigits, name, info);
                    Check(value, mantissa, exponent, "C", 'C', info.CurrencyDecimalDigits, name, info);
                    Check(value, mantissa, exponent, "P", 'P', info.PercentDecimalDigits, name, info);
                }
            }
        }

        void Check(BigDecimal value, BigInteger mantissa, int exponent, string format, char style, int decimals, string name, NumberFormatInfo info)
        {
            string expected = DigitStringOracle.Decimal(mantissa, exponent, style, decimals, info);
            string actual = value.ToString(format, info);
            failures.Check(actual == expected, () => $"'{format}' {name} of {mantissa}E{exponent}: expected '{Trim(expected)}', actual '{Trim(actual)}'");
        }
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void TensOfMillionsOfZerosAreWrittenPromptly()
    {
        // Values that are below the digit limit, so nothing but the time it takes to write their output bounds them.
        CheckPadded(new BigDecimal(1, -30000000), "G", Invariant, "0.", 29999999, "1", string.Empty);
        CheckPadded(new BigDecimal(-123, -50000000), null, Invariant, "-0.", 49999997, "123", string.Empty);
        CheckPadded(new BigDecimal(-123, -50000000), "F50000003", Invariant, "-0.", 49999997, "123000", string.Empty);
        CheckPadded(new BigDecimal(-7, -40000000), "N40000000", FormattingTestData.Weird, "(0<d>", 39999999, "7", ")");
        CheckPadded(new BigDecimal(-7, -40000000), "C40000000", FormattingTestData.Euro, "−0,", 39999999, "7", " €");
        CheckPadded(new BigDecimal(9, -40000000), "P39999998", FormattingTestData.Trailing, "% 0.", 39999997, "9", string.Empty);

        // Rounding to fewer decimals is decided from the mantissa digits.
        CheckPadded(new BigDecimal(5, -30000001), "F30000000", Invariant, "0.", 29999999, "1", string.Empty);
        CheckPadded(new BigDecimal(-4, -30000001), "F30000000", Invariant, "0.", 30000000, string.Empty, string.Empty);
        CheckPadded(new BigDecimal(5, -30000002), "N30000000", Invariant, "0.", 30000000, string.Empty, string.Empty);
        CheckPadded(new BigDecimal(-96, -30000001), "F29999999", Invariant, "-0.", 29999998, "1", string.Empty);

        // Zeros on both sides of the decimal point.
        var value = new BigDecimal(BigInteger.Parse("100000000000000000000000000001", Invariant), -20000000);
        var stopwatch = Stopwatch.StartNew();
        string s = value.ToString("F20000002", Invariant);
        stopwatch.Stop();

        Assert.AreEqual(2 + 20000002, s.Length);
        Assert.IsTrue(s.StartsWith("0." + new string('0', 19999970) + "1" + new string('0', 28) + "100", StringComparison.Ordinal));
        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"took {stopwatch.ElapsedMilliseconds} ms");
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void TryFormatDecidesFromTheLengthForTinyValues()
    {
        // 1E-700000000 has more fractional digits than a BigInteger can hold on .NET 9+, but its decimal form only pads zeros so it fits in a string.
        var value = new BigDecimal(-3, -700000000);
        var stopwatch = Stopwatch.StartNew();

        foreach (string format in new[] { "G", "F700000000", "N700000001", "C700000000", "P699999998" })
        {
            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                Assert.IsFalse(value.TryFormat(new char[100], out int written, format.AsSpan(), info), $"{format} {name}");
                Assert.AreEqual(0, written, $"{format} {name}");
            }
        }

        // The whole decimal form of the smallest values is longer than a string can be.
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(1, int.MinValue).ToString());
        Assert.ThrowsExactly<OverflowException>(() => value.ToString("F1073741790", Invariant));
        Assert.AreEqual("0.00", value.ToString("F2", Invariant));
        Assert.AreEqual("-3E-700000000", value.ToString("G2", Invariant));

        stopwatch.Stop();
        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"took {stopwatch.ElapsedMilliseconds} ms");
    }

    private static void CheckPadded(BigDecimal value, string? format, IFormatProvider info, string prefix, int zeros, string digits, string suffix)
    {
        string context = $"{value.ToString("R", Invariant)} '{format}'";
        var stopwatch = Stopwatch.StartNew();
        string s = value.ToString(format, info);
        stopwatch.Stop();

        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"{context} took {stopwatch.ElapsedMilliseconds} ms");
        Assert.AreEqual(prefix.Length + zeros + digits.Length + suffix.Length, s.Length, context);
        Assert.IsTrue(s.StartsWith(prefix, StringComparison.Ordinal), context);
        Assert.IsTrue(s.EndsWith(digits + suffix, StringComparison.Ordinal), context);
        Assert.AreEqual(-1, s.IndexOfAny(['1', '2', '3', '4', '5', '6', '7', '8', '9'], prefix.Length, zeros), context);

        char[] exact = new char[s.Length];
        Assert.IsTrue(value.TryFormat(exact, out int written, format.AsSpan(), info) && written == s.Length && s.AsSpan().SequenceEqual(exact), context);
    }

    private static string Trim(string s) => s.Length <= 200 ? s : $"{s.Substring(0, 100)}...{s.Substring(s.Length - 100)} ({s.Length} chars)";
}
