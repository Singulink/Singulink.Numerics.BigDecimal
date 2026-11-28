using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that every representable value can be formatted in scientific notation ("E", "G" with a precision) and with "R", including values at both ends of
/// the exponent range whose rounded scientific exponent is outside the <see langword="int"/> range (i.e. 12E+2147483647 is 1.2E+2147483648 and "E0" rounds
/// it to 1E+2147483648). The expected output is built by <see cref="DigitStringOracle"/>, which works on digit strings with a <see langword="long"/>
/// exponent.
/// </summary>
[PrefixTestClass]
public class ExtremeExponentFormattingTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly int[] Decimals = [0, 1, 2, 3, 5, 6, 10, 30, 100];

    private static readonly int[] Precisions = [1, 2, 3, 4, 5, 6, 7, 10, 15, 30, 100];

    [TestMethod]
    public void ExtremeValuesMatchOracle()
    {
        var generator = new Oracle.ValueGenerator(80);
        var failures = new Oracle.Failures();
        var mantissas = new List<BigInteger> { 1, 5, 9, 12, 15, 95, 99, 123, 999, 9995, 123456789, 99999999999 };

        // 9.99...9 and 9.99...95 patterns of various lengths round up into a new digit, as do random mantissas starting with nines.
        for (int digits = 2; digits <= 40; digits += 7)
        {
            mantissas.Add(Oracle.Pow10(digits) - 1);
            mantissas.Add(((Oracle.Pow10(digits) - 1) * 10) + 5);
            mantissas.Add(BigInteger.Parse("99999" + generator.NextDigits(digits).ToString(Invariant), Invariant));
        }

        for (int i = 0; i < 10; i++)
            mantissas.Add(BigInteger.Abs(generator.NextMantissa(60)) + 1);

        foreach (var magnitude in mantissas)
        {
            var (normalized, _) = Oracle.Normalize(magnitude, 0);
            int precision = Oracle.DigitCount(normalized);

            foreach (var mantissa in new[] { normalized, -normalized })
            {
                // The largest exponents, the smallest exponents and the smallest exponents that put the digits just above and below 1E-2147483648.
                long[] exponents = [
                    int.MaxValue,
                    int.MaxValue - 1,
                    int.MaxValue - precision,
                    int.MinValue,
                    int.MinValue + 1,
                    int.MinValue + precision,
                    (long)int.MinValue + precision - 1,
                ];

                foreach (long exponent in exponents)
                {
                    if (exponent is < int.MinValue or > int.MaxValue)
                        continue;

                    var value = new BigDecimal(mantissa, (int)exponent);
                    CheckAll(value, mantissa, exponent, failures);
                }
            }
        }

        failures.AssertNone(10000);
    }

    [TestMethod]
    public void CarriesIntoANewDigitAtTheExtremes()
    {
        // 9.99E+2147483649 rounds up to 1.00E+2147483650 and 9.99E-2147483646 to 1.00E-2147483645.
        var largest = new BigDecimal(999, int.MaxValue);
        var smallest = new BigDecimal(-999, int.MinValue);

        Assert.AreEqual("1.0E+2147483650", largest.ToString("E1", Invariant));
        Assert.AreEqual("1E+2147483650", largest.ToString("E0", Invariant));
        Assert.AreEqual("9.99E+2147483649", largest.ToString("E2", Invariant));
        Assert.AreEqual("1E+2147483650", largest.ToString("G2", Invariant));
        Assert.AreEqual("9.99E+2147483649", largest.ToString("G3", Invariant));
        Assert.AreEqual("999E2147483647", largest.ToString("R", Invariant));

        Assert.AreEqual("-1.0E-2147483645", smallest.ToString("E1", Invariant));
        Assert.AreEqual("-1e-2147483645", smallest.ToString("g1", Invariant));
        Assert.AreEqual("-9.990e-2147483646", smallest.ToString("e3", Invariant));
        Assert.AreEqual("-999E-2147483648", smallest.ToString("R", Invariant));

        // The reported case: 1.2E+2147483648 with no decimals, and the smallest value.
        Assert.AreEqual("1E+2147483648", new BigDecimal(12, int.MaxValue).ToString("E0", Invariant));
        Assert.AreEqual("1E+2147483648", new BigDecimal(12, int.MaxValue).ToString("G1", Invariant));
        Assert.AreEqual("1E-2147483648", new BigDecimal(1, int.MinValue).ToString("E0", Invariant));
        Assert.AreEqual("1.000000E-2147483648", new BigDecimal(1, int.MinValue).ToString("E", Invariant));
        Assert.AreEqual("-1E-2147483648", new BigDecimal(-1, int.MinValue).ToString("G7", Invariant));
    }

    [TestMethod]
    public void TryFormatMatchesToStringAtTheExtremes()
    {
        var value = new BigDecimal(BigInteger.Parse("-98765432109876543219", Invariant), int.MaxValue);

        foreach (var (name, info) in FormattingTestData.FormatInfos)
        {
            foreach (string format in new[] { "E0", "E", "E25", "e3", "G1", "G5", "G25", "R" })
            {
                string expected = value.ToString(format, info);
                char[] exact = new char[expected.Length];

                Assert.IsTrue(value.TryFormat(exact, out int written, format.AsSpan(), info) && written == expected.Length && new string(exact) == expected, $"{format} {name}");
                Assert.IsFalse(value.TryFormat(exact.AsSpan(1), out written, format.AsSpan(), info), $"{format} {name}");
                Assert.AreEqual(0, written, $"{format} {name}");
            }
        }
    }

    private static void CheckAll(BigDecimal value, BigInteger mantissa, long exponent, Oracle.Failures failures)
    {
        string r = DigitStringOracle.RoundTrip(mantissa, exponent);
        failures.Check(value.ToString("R", Invariant) == r, () => $"R of {r}: actual '{value.ToString("R", Invariant)}'");

        foreach (var (name, info) in FormattingTestData.FormatInfos)
        {
            foreach (int decimals in Decimals)
            {
                foreach (char specifier in new[] { 'E', 'e' })
                {
                    string format = specifier + decimals.ToString(Invariant);
                    Check(format, DigitStringOracle.Exponential(mantissa, exponent, decimals, specifier, 3, info));
                }
            }

            Check("E", DigitStringOracle.Exponential(mantissa, exponent, 6, 'E', 3, info));

            foreach (int precision in Precisions)
            {
                Check("G" + precision.ToString(Invariant), DigitStringOracle.General(mantissa, exponent, precision, 'E', info));
                Check("g" + precision.ToString(Invariant), DigitStringOracle.General(mantissa, exponent, precision, 'e', info));
            }

            void Check(string format, string expected)
            {
                string actual;

                try
                {
                    actual = value.ToString(format, info);
                }
                catch (Exception ex)
                {
                    actual = ex.GetType().Name;
                }

                failures.Check(actual == expected, () => $"'{format}' {name} of {r}: expected '{expected}', actual '{actual}'");
            }
        }
    }
}
