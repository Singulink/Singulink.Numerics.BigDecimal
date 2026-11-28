using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests formatting against <see cref="decimal"/> formatting for random values and against independently built strings for values and precisions beyond
/// the range of <see cref="decimal"/>.
/// </summary>
[PrefixTestClass]
public class FormattingOracleTests
{
    // The format infos include zero terminated group sizes, which a grouping loop that misses the terminator never finishes, so a hang fails fast.
    private const int TestTimeout = 10000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void RandomValuesMatchDecimal()
    {
        var generator = new Oracle.ValueGenerator(60);
        var failures = new Oracle.Failures();
        char[] buffer = new char[512];
        int cases = 0;

        for (int i = 0; i < 600; i++)
        {
            // Normalized decimals (no trailing zeros in the scale, so that the "G" output matches) with up to 28 digits and scales from 0 to 28.
            var mantissa = generator.NextMantissa(28);
            int scale = generator.Random.Next(0, 29);

            if (Oracle.DigitCount(mantissa) > 28 || (Oracle.DigitCount(mantissa) is 28 && scale is 0))
                continue;

            // The decimal is built from the bits of the mantissa, so that the oracle does not depend on the formatting under test.
            var value = new BigDecimal(mantissa, -scale);
            var (normalized, exponent) = Oracle.Normalize(mantissa, -scale);
            var coefficient = BigInteger.Abs(normalized) * Oracle.Pow10(Math.Max(0, exponent));
            decimal d = DecimalOracle.Create(coefficient, normalized.Sign < 0, Math.Max(0, -exponent));
            cases++;

            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                foreach (string format in FormattingTestData.DecimalParityFormats)
                {
                    string expected = d.ToString(format, info);
                    failures.Check(value.ToString(format, info) == expected, () => $"{d} '{format}' {name}: expected '{expected}', actual '{value.ToString(format, info)}'");
                    failures.Check(value.TryFormat(buffer, out int written, format.AsSpan(), info) && new string(buffer, 0, written) == expected, () => $"TryFormat {d} '{format}' {name}");
                }
            }
        }

