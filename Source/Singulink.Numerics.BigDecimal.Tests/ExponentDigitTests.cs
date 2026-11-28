using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that the scientific notation exponents of the "E" and "G" formats have a sign and only the digits the exponent needs (no zero padding, unlike the
/// standard .NET numeric types), and the helper that removes the zero padding from the output of the standard types for the comparisons of the other tests.
/// </summary>
[PrefixTestClass]
public class ExponentDigitTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 1.5 times ten to the power of the scientific exponent (1 for the smallest exponent, since 15E-2147483649 does not exist), with the invariant "E2" and
    // "G3" output. "G3" is in decimal form for the exponents close to zero.
    private static readonly (BigInteger Mantissa, int Exponent, string E2, string G3)[] Pins = [
        (15, -1, "1.50E+0", "1.5"),
        (15, 0, "1.50E+1", "15"),
        (15, -2, "1.50E-1", "0.15"),
        (15, 8, "1.50E+9", "1.5E+9"),
        (15, -10, "1.50E-9", "1.5E-9"),
        (15, 9, "1.50E+10", "1.5E+10"),
        (15, -11, "1.50E-10", "1.5E-10"),
        (15, 98, "1.50E+99", "1.5E+99"),
        (15, -100, "1.50E-99", "1.5E-99"),
        (15, 99, "1.50E+100", "1.5E+100"),
        (15, -101, "1.50E-100", "1.5E-100"),
        (15, 998, "1.50E+999", "1.5E+999"),
        (15, -1000, "1.50E-999", "1.5E-999"),
        (15, 999, "1.50E+1000", "1.5E+1000"),
        (15, -1001, "1.50E-1000", "1.5E-1000"),
        (15, int.MaxValue - 1, "1.50E+2147483647", "1.5E+2147483647"),
        (15, int.MaxValue, "1.50E+2147483648", "1.5E+2147483648"),
        (15, int.MinValue, "1.50E-2147483647", "1.5E-2147483647"),
        (1, int.MinValue, "1.00E-2147483648", "1E-2147483648"),
    ];

    [TestMethod]
    public void ExponentsHaveNoLeadingZeros()
    {
        var custom = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        custom.NegativeSign = "~";
        custom.PositiveSign = "plus";
        custom.NumberDecimalSeparator = ",";
        custom.NumberGroupSeparator = ".";

        foreach (var (mantissa, exponent, e2, g3) in Pins)
        {
            foreach (bool negative in new[] { false, true })
            {
                var value = new BigDecimal(negative ? -mantissa : mantissa, exponent);

                // Parsing does not accept exponents beyond the int range (1.5E+2147483648).
                bool parses = exponent < int.MaxValue;

                foreach (var info in new[] { NumberFormatInfo.InvariantInfo, custom })
                {
                    Check(value, "E2", info, Localize(e2, negative, info), parses);
                    Check(value, "e2", info, Localize(e2.ToLowerInvariant(), negative, info), parses);
                    Check(value, "G3", info, Localize(g3, negative, info), parses);
                    Check(value, "g3", info, Localize(g3.ToLowerInvariant(), negative, info), parses);
                }
            }
        }

        // The exponent of zero, and of the default precision of "E".
        Assert.AreEqual("0.000000E+0", BigDecimal.Zero.ToString("E", Invariant));
        Assert.AreEqual("0e+0", BigDecimal.Zero.ToString("e0", Invariant));
        Assert.AreEqual("~1,000000eplus0", BigDecimal.MinusOne.ToString("e", custom));
        Assert.AreEqual("1.000000E-1", new BigDecimal(1, -1).ToString("E", Invariant));
        Assert.AreEqual("9.900000E+1", new BigDecimal(99, 0).ToString("E", Invariant));

        // Rounding that carries into a new digit can add an exponent digit.
        Assert.AreEqual("1.0E+10", new BigDecimal(9999, 6).ToString("E1", Invariant));
        Assert.AreEqual("1E+100", new BigDecimal(995, 97).ToString("G2", Invariant));
        Assert.AreEqual("1,0e~9", new BigDecimal(9999, -13).ToString("e1", custom));

        static void Check(BigDecimal value, string format, NumberFormatInfo info, string expected, bool parses)
        {
            string context = $"'{format}' of {value.ToString("R", Invariant)} with {info.PositiveSign}/{info.NegativeSign}";
            Assert.AreEqual(expected, value.ToString(format, info), context);

            char[] exact = new char[expected.Length];
            Assert.IsTrue(value.TryFormat(exact, out int written, format.AsSpan(), info), context);
            Assert.AreEqual(expected.Length, written, context);
            Assert.AreEqual(expected, new string(exact), context);

            char[] oversized = new char[expected.Length + 10];
            Assert.IsTrue(value.TryFormat(oversized, out written, format.AsSpan(), info), context);
            Assert.AreEqual(expected, new string(oversized, 0, written), context);

            Assert.IsFalse(value.TryFormat(new char[expected.Length - 1], out written, format.AsSpan(), info), context);
            Assert.AreEqual(0, written, context);

            // The output parses back to the value (both formats are exact for 1.5 and 1).
            if (parses)
                Assert.AreEqual(value, BigDecimal.Parse(expected, NumberStyles.Float, info), context);
        }

        // Applies the signs and the decimal separator of the format info to invariant output.
        static string Localize(string s, bool negative, NumberFormatInfo info)
        {
            int index = s.IndexOfAny(['E', 'e']);
            string number = (index < 0 ? s : s.Substring(0, index)).Replace(".", info.NumberDecimalSeparator);

            if (index >= 0)
                number += s[index] + (s[index + 1] is '-' ? info.NegativeSign : info.PositiveSign) + s.Substring(index + 2);

            return negative ? info.NegativeSign + number : number;
        }
    }

    [TestMethod]
    public void OutputParsesBackToTheRoundedValue()
    {
        var generator = new Oracle.ValueGenerator(90);
        var custom = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        custom.NegativeSign = "−";
        custom.PositiveSign = "plus";
        custom.NumberDecimalSeparator = ",";
        custom.NumberGroupSeparator = ".";

        int[] precisions = [0, 1, 2, 5, 17, 40];

        for (int i = 0; i < 400; i++)
        {
            // Exponents of every length, from one digit to the extremes of the range.
            int exponentDigits = generator.Random.Next(1, 11);
            long exponent = (long)(generator.Random.NextDouble() * Math.Pow(10, exponentDigits));
            exponent = Math.Max(int.MinValue + 60, Math.Min(int.MaxValue - 60, i % 2 is 0 ? exponent : -exponent));
            var value = new BigDecimal(generator.NextMantissa(50), (int)exponent);

            foreach (var info in new[] { NumberFormatInfo.InvariantInfo, custom })
            {
                foreach (int precision in precisions)
                {
                    foreach (string specifier in new[] { "E", "e", "G", "g" })
                    {
                        // "G0" is the full decimal form, so "G" starts at one digit.
                        int digits = specifier is "E" or "e" ? precision + 1 : Math.Max(1, precision);
                        string format = specifier + (specifier is "E" or "e" ? precision : digits).ToString(Invariant);
                        string s = value.ToString(format, info);
                        var expected = BigDecimal.RoundToPrecision(value, digits, RoundingMode.MidpointAwayFromZero);

                        Assert.AreEqual(expected, BigDecimal.Parse(s, NumberStyles.Float, info), $"'{format}' of {value.ToString("R", Invariant)}: '{s}'");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void PaddingIsRemovedFromStandardTypeOutput()
    {
        var invariant = NumberFormatInfo.InvariantInfo;

        Assert.AreEqual("1.234560E+3", FormattingParity.FormatLikeBigDecimal(1234.56m, "E", invariant));
        Assert.AreEqual("1.23e-3", FormattingParity.FormatLikeBigDecimal(0.00123m, "e2", invariant));
        Assert.AreEqual("-1.5E+10", FormattingParity.FormatLikeBigDecimal(-1.5e10, "G2", invariant));
        Assert.AreEqual("1E-5", FormattingParity.FormatLikeBigDecimal(0.00001, "G", invariant));
        Assert.AreEqual("1.00E+300", FormattingParity.FormatLikeBigDecimal(1e300, "E2", invariant));

        // An exponent of zero keeps one zero.
        Assert.AreEqual("0.00E+0", FormattingParity.FormatLikeBigDecimal(0m, "E2", invariant));
        Assert.AreEqual("-1E+0", FormattingParity.FormatLikeBigDecimal(-1m, "E0", invariant));

        // Output without an exponent is unchanged, even if the symbols contain an E.
        var symbols = (NumberFormatInfo)invariant.Clone();
        symbols.CurrencySymbol = "E+00";
        symbols.NaNSymbol = "E+000";
        Assert.AreEqual("E+001.50", FormattingParity.FormatLikeBigDecimal(1.5m, "C", symbols));
        Assert.AreEqual("1.5", FormattingParity.FormatLikeBigDecimal(1.5m, "G", symbols));
        Assert.AreEqual("E+000", FormattingParity.FormatLikeBigDecimal(double.NaN, "E", symbols));

        // Signs that contain digits or the letter E, multi-character signs and lowercase exponents. The result is what BigDecimal writes.
        (NumberFormatInfo Info, decimal Value, string Format, string Expected)[] cases = [
            (CreateInfo("-1", "+0"), 1.5m, "e2", "1.50e+00"),
            (CreateInfo("-1", "+0"), -0.004m, "E1", "-14.0E-13"),
            (CreateInfo("-1", "+0"), 1234m, "E0", "1E+03"),
            (CreateInfo("<NEG>", "<POS>"), -1234.5m, "E2", "<NEG>1.23E<POS>3"),
            (CreateInfo("<NEG>", "<POS>"), 0.0001m, "e0", "1e<NEG>4"),
            (CreateInfo("E-", "E+"), -12345m, "E1", "E-1.2EE+4"),
            (CreateInfo("؜-", "+"), -0.5m, "E3", "؜-5.000E؜-1"),
            (CreateInfo("-", "+100"), 1e20m, "E0", "1E+10020"),
        ];

        foreach (var (info, value, format, expected) in cases)
        {
            string context = $"'{format}' of {value} with {info.PositiveSign}/{info.NegativeSign}";
            Assert.AreEqual(expected, FormattingParity.FormatLikeBigDecimal(value, format, info), context);
            Assert.AreEqual(expected, ((BigDecimal)value).ToString(format, info), context);
        }

        // Output that does not end with the exponent of the value is an error, not passed through.
        Assert.ThrowsExactly<InvalidOperationException>(() => FormattingParity.ToBigDecimalExponent("1.5E+5", 1.5m, "E", invariant));
        Assert.ThrowsExactly<InvalidOperationException>(() => FormattingParity.ToBigDecimalExponent("1.500000E+000", 1.5m, "E", CreateInfo("-", "p")));

        static NumberFormatInfo CreateInfo(string negativeSign, string positiveSign)
        {
            var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
            info.NegativeSign = negativeSign;
            info.PositiveSign = positiveSign;
            return info;
        }
    }
}
