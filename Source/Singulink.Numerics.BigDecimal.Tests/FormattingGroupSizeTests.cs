using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests group separator placement for the group size arrays that <see cref="NumberFormatInfo"/> allows (empty, terminated by a zero, repeating last size,
/// sizes from one to nine) against <see cref="decimal"/> formatting, and against the digit string oracle for whole parts that are too long for a <see
/// cref="decimal"/>.
/// </summary>
/// <remarks>
/// <para>
/// The formatter counts and inserts the group separators itself, and a grouping loop that misses the zero terminator never ends, so every test has a
/// tight timeout that turns a hang into a fast failure.
/// </para>
/// <para>
/// <see cref="decimal"/> formatting writes no separators for an empty group size array on .NET Framework 4.8, .NET 8 and .NET 11 (checked with a separate
/// program), so it is the oracle for that case too. It is <see cref="BigInteger"/> formatting on .NET 8 that throws <see cref="IndexOutOfRangeException"/>
/// for an empty array once the value has 20 or more digits, which is how 3.6.0 (that formatted the mantissa with it) failed for these values.
/// </para>
/// </remarks>
[PrefixTestClass]
public class FormattingGroupSizeTests
{
    private const int TestTimeout = 5000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly int[][] GroupSizes = [
        [],
        [0],
        [3],
        [3, 2],
        [3, 2, 0],
        [3, 0],
        [1],
        [9],
        [1, 2, 3, 4],
        [2, 0],
    ];

    private static readonly string[] Separators = [
        string.Empty,
        "'",
        "<sep>",
    ];

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void WholeDigitCountsMatchDecimal()
    {
        var failures = new Oracle.Failures();
        int decimalCases = 0;
        int oracleCases = 0;

        foreach (int[] sizes in GroupSizes)
        {
            foreach (string separator in Separators)
            {
                var info = CreateInfo(sizes, separator);
                string context = $"sizes [{string.Join(",", sizes)}] separator '{separator}'";

                // Every whole digit count from 1 to 40 hits each group boundary and each multiple of the repeating size: the digits are distinct from their
                // neighbors so that a misplaced separator changes the output.
                for (int wholeDigits = 1; wholeDigits <= 40; wholeDigits++)
                {
                    var whole = GetDigits(wholeDigits);

                    foreach (var sign in new[] { BigInteger.One, BigInteger.MinusOne })
                    {
                        // N0 and C0 of the integer, N2 and C2 with two decimals, P0 and P1 of the value that is multiplied into that many whole digits,
                        // and N0 of a value that rounds up into one more whole digit (99...9.5).
                        var nines = Oracle.Pow10(wholeDigits) - 1;

                        (string Format, BigInteger Mantissa, int Exponent)[] cases = [
                            ("N0", whole, 0),
                            ("C0", whole, 0),
                            ("N2", (whole * 100) + 25, -2),
                            ("C2", (whole * 100) + 75, -2),
                            ("P0", whole, -2),
                            ("P1", (whole * 10) + 3, -3),
                            ("N0", (nines * 10) + 5, -1),
                            ("C0", (nines * 10) + 5, -1),
                        ];

                        foreach (var (format, mantissa, exponent) in cases)
                        {
                            var (m, e) = Oracle.Normalize(sign * mantissa, exponent);
                            var value = new BigDecimal(m, e);
                            char style = format[0];
                            string oracle = DigitStringOracle.Decimal(m, e, style, format[1] - '0', info);

                            if (IsDecimal(m, e))
                            {
                                // The oracle is checked against decimal where both apply, so it can be trusted for the longer whole parts.
                                var (_, d) = FormattingParity.Create(m, e);
                                string expected = d.ToString(format, info);
                                failures.Check(oracle == expected, () => $"{context}: oracle '{format}' of {d}: decimal '{expected}', oracle '{oracle}'");
                                FormattingParity.Check(failures, value, format, info, expected, context);
                                decimalCases++;
                            }
                            else
                            {
                                FormattingParity.Check(failures, value, format, info, oracle, context);
                                oracleCases++;
                            }
                        }
                    }
                }
            }
        }

        failures.AssertNone();
        Assert.IsTrue(decimalCases > 3000 && oracleCases > 1000, $"{decimalCases} cases compared with decimal and {oracleCases} with the oracle");
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void HugePaddedZerosMatchOracle()
    {
        // Thousands of zeros are padded (and grouped in repeated blocks) without building the integer.
        var failures = new Oracle.Failures();
        BigInteger[] mantissas = [1, -7, 12, -123, 99999, -1234567];
        int[] exponents = [997, 1000, 1001, 2999, 4096, 5003];
        string[] formats = ["N0", "N2", "C", "C0", "P", "P0"];

        foreach (int[] sizes in GroupSizes)
        {
            foreach (string separator in Separators)
            {
                var info = CreateInfo(sizes, separator);
                string context = $"sizes [{string.Join(",", sizes)}] separator '{separator}'";

                foreach (var mantissa in mantissas)
                {
                    foreach (int exponent in exponents)
                    {
                        var value = new BigDecimal(mantissa, exponent);

                        foreach (string format in formats)
                        {
                            int decimals = format.Length > 1 ? format[1] - '0' : format[0] is 'C' ? info.CurrencyDecimalDigits : info.PercentDecimalDigits;
                            string expected = DigitStringOracle.Decimal(mantissa, exponent, format[0], decimals, info);
                            FormattingParity.Check(failures, value, format, info, expected, context);
                        }
                    }
                }
            }
        }

        failures.AssertNone(GroupSizes.Length * Separators.Length * mantissas.Length * exponents.Length * formats.Length * 5);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void ExamplesOfEachGroupSizeArray()
    {
        // Stated from the documented rules: sizes are counted from the last whole digit, the last size repeats and a zero ends the grouping.
        (int[] Sizes, string Expected)[] cases = [
            ([], "1234567890123"),
            ([0], "1234567890123"),
            ([3], "1,234,567,890,123"),
            ([3, 2], "12,34,56,78,90,123"),
            ([3, 2, 0], "12345678,90,123"),
            ([3, 0], "1234567890,123"),
            ([1], "1,2,3,4,5,6,7,8,9,0,1,2,3"),
            ([9], "1234,567890123"),
            ([1, 2, 3, 4], "123,4567,890,12,3"),
            ([2, 0], "12345678901,23"),
        ];

        var value = new BigDecimal(1234567890123, 0);

        foreach (var (sizes, expected) in cases)
        {
            var info = CreateInfo(sizes, ",");
            string context = $"[{string.Join(",", sizes)}]";

            Assert.AreEqual(expected, 1234567890123m.ToString("N0", info), $"decimal {context}");
            Assert.AreEqual(expected, value.ToString("N0", info), context);
            Assert.AreEqual(expected + ".00", value.ToString("N2", info), context);
            Assert.AreEqual("\u00A4" + expected, value.ToString("C0", info), context);
            Assert.AreEqual("-" + expected + " %", new BigDecimal(-1234567890123, -2).ToString("P0", info), context);
        }
    }

    private static NumberFormatInfo CreateInfo(int[] sizes, string separator)
    {
        var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        info.NumberGroupSizes = sizes;
        info.CurrencyGroupSizes = sizes;
        info.PercentGroupSizes = sizes;
        info.NumberGroupSeparator = separator;
        info.CurrencyGroupSeparator = separator;
        info.PercentGroupSeparator = separator;
        return info;
    }

    /// <summary>
    /// Gets a number with the given count of digits that cycle through 1 to 9 and 0, so no digit equals its neighbors.
    /// </summary>
    private static BigInteger GetDigits(int count)
    {
        var builder = new StringBuilder(count);

        for (int i = 0; i < count; i++)
            builder.Append((char)('0' + ((i + 1) % 10)));

        return BigInteger.Parse(builder.ToString(), Invariant);
    }

    private static bool IsDecimal(BigInteger mantissa, int exponent)
    {
        return exponent >= -DecimalOracle.MaxScale && BigInteger.Abs(mantissa) * Oracle.Pow10(Math.Max(0, exponent)) <= DecimalOracle.MaxCoefficient;
    }
}