        failures.AssertNone();
        Assert.IsTrue(cases > 500, $"only {cases} values were compared");
    }

    [TestMethod]
    public void FixedPointAndNumberMatchOracle()
    {
        var generator = new Oracle.ValueGenerator(61);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 800; i++)
        {
            var (m, e) = Oracle.Normalize(generator.NextMantissa(150), generator.Random.Next(-120, 60));
            var value = new BigDecimal(m, e);

            foreach (int decimals in new[] { 0, 1, 2, 7, 30, 150, generator.Random.Next(0, 200) })
            {
                string expected = FixedOracle(m, e, decimals, groups: false);
                string actual = value.ToString("F" + decimals, Invariant);
                failures.Check(actual == expected, () => $"F{decimals} of {value.ToString("R", Invariant)}: expected '{expected}', actual '{actual}'");

                expected = FixedOracle(m, e, decimals, groups: true);
                actual = value.ToString("N" + decimals, Invariant);
                failures.Check(actual == expected, () => $"N{decimals} of {value.ToString("R", Invariant)}: expected '{expected}', actual '{actual}'");
            }

            // "G" without a precision is the full decimal form.
            string full = FixedOracle(m, e, Math.Max(0, -e), groups: false);
            failures.Check(value.ToString("G", Invariant) == full && value.ToString(null, Invariant) == full && value.ToString(string.Empty, Invariant) == full, () => $"G of {value.ToString("R", Invariant)}: expected '{full}', actual '{value.ToString("G", Invariant)}'");

            string roundTrip = Oracle.ToRoundTripString(m, e);
            failures.Check(value.ToString("R", Invariant) == roundTrip && value.ToString("r", FormattingTestData.Weird) == roundTrip, () => $"R of {roundTrip}");
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void ExponentialMatchesOracle()
    {
        var generator = new Oracle.ValueGenerator(62);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 1000; i++)
        {
            var (m, e) = Oracle.Normalize(generator.NextMantissa(150), generator.Random.Next(-1200, 1200));
            var value = new BigDecimal(m, e);

            foreach (int decimals in new[] { 0, 1, 2, 6, 20, 149, 300, generator.Random.Next(0, 100) })
            {
                foreach (char specifier in new[] { 'E', 'e' })
                {
                    string format = specifier + (decimals is 6 && specifier is 'E' ? string.Empty : decimals.ToString(Invariant));
                    string expected = ExponentialOracle(m, e, decimals, specifier, 3);
                    string actual = value.ToString(format, Invariant);
                    failures.Check(actual == expected, () => $"{format} of {value.ToString("R", Invariant)}: expected '{expected}', actual '{actual}'");
                }
            }

            // "G" with a precision rounds away from zero to that many significant digits and uses scientific notation with at least two exponent digits
            // when an integer would need 6 or more trailing zeros or a value below one 5 or more zeros before its first significant digit, otherwise the
            // decimal form.
            foreach (int precision in new[] { 1, 2, 3, 4, 5, 6, 7, 15, 29, 100 })
            {
                string expected = GeneralOracle(m, e, precision, 'E');
                string actual = value.ToString("G" + precision, Invariant);
                failures.Check(actual == expected, () => $"G{precision} of {value.ToString("R", Invariant)}: expected '{expected}', actual '{actual}'");
                failures.Check(value.ToString("g" + precision, Invariant) == GeneralOracle(m, e, precision, 'e'), () => $"g{precision} of {value.ToString("R", Invariant)}");
            }
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void DefaultFormat()
    {
        // The default format is "G" without a precision specifier, which writes out the full decimal form (values whose decimal form needs more digits than
        // can be materialized throw OverflowException, see DigitLimitTests).
        var zero = default(BigDecimal);
        char[] buffer = new char[10];

        Assert.AreEqual("0", zero.ToString());
        Assert.AreEqual("0", zero.ToString(null, Invariant));
        Assert.AreEqual("0", $"{zero}");
        Assert.IsTrue(zero.TryFormat(buffer, out int written, default, Invariant) && new string(buffer, 0, written) == "0");

        foreach (var (m, e) in new (BigInteger, int)[] { (-3, -5000), (7, 5000), (123456789, -20), (-1, 0), (999, -3), (5, 30) })
        {
            var value = new BigDecimal(m, e);
            string expected = FixedOracle(m, e, Math.Max(0, -e), groups: false);

            Assert.AreEqual(expected, value.ToString(null, Invariant));
            Assert.AreEqual(expected, string.Format(Invariant, "{0}", value));
            Assert.AreEqual(expected, FormattableString.Invariant($"{value}"));

            char[] exact = new char[expected.Length];
            Assert.IsTrue(value.TryFormat(exact, out written, default, Invariant) && new string(exact) == expected);
        }
    }

    [TestMethod]
    public void GeneralNotationChoice()
    {
        var failures = new Oracle.Failures();
        BigInteger[] mantissas = [1, 5, 12, 15, 95, 123, 999, 9995, 1234567, 99999999, BigInteger.Parse("123456789012345678901234567890", Invariant)];

        foreach (var mantissa in mantissas)
        {
            for (int exponent = -25; exponent <= 25; exponent++)
            {
                foreach (var m in new[] { mantissa, -mantissa })
                {
                    var value = new BigDecimal(m, exponent);

                    for (int precision = 1; precision <= 12; precision++)
                    {
                        string expected = GeneralOracle(m, exponent, precision, 'E');
                        string actual = value.ToString("G" + precision, Invariant);
                        failures.Check(actual == expected, () => $"G{precision} of {value.ToString("R", Invariant)}: expected '{expected}', actual '{actual}'");
                    }
                }
            }
        }

        failures.AssertNone();

        // Examples of the rule at both thresholds.
        (string Value, string Format, string Expected)[] cases = [
            ("100000", "G5", "100000"),
            ("1000000", "G5", "1E+06"),
            ("1230000", "G5", "1230000"),
            ("123000000", "G5", "1.23E+08"),
            ("1234500000", "G5", "1234500000"),
            ("12345000000", "G5", "1.2345E+10"),
            ("-1234500000", "g5", "-1234500000"),
            ("-12345000000", "g5", "-1.2345e+10"),
            ("99999.5", "G5", "100000"),
            ("999999.5", "G5", "1E+06"),
            ("1.000001", "G7", "1.000001"),
            ("999999", "G3", "1E+06"),
            ("15", "G1", "20"),
            ("0.00001", "G5", "0.00001"),
            ("0.000001", "G5", "1E-06"),
            ("0.0000123", "G5", "0.0000123"),
            ("0.00000123", "G5", "1.23E-06"),
            ("0.00001234", "G5", "0.00001234"),
            ("0.000001234", "G5", "1.234E-06"),
            ("-0.00001234", "g5", "-0.00001234"),
            ("-0.000001234", "g5", "-1.234e-06"),
            ("0.0000099999", "G4", "0.00001"),
            ("0.00000099999", "G4", "1E-06"),
            ("-0.00000123", "g2", "-1.2e-06"),
            ("0", "G3", "0"),
        ];

        foreach (var (value, format, expected) in cases)
            Assert.AreEqual(expected, ExactDecimal.Parse(value).ToBigDecimal().ToString(format, Invariant), $"{value} {format}");

        // The rule is not the one of decimal and double, which use scientific notation if the exponent is at least the precision specifier or at most -5.
        Assert.AreEqual("1E+05", 100000.0.ToString("G5", Invariant));
        Assert.AreEqual("1E-05", 0.00001m.ToString("G5", Invariant));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void NoNegativeZero()
    {
        var generator = new Oracle.ValueGenerator(63);
        string[] formats = ["F0", "F1", "F3", "N0", "N2", "C0", "C", "P0", "P1", "F", "N", "P"];

        // The number of cases per first discarded digit (0 to 4: the largest values that still round to zero have a 4 there) and per tail length.
        int[] firstDiscardedDigitCases = new int[5];
        int longTailCases = 0;
        int tinyCases = 0;

        foreach (var (name, info) in FormattingTestData.FormatInfos)
        {
            foreach (string format in formats)
            {
                int decimals = GetDecimals(format, info);

                // The digits that are kept: percentages are multiplied by 100 before rounding.
                int keptDecimals = format[0] is 'P' ? decimals + 2 : decimals;

                for (int i = 0; i < 60; i++)
                {
                    // Negative values that round to zero at the format precision: the first discarded digit is at most 4, followed by up to 40 more digits
                    // (the last one nonzero), or values far below the precision.
                    BigInteger digits;
                    int exponent;

                    if (i % 6 is 5)
                    {
                        digits = generator.NextDigits(generator.Random.Next(1, 30));
                        exponent = -keptDecimals - 30 - generator.Random.Next(0, 40);
                        tinyCases++;
                    }
                    else
                    {
                        int first = i % 5;
                        int tailLength = i % 3 is 0 ? generator.Random.Next(20, 41) : generator.Random.Next(first is 0 ? 1 : 0, 6);
                        digits = first;

                        for (int t = 0; t < tailLength; t++)
                            digits = (digits * 10) + (t == tailLength - 1 ? generator.Random.Next(1, 10) : generator.Random.Next(10));

                        exponent = -keptDecimals - 1 - tailLength;
                        firstDiscardedDigitCases[first]++;

                        if (tailLength >= 20)
                            longTailCases++;
                    }

                    var value = new BigDecimal(-digits, exponent);
                    string context = $"{value.ToString("R", Invariant)} '{format}' {name}";
                    string s = value.ToString(format, info);

                    Assert.AreEqual(-1, s.IndexOf(info.NegativeSign, StringComparison.Ordinal), $"'{s}' for {context}");
                    Assert.AreEqual(-1, s.IndexOf('('), $"'{s}' for {context}");
                    Assert.AreEqual(0m.ToString(format, info), s, context);

                    char[] buffer = new char[s.Length];
                    Assert.IsTrue(value.TryFormat(buffer, out int written, format.AsSpan(), info) && written == s.Length && new string(buffer) == s, context);
                }
            }
        }

        string counts = $"first discarded digits {string.Join(", ", firstDiscardedDigitCases)}, {longTailCases} long tails, {tinyCases} tiny values";
        Assert.IsTrue(Array.TrueForAll(firstDiscardedDigitCases, c => c >= 400) && longTailCases >= 800 && tinyCases >= 400, counts);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void TryFormatDestinationSizes()
    {
        var generator = new Oracle.ValueGenerator(64);

        // The number of cases per specifier and sign, and of decimal form outputs that needed grouping or rounded up with a carry into a new whole digit.
        var specifierCases = new Dictionary<char, int>();
        int negativeCases = 0;
        int positiveCases = 0;
        int zeroCases = 0;
        int groupedCases = 0;
        int carryCases = 0;

        for (int i = 0; i < 150; i++)
        {
            var (rawMantissa, rawExponent) = generator.NextParts(80, 40);
            var (mantissa, exponent) = Oracle.Normalize(rawMantissa, rawExponent);
            var value = new BigDecimal(mantissa, exponent);

            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                foreach (string format in FormattingTestData.StandardFormats)
                {
                    string expected = value.ToString(format, info);
                    string context = $"{value.ToString("R", Invariant)} '{format}' {name}";
                    char specifier = format.Length is 0 ? 'G' : char.ToUpperInvariant(format[0]);

                    specifierCases[specifier] = specifierCases.TryGetValue(specifier, out int count) ? count + 1 : 1;

                    if (mantissa.Sign < 0)
                        negativeCases++;
                    else if (mantissa.Sign > 0)
                        positiveCases++;
                    else
                        zeroCases++;

                    if (specifier is 'N' or 'C' or 'P')
                    {
                        // Whether the rounded whole part has more digits than the first group size and whether rounding carried into a new digit, from
                        // exact rounding of the parts.
                        int decimals = GetDecimals(format, info);

                        int shiftedExponent = specifier is 'P' ? exponent + 2 : exponent;
                        var rounded = Oracle.RoundToDecimals(BigInteger.Abs(mantissa), shiftedExponent, decimals, RoundingMode.MidpointAwayFromZero);
                        var truncated = Oracle.RoundToDecimals(BigInteger.Abs(mantissa), shiftedExponent, decimals, RoundingMode.ToZero);
                        int[] sizes = specifier switch {
                            'N' => info.NumberGroupSizes,
                            'C' => info.CurrencyGroupSizes,
                            _ => info.PercentGroupSizes,
                        };

                        if (sizes.Length > 0 && sizes[0] > 0 && Oracle.DigitCount(rounded) - decimals > sizes[0])
                            groupedCases++;

                        if (!truncated.IsZero && Oracle.DigitCount(rounded) > Oracle.DigitCount(truncated))
                            carryCases++;
                    }

                    char[] exact = new char[expected.Length];
                    Assert.IsTrue(value.TryFormat(exact, out int written, format.AsSpan(), info), context);
                    Assert.AreEqual(expected.Length, written, context);
                    Assert.AreEqual(expected, new string(exact), context);

                    char[] tooSmall = new char[expected.Length - 1];
                    Assert.IsFalse(value.TryFormat(tooSmall, out written, format.AsSpan(), info), context);
                    Assert.AreEqual(0, written, context);

                    Assert.IsFalse(value.TryFormat(Span<char>.Empty, out written, format.AsSpan(), info), context);
                    Assert.AreEqual(0, written, context);
                }
            }
        }

        string counts = $"specifiers {string.Join(", ", specifierCases)}, {negativeCases} negative, {positiveCases} positive, {zeroCases} zero, " +
            $"{groupedCases} grouped, {carryCases} with a carry";

        Assert.AreEqual(7, specifierCases.Count, counts);
        foreach (int count in specifierCases.Values)
            Assert.IsTrue(count >= 1000, counts);

        Assert.IsTrue(negativeCases >= 9000 && positiveCases >= 9000 && zeroCases >= 800, counts);
        Assert.IsTrue(groupedCases >= 5000 && carryCases >= 250, counts);
    }

    [TestMethod]
    public void InvalidFormats()
    {
        BigDecimal value = 1.5m;

        for (char c = ' '; c < 128; c++)
        {
            if ("GgFfNnEeCcPpRr ".IndexOf(c) >= 0)
                continue;

            string format = c.ToString();
            Assert.ThrowsExactly<FormatException>(() => value.ToString(format, Invariant), format);
            Assert.ThrowsExactly<FormatException>(() => value.TryFormat(new char[100], out _, format.AsSpan(), Invariant), format);
        }

        // Custom format strings and invalid precision specifiers.
        foreach (string format in new[] { "0.00", "#,##0", "0E+0", "D", "X", "B", "F-1", "F+1", "F1.5", "Fx", "FF", "F2147483648", "E99999999999", "G 1", "F1 2" })
        {
            Assert.ThrowsExactly<FormatException>(() => value.ToString(format, Invariant), format);
            Assert.ThrowsExactly<FormatException>(() => value.TryFormat(new char[100], out _, format.AsSpan(), Invariant), format);
        }

        // The precision specifier can have leading zeros.
        Assert.AreEqual("1.50", value.ToString("F002", Invariant));
        Assert.AreEqual("1.5E+000", value.ToString("E01", Invariant));
    }

    [TestMethod]
    public void LargeValuesAndPrecisions()
    {
        var huge = ExactDecimal.Parse("1234567890123456789012345678901234567890.5").ToBigDecimal();

        Assert.AreEqual("1234567890123456789012345678901234567890.5", huge.ToString(null, Invariant));
        Assert.AreEqual("1,234,567,890,123,456,789,012,345,678,901,234,567,890.50", huge.ToString("N2", Invariant));
        Assert.AreEqual("1234567890123456789012345678901234567891", huge.ToString("F0", Invariant));
        Assert.AreEqual("\u00A41,234,567,890,123,456,789,012,345,678,901,234,567,890.500", huge.ToString("C3", Invariant));
        Assert.AreEqual("123,456,789,012,345,678,901,234,567,890,123,456,789,050.0 %", huge.ToString("P1", Invariant));
        Assert.AreEqual("1.23457E+039", huge.ToString("E5", Invariant));
        Assert.AreEqual("1.2345678901E+39", huge.ToString("G11", Invariant));
        Assert.AreEqual("12345678901234567890123456789012345678905E-1", huge.ToString("R", Invariant));

        // -1.234E-39 has 38 zeros after the decimal point.
        var tiny = new BigDecimal(-1234, -42);
        Assert.AreEqual("-0." + new string('0', 38) + "1234", tiny.ToString(null, Invariant));
        Assert.AreEqual(tiny, BigDecimal.Parse("-0." + new string('0', 38) + "1234", Invariant));
        Assert.AreEqual("-1.23E-039", tiny.ToString("E2", Invariant));
        Assert.AreEqual("-1.234E-39", tiny.ToString("G10", Invariant));
        Assert.AreEqual("-0." + new string('0', 38) + "123", tiny.ToString("F41", Invariant));
        Assert.AreEqual("-0." + new string('0', 38) + "12", tiny.ToString("F40", Invariant));
        Assert.AreEqual("-0." + new string('0', 38) + "1", tiny.ToString("F39", Invariant));
        Assert.AreEqual("0." + new string('0', 38), tiny.ToString("F38", Invariant));
        Assert.AreEqual("-1234E-42", tiny.ToString("R", Invariant));

        // Precision specifiers far beyond the digits of the value.
        Assert.AreEqual("1." + new string('0', 5000), BigDecimal.One.ToString("F5000", Invariant));
        Assert.AreEqual("1." + new string('0', 5000) + "E+000", BigDecimal.One.ToString("E5000", Invariant));
        Assert.AreEqual("1", BigDecimal.One.ToString("G5000", Invariant));

        var builder = new StringBuilder("0.");
        builder.Append('0', 4999).Append('1');
        Assert.AreEqual(builder.ToString(), BigDecimal.Pow10(-5000).ToString("F5000", Invariant));
        Assert.AreEqual("0." + new string('0', 4999), BigDecimal.Pow10(-5000).ToString("F4999", Invariant));
        Assert.AreEqual("1E-5000", BigDecimal.Pow10(-5000).ToString("G1", Invariant));
        Assert.AreEqual("1E+5000", BigDecimal.Pow10(5000).ToString("G1", Invariant));
        Assert.AreEqual("1" + new string('0', 5000), BigDecimal.Pow10(5000).ToString(null, Invariant));
    }

    [TestMethod]
    public void RoundTripFormatMatchesFields()
    {
        // The oracles read the mantissa and exponent from the fields (Oracle.Decompose), so this keeps the "R" format tested against them, including values
        // built by the constructor from mantissas with trailing zeros and the extremes of the exponent range.
        var generator = new Oracle.ValueGenerator(63);
        var values = new List<BigDecimal> {
            default,
            BigDecimal.Zero,
            BigDecimal.One,
            BigDecimal.MinusOne,
            new(1, int.MaxValue),
            new(-9, int.MaxValue),
            new(1, int.MinValue),
            new(-123456789, int.MinValue),
            new(1000, int.MaxValue - 3),
            new(-10, int.MinValue),
        };

        for (int i = 0; i < 3000; i++)
            values.Add(generator.Next(300, i % 10 is 0 ? 2000000000 : 60));

        // The number of values per sign of the exponent and of the mantissa, with an exponent of nine or ten digits and with a mantissa too long for a long.
        int negativeExponents = 0;
        int positiveExponents = 0;
        int zeroExponents = 0;
        int hugeExponents = 0;
        int negativeMantissas = 0;
        int longMantissas = 0;

        foreach (var value in values)
        {
            var fields = Oracle.Decompose(value);
            var fromString = Oracle.DecomposeRoundTripString(value);
            Assert.AreEqual(fields, fromString, value.ToString("R", Invariant));
            Assert.AreEqual(Oracle.ToRoundTripString(fields.Mantissa, fields.Exponent), value.ToString("R", Invariant));

            if (fields.Exponent < 0)
                negativeExponents++;
            else if (fields.Exponent > 0)
                positiveExponents++;
            else
                zeroExponents++;

            if (Math.Abs((long)fields.Exponent) >= 100000000)
                hugeExponents++;

            if (fields.Mantissa.Sign < 0)
                negativeMantissas++;

            if (Oracle.DigitCount(fields.Mantissa) > 19)
                longMantissas++;
        }

        string counts = $"{negativeExponents} negative, {positiveExponents} positive and {zeroExponents} zero exponents, {hugeExponents} huge exponents, " +
            $"{negativeMantissas} negative mantissas, {longMantissas} long mantissas";

        Assert.IsTrue(negativeExponents >= 900 && positiveExponents >= 1100 && zeroExponents >= 350, counts);
        Assert.IsTrue(hugeExponents >= 60 && negativeMantissas >= 1200 && longMantissas >= 600, counts);
    }

    /// <summary>
    /// Gets the number of decimals of an "F", "N", "C" or "P" format: its precision specifier, or the default of the format info if it has none.
    /// </summary>
    private static int GetDecimals(string format, NumberFormatInfo info)
    {
        if (format.Length > 1)
            return int.Parse(format.Substring(1), Invariant);

        return char.ToUpperInvariant(format[0]) switch {
            'C' => info.CurrencyDecimalDigits,
            'P' => info.PercentDecimalDigits,
            _ => info.NumberDecimalDigits,
        };
    }

    /// <summary>
    /// Builds the "F" (or invariant "N") format output: rounded away from zero to the given number of decimals, with no negative sign for zero.
    /// </summary>
    private static string FixedOracle(BigInteger mantissa, int exponent, int decimals, bool groups)
    {
        var rounded = Oracle.RoundToDecimals(mantissa, exponent, decimals, RoundingMode.MidpointAwayFromZero);
        string digits = BigInteger.Abs(rounded).ToString(Invariant).PadLeft(decimals + 1, '0');
        string whole = digits.Substring(0, digits.Length - decimals);

        if (groups)
        {
            var grouped = new StringBuilder();

            for (int i = 0; i < whole.Length; i++)
            {
                if (i > 0 && (whole.Length - i) % 3 is 0)
                    grouped.Append(',');

                grouped.Append(whole[i]);
            }

            whole = grouped.ToString();
        }

        string result = decimals > 0 ? whole + "." + digits.Substring(digits.Length - decimals) : whole;
        return rounded.Sign < 0 ? "-" + result : result;
    }

    /// <summary>
    /// Builds the invariant "G" format output for a precision specifier: the value rounded away from zero to that many significant digits, in scientific
    /// notation (with at least two exponent digits) if the formatter's length estimate below favors it, otherwise in decimal form.
    /// </summary>
    /// <remarks>
    /// The formatter measures compactness by comparing the digits of the decimal form plus the zeros needed to place them and the decimal separator (but not
    /// the leading zero of values below one) with the significant digits plus five characters (".E+dd"). That comes down to using scientific notation if
    /// the rounded value has more than five trailing zeros before the decimal point, or if its magnitude is below 1E-5 (its scientific exponent is below
    /// -5). This oracle implements that statement of the rule.
    /// </remarks>
    private static string GeneralOracle(BigInteger mantissa, int exponent, int precision, char exponentChar)
    {
        var (m, e) = Oracle.RoundToPrecision(mantissa, exponent, precision, RoundingMode.MidpointAwayFromZero);

        if (m.IsZero)
            return "0";

        int digits = Oracle.DigitCount(m);
        long scientificExponent = (long)digits - 1 + e;
        bool scientific = e > 5 || scientificExponent < -5;

        return scientific ? ExponentialOracle(m, e, digits - 1, exponentChar, 2) : FixedOracle(m, e, Math.Max(0, -e), groups: false);
    }

    /// <summary>
    /// Builds the invariant "E" format output: the value rounded away from zero to decimals + 1 significant digits, zero padded, with a signed exponent of at
    /// least the given number of digits.
    /// </summary>
    private static string ExponentialOracle(BigInteger mantissa, int exponent, int decimals, char exponentChar, int minExponentDigits)
    {
        string digits;
        long scientificExponent;

        if (mantissa.IsZero)
        {
            digits = "0";
            scientificExponent = 0;
        }
        else
        {
            var (m, e) = Oracle.RoundToPrecision(mantissa, exponent, decimals + 1, RoundingMode.MidpointAwayFromZero);
            digits = BigInteger.Abs(m).ToString(Invariant);
            scientificExponent = (long)e + digits.Length - 1;
        }

        digits = digits.PadRight(decimals + 1, '0');
        string result = decimals > 0 ? digits.Substring(0, 1) + "." + digits.Substring(1) : digits;
        string exponentDigits = Math.Abs(scientificExponent).ToString(Invariant).PadLeft(minExponentDigits, '0');
        result += exponentChar + (scientificExponent < 0 ? "-" : "+") + exponentDigits;

        return mantissa.Sign < 0 ? "-" + result : result;
    }
}
