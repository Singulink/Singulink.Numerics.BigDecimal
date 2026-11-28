using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Regression tests for mantissas whose digits Singulink.Numerics.BigIntegerExtensions 2.4.1 over-counts by one on .NET Framework (the netstandard2.0
/// build): long runs of nines such as 10^964 - 1. The formatter sizes and slices its output by the precision of the value, so with the wrong count it throws
/// <see cref="ArgumentOutOfRangeException"/> for "G", "F2", "N0", "C" and "P", writes "--9999..." for negative values and embeds "\0" in the "R" and "E"
/// output.
/// </summary>
/// <remarks>
/// The tests are inconclusive until the referenced package has the fix (see <see cref="FormattingDependencyGuard"/>). The expected digits are known by
/// construction (n nines, or n - 3 nines followed by 899) and the expected strings come from the digit string oracle, which gets the digits from the
/// runtime's <see cref="BigInteger"/> formatting.
/// </remarks>
[PrefixTestClass]
public class FormattingDigitCountRegressionTests
{
    private const int TestTimeout = 20000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Digit counts for which 2.4.1 returns one too many for 10^n - 1 (and the values below it that start with 15 or more nines).
    private static readonly int[] Lengths = [964, 3749, 4095, 7158, 7196, 7498, 7885, 8149, 8187];

    private static readonly int[] Exponents = [0, -2, 3];

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void LongRunsOfNinesFormatCorrectly()
    {
        FormattingDependencyGuard.RequireDigitCountFix();

        var failures = new Oracle.Failures();
        var info = NumberFormatInfo.InvariantInfo;

        foreach (int length in Lengths)
        {
            foreach (string digits in new[] { new string('9', length), new string('9', length - 3) + "899" })
            {
                var magnitude = BigInteger.Parse(digits, Invariant);

                foreach (var mantissa in new[] { magnitude, -magnitude })
                {
                    foreach (int exponent in Exponents)
                    {
                        var value = new BigDecimal(mantissa, exponent);
                        string context = $"{(mantissa.Sign < 0 ? "-" : string.Empty)}{digits.Substring(digits.Length - 3)} ({length} digits) E{exponent}";

                        failures.Check(value.Precision == length, () => $"{context}: precision {value.Precision}");

                        (string Format, string Expected)[] cases = [
                            ("G", DigitStringOracle.Decimal(mantissa, exponent, 'G', -1, info)),
                            ("F0", DigitStringOracle.Decimal(mantissa, exponent, 'F', 0, info)),
                            ("F2", DigitStringOracle.Decimal(mantissa, exponent, 'F', 2, info)),
                            ("N0", DigitStringOracle.Decimal(mantissa, exponent, 'N', 0, info)),
                            ("C", DigitStringOracle.Decimal(mantissa, exponent, 'C', info.CurrencyDecimalDigits, info)),
                            ("P", DigitStringOracle.Decimal(mantissa, exponent, 'P', info.PercentDecimalDigits, info)),
                            ("R", DigitStringOracle.RoundTrip(mantissa, exponent)),
                            ("E", DigitStringOracle.Exponential(mantissa, exponent, 6, 'E', 3, info)),
                            ("E10", DigitStringOracle.Exponential(mantissa, exponent, 10, 'E', 3, info)),
                            ("E" + (length + 6), DigitStringOracle.Exponential(mantissa, exponent, length + 6, 'E', 3, info)),
                        ];

                        // ToString and TryFormat into an exactly sized destination. Exceptions are collected as failures so that a regression reports every
                        // case it breaks.
                        foreach (var (format, expected) in cases)
                        {
                            try
                            {
                                string actual = value.ToString(format, info);
                                failures.Check(actual == expected, () => $"{context}: '{format}' expected '{Trim(expected)}', actual '{Trim(actual)}'");

                                char[] exact = new char[expected.Length];
                                bool success = value.TryFormat(exact, out int written, format.AsSpan(), info);
                                failures.Check(success && written == exact.Length && new string(exact) == expected, () => $"{context}: exact TryFormat '{format}'");
                            }
                            catch (Exception ex)
                            {
                                failures.Add($"{context}: '{format}' threw {ex.GetType().Name}");
                            }
                        }

                        // The default format of the current culture (invariant in this test project).
                        string full = DigitStringOracle.Decimal(mantissa, exponent, 'G', -1, NumberFormatInfo.CurrentInfo);

                        try
                        {
                            string actual = value.ToString();
                            failures.Check(actual == full, () => $"{context}: ToString() expected '{full}', actual '{actual}'");
                        }
                        catch (Exception ex)
                        {
                            failures.Add($"{context}: ToString() threw {ex.GetType().Name}");
                        }
                    }
                }
            }
        }

        failures.AssertNone(Lengths.Length * 2 * 2 * Exponents.Length * 22);
    }

    /// <summary>
    /// Shortens long strings for failure messages, showing where they start and end (i.e. a doubled sign or a trailing "\0").
    /// </summary>
    private static string Trim(string s)
    {
        s = FormattingParity.Escape(s);
        return s.Length <= 80 ? s : $"{s.Substring(0, 30)}...{s.Substring(s.Length - 30)} ({s.Length} chars)";
    }

    [TestMethod]
    public void ExpectedStringsAreBuiltFromTheDigits()
    {
        // The oracle output for the shortest case, stated from the construction of the value: 964 nines with two of them after the decimal point. This does
        // not depend on the digit count of the library, so it is not guarded.
        string nines = new('9', 964);
        var mantissa = -BigInteger.Parse(nines, Invariant);
        var info = NumberFormatInfo.InvariantInfo;

        Assert.AreEqual("-" + nines.Substring(0, 962) + ".99", DigitStringOracle.Decimal(mantissa, -2, 'G', -1, info));
        Assert.AreEqual("-" + nines.Substring(0, 962) + ".99", DigitStringOracle.Decimal(mantissa, -2, 'F', 2, info));
        Assert.AreEqual("-1" + new string('0', 962), DigitStringOracle.Decimal(mantissa, -2, 'F', 0, info));
        Assert.AreEqual("-1.000000E+962", DigitStringOracle.Exponential(mantissa, -2, 6, 'E', 3, info));
        Assert.AreEqual("-9." + nines.Substring(1) + "000000E+961", DigitStringOracle.Exponential(mantissa, -2, 969, 'E', 3, info));
        Assert.AreEqual("-" + nines + "E-2", DigitStringOracle.RoundTrip(mantissa, -2));
    }
}
