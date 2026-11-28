using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests parsing against <see cref="decimal"/> parsing for every supported <see cref="NumberStyles"/> combination, against formatted output (round trips)
/// and against an independent parser for long and unusual inputs.
/// </summary>
[PrefixTestClass]
public class ParsingOracleTests
{
    private const int LongInputTimeout = 20000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly NumberStyles[] SupportedFlags = [
        NumberStyles.AllowLeadingWhite,
        NumberStyles.AllowTrailingWhite,
        NumberStyles.AllowLeadingSign,
        NumberStyles.AllowTrailingSign,
        NumberStyles.AllowParentheses,
        NumberStyles.AllowDecimalPoint,
        NumberStyles.AllowThousands,
        NumberStyles.AllowExponent,
        NumberStyles.AllowCurrencySymbol,
    ];

    // Inputs where BigDecimal and decimal agree on every runtime. BigDecimal parses the whole part with the runtime's BigInteger parsing and the exponent with
    // its int parsing, and the inputs where it differs from decimal are deliberately left out (these differences are the same as in version 3.6.0):
    // - A trailing group separator ("5,", "1,000,", "5,-") or one directly after the decimal separator: decimal accepts it, BigDecimal rejects it.
    // - Whitespace between a leading sign and the digits ("- 5"): BigDecimal accepts it, decimal rejects it.
    // - A currency symbol before or after parentheses ("¤(5)", "(5)¤") and whitespace just inside them ("(5 )"): decimal accepts them, BigDecimal rejects them.
    // - Number separators in currency styles for format infos whose currency separators differ: decimal also accepts the number separators there, BigDecimal
    //   only the currency separators. Where the number decimal separator equals the currency group separator (en-AT and similar), decimal treats it as a
    //   decimal separator and BigDecimal as a group separator ("88,572" is 88.572 and 88572 in currency styles).
    // - Whitespace: BigDecimal trims any Unicode whitespace around signs and currency symbols, decimal only tabs, line breaks and spaces.
    // - A hyphen-minus for a minus sign like negative sign such as "−": BigDecimal accepts it for the sign of the number on every framework, decimal on .NET 5+
    //   only (the exponent follows the runtime's int parsing), so these inputs are only left out on .NET Framework.
    // - Exponents that don't fit in an int: BigDecimal rejects them even if the value is zero or representable ("0E99999999999", "0.01E2147483649"), decimal
    //   accepts those and rounds values that are too small to zero ("1E-99999999999").
    // - Group separators that the runtime's decimal parsing matches but its BigInteger parsing does not (a regular space for U+202F on .NET 8), see
    //   ParseCultureSeparatorTests.
    // - Empty positive or negative signs: BigDecimal treats an empty sign as present, so another sign is rejected; decimal ignores empty signs.
    private static readonly string[] Inputs = [
        string.Empty,
        " ",
        "5",
        " 5",
        "5 ",
        " 5 ",
        "-5",
        "+5",
        "5-",
        "5+",
        "-5 ",
        " -5",
        "5 -",
        "(5)",
        "( 5 )",
        " (5) ",
        "(-5)",
        "-(5)",
        "(5",
        "5)",
        "()",
        "1.5",
        ".5",
        "5.",
        ".",
        "1.2.3",
        "1,000",
        "1,000.5",
        ",5",
        "1,,000",
        "0,001",
        "1E5",
        "1e5",
        "1E+5",
        "1E-5",
        "1E",
        "E5",
        "1E+",
        "1.5E-3",
        ".5E1",
        "5.E1",
        "1E5.5",
        "1E05",
        "1E-005",
        "1E+-5",
        "1 E5",
        "1E 5",
        "¤5",
        "5¤",
        "¤ 5",
        "5 ¤",
        "-¤5",
        "¤-5",
        "¤5-",
        "(¤5)",
        "¤¤5",
        "5¤¤",
        "€5",
        "5 €",
        "1.000,5",
        "−5",
        "5−",
        "pos5",
        "neg5",
        "5neg",
        "(5neg)",
        "USD5",
        "5USD",
        "1<cg>000<cd>5",
        "<cd>5",
        "\t5\t",
        "\n5\n",
        "5\0",
        "5\0\0",
        "\05",
        "0x10",
        "1_000",
        "١",
        "Infinity",
        "NaN",
        "-0",
        "-0.0",
        "00",
        "000.000",
        "0E0",
        "+-5",
        "-+5",
        "--5",
        "1.000,000",
        "5E1-",
        "-5E1",
        "(1E5)",
        "1E5)",
        "1,000E3",
        "1E1,0",
        "¤1,000.50",
        "(¤1,000.50)",
        "¤.5",
        "5¤.5",
        "1 000",
        "12345678901234567890.123456789",
        "0.0000000000000000000000000001",
        "1.5E+27",
        "7.9E27",
        "-1E-28",
    ];

    [TestMethod]
    public void MatchesDecimalForAllStyleCombinations()
    {
        var euro = new NumberFormatInfo { NegativeSign = "−", PositiveSign = "+", NumberDecimalSeparator = ",", NumberGroupSeparator = ".", CurrencySymbol = "€", CurrencyDecimalSeparator = ",", CurrencyGroupSeparator = "." };
        var weird = new NumberFormatInfo { NegativeSign = "neg", PositiveSign = "pos", NumberDecimalSeparator = "<cd>", NumberGroupSeparator = "<cg>", CurrencySymbol = "USD", CurrencyDecimalSeparator = "<cd>", CurrencyGroupSeparator = "<cg>" };
        var failures = new Oracle.Failures();

        foreach (var (name, info) in new[] { ("Invariant", NumberFormatInfo.InvariantInfo), ("Euro", euro), ("Weird", weird) })
        {
            // .NET 5+ accepts "-" when the negative sign is "−" and so does BigDecimal on every framework (see ParseSignTests), but decimal on .NET Framework
            // does not.
#if NETFRAMEWORK
            var inputs = name is "Euro" ? Inputs.Where(s => s.IndexOf('-') < 0).ToArray() : Inputs;
#else
            var inputs = Inputs;
#endif

            for (int mask = 0; mask < 1 << SupportedFlags.Length; mask++)
            {
                var style = NumberStyles.None;

                for (int i = 0; i < SupportedFlags.Length; i++)
                {
                    if ((mask & (1 << i)) is not 0)
                        style |= SupportedFlags[i];
                }

                foreach (string s in inputs)
                {
                    // A trailing group separator after the decimal digits is accepted by decimal (i.e. "5." with "." as the group separator).
                    if (name is "Euro" && s.EndsWith(".", StringComparison.Ordinal) && (style & NumberStyles.AllowThousands) is not 0)
                        continue;

                    bool expectedSuccess = decimal.TryParse(s, style, info, out decimal expected);
                    bool success = BigDecimal.TryParse(s, style, info, out var actual);

                    failures.Check(
                        success == expectedSuccess && (!success || actual == expected) && (success || actual.IsZero),
                        () => $"{name} [{style}] '{s}': decimal {(expectedSuccess ? expected.ToString(Invariant) : "fails")}, BigDecimal {(success ? actual.ToString(null, Invariant) : "fails")}");
                }
            }
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void RoundTripsFormattedOutput()
    {
        var generator = new Oracle.ValueGenerator(50);
        var failures = new Oracle.Failures();

        foreach (var (name, info) in FormattingTestData.FormatInfos)
        {
            for (int i = 0; i < 250; i++)
            {
                var (m, e) = generator.NextParts(60, 40);
                var value = new BigDecimal(m, e);
                var (nm, ne) = Oracle.Normalize(m, e);
                int decimalPlaces = Math.Max(0, -ne);
                var exact = (nm, ne);

                // Formats that keep the exact value, and the styles needed to parse their output back. The rounded values come from the BigInteger oracle.
                var cases = new List<(string Format, NumberStyles Style, (BigInteger Mantissa, int Exponent) Expected)> {
                    ("R", NumberStyles.Float, exact),
                    ("G", NumberStyles.Number | NumberStyles.AllowParentheses, exact),
                    ("F" + decimalPlaces, NumberStyles.Number | NumberStyles.AllowParentheses, exact),
                    ("N" + decimalPlaces, NumberStyles.Number | NumberStyles.AllowParentheses, exact),
                    ("C" + decimalPlaces, NumberStyles.Currency, exact),
                    ("F2", NumberStyles.Number | NumberStyles.AllowParentheses, Oracle.Normalize(Oracle.RoundToDecimals(nm, ne, 2, RoundingMode.MidpointAwayFromZero), -2)),
                    ("N0", NumberStyles.Number | NumberStyles.AllowParentheses, Oracle.Normalize(Oracle.RoundToDecimals(nm, ne, 0, RoundingMode.MidpointAwayFromZero), 0)),
                    ("C1", NumberStyles.Currency, Oracle.Normalize(Oracle.RoundToDecimals(nm, ne, 1, RoundingMode.MidpointAwayFromZero), -1)),
                };

                // The exponent sign of the "E" and "G" formats is the culture's sign, which for the "Weird" info contains an 'e' that cannot be told apart
                // from the exponent character (see the audit report).
                if (name is not "Weird")
                {
                    cases.Add(("E" + (Oracle.DigitCount(nm) - 1), NumberStyles.Float, exact));
                    cases.Add(("e3", NumberStyles.Float, Oracle.RoundToPrecision(nm, ne, 4, RoundingMode.MidpointAwayFromZero)));
                    cases.Add(("G5", NumberStyles.Float, Oracle.RoundToPrecision(nm, ne, 5, RoundingMode.MidpointAwayFromZero)));
                    cases.Add(("G1", NumberStyles.Float, Oracle.RoundToPrecision(nm, ne, 1, RoundingMode.MidpointAwayFromZero)));
                }

                foreach (var (format, style, expected) in cases)
                {
                    // "R" always uses the invariant culture.
                    var provider = format is "R" ? NumberFormatInfo.InvariantInfo : info;
                    string s = value.ToString(format, info);
                    bool success = BigDecimal.TryParse(s, style, provider, out var actual);
                    failures.Check(success && Oracle.Decompose(actual) == expected, () => $"{name} '{format}' of {Oracle.ToRoundTripString(nm, ne)}: '{s}' parsed as {(success ? actual.ToString("R", Invariant) : "failure")}, expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}");
                }
            }
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void DefaultStyleIsNumber()
    {
        // NumberStyles.Number does not allow exponents, which matches decimal.Parse.
        Assert.ThrowsExactly<FormatException>(() => decimal.Parse("1E+20", Invariant));
        Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse("1E+20", Invariant));
        Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse("1E+20".AsSpan(), Invariant));
        Assert.IsFalse(BigDecimal.TryParse("1E+20", Invariant, out _));
        Assert.IsFalse(BigDecimal.TryParse("1E+20".AsSpan(), Invariant, out _));

        Oracle.AssertValue(1, 20, BigDecimal.Parse("1E+20", NumberStyles.Float, Invariant), "1E+20 Float");
        Oracle.AssertValue(1, 20, BigDecimal.Parse("1E+20", NumberStyles.Number | NumberStyles.AllowExponent, Invariant), "1E+20 Number with exponent");

        // Number style features: whitespace, both sign positions, decimal point and group separators.
        Oracle.AssertValue(-12345, -1, BigDecimal.Parse(" 1,234.50- ", Invariant), "trailing sign");
        Oracle.AssertValue(-12345, -1, BigDecimal.Parse(" -1,234.50 ".AsSpan(), Invariant), "leading sign");

        // The overloads without a provider use the current culture.
        var previousCulture = CultureInfo.CurrentCulture;

        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat = FormattingTestData.Euro;
            CultureInfo.CurrentCulture = culture;

            var expected = new BigDecimal(-12345, -1);
            Assert.AreEqual(expected, BigDecimal.Parse("−1.234,5"));
            Assert.AreEqual(expected, BigDecimal.Parse("−1.234,5".AsSpan()));
            Assert.AreEqual(expected, BigDecimal.Parse("−1.234,5", (IFormatProvider?)null));
            Assert.AreEqual(expected, BigDecimal.Parse("−1234,5E0", NumberStyles.Float));
            Assert.IsTrue(BigDecimal.TryParse("−1.234,5", out var result) && result == expected);
            Assert.IsTrue(BigDecimal.TryParse("−1.234,5".AsSpan(), out result) && result == expected);
            Assert.IsTrue(BigDecimal.TryParse("−1.234,5", null, out result) && result == expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [TestMethod]
    public void AllOverloadsAgree()
    {
        string[] inputs = ["0", "-1.5", " 1,234.5 ", "(5)", "1E5", "garbage", string.Empty, "1.2.3", "¤5"];
        NumberStyles[] styles = [NumberStyles.Number, NumberStyles.Float, NumberStyles.Currency, NumberStyles.Any & ~NumberStyles.AllowHexSpecifier, NumberStyles.None];

        foreach (string s in inputs)
        {
            foreach (var style in styles)
            {
                bool success = BigDecimal.TryParse(s, style, Invariant, out var stringResult);
                Assert.AreEqual(success, BigDecimal.TryParse(s.AsSpan(), style, Invariant, out var spanResult), s);
                Assert.AreEqual(stringResult, spanResult, s);

                if (success)
                {
                    Assert.AreEqual(stringResult, BigDecimal.Parse(s, style, Invariant), s);
                    Assert.AreEqual(stringResult, BigDecimal.Parse(s.AsSpan(), style, Invariant), s);
                }
                else
                {
                    Assert.AreEqual(BigDecimal.Zero, stringResult, s);
                    Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s, style, Invariant), s);
                    Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s.AsSpan(), style, Invariant), s);
                }
            }

            bool numberSuccess = BigDecimal.TryParse(s, NumberStyles.Number, Invariant, out var numberResult);
            Assert.AreEqual(numberSuccess, BigDecimal.TryParse(s, Invariant, out var result), s);
            Assert.AreEqual(numberResult, result, s);
            Assert.AreEqual(numberSuccess, BigDecimal.TryParse(s.AsSpan(), Invariant, out result), s);
            Assert.AreEqual(numberResult, result, s);

            if (numberSuccess)
            {
                Assert.AreEqual(numberResult, BigDecimal.Parse(s, Invariant), s);
                Assert.AreEqual(numberResult, BigDecimal.Parse(s.AsSpan(), Invariant), s);
            }
        }
    }

    [TestMethod]
    public void InvalidArguments()
    {
        // Unsupported or undefined style flags throw like they do for decimal (ArgumentOutOfRangeException derives from ArgumentException).
        // NumberStyles.Any is the combination of all the supported flags.
        Oracle.AssertValue(-15, 2, BigDecimal.Parse(" (¤1,500) ", NumberStyles.Any, Invariant), "NumberStyles.Any");

        foreach (var style in new[] { NumberStyles.AllowHexSpecifier, NumberStyles.HexNumber, NumberStyles.Any | NumberStyles.AllowHexSpecifier, (NumberStyles)1024, (NumberStyles)(1 << 20), (NumberStyles)(-1) })
        {
            ArgumentOutOfRangeException[] exceptions = [
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Parse("1", style, Invariant), style.ToString()),
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Parse("1".AsSpan(), style, Invariant), style.ToString()),
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.TryParse("1", style, Invariant, out _), style.ToString()),
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.TryParse("1".AsSpan(), style, Invariant, out _), style.ToString()),
            ];

            // The parameter name is the style parameter and the message explains the problem (these used to be swapped).
            foreach (var exception in exceptions)
            {
                Assert.AreEqual("style", exception.ParamName, style.ToString());
                Assert.StartsWith("Unsupported or invalid number styles specified.", exception.Message, style.ToString());
            }
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => BigDecimal.Parse((string)null!, Invariant));
        Assert.ThrowsExactly<ArgumentNullException>(() => BigDecimal.Parse((string)null!, NumberStyles.Float, Invariant));
        Assert.IsFalse(BigDecimal.TryParse((string?)null, out var result));
        Assert.AreEqual(BigDecimal.Zero, result);
        Assert.IsFalse(BigDecimal.TryParse((string?)null, Invariant, out _));
        Assert.IsFalse(BigDecimal.TryParse((string?)null, NumberStyles.Float, Invariant, out _));

        foreach (string s in new[] { string.Empty, " ", "\t\r\n", "-", "+", ".", "E", "e5", "()", "¤", "--", "1-1", "1..5", "1e5e5", "\0" })
        {
            Assert.IsFalse(BigDecimal.TryParse(s, NumberStyles.Any & ~NumberStyles.AllowHexSpecifier, Invariant, out result), $"'{s}'");
            Assert.AreEqual(BigDecimal.Zero, result);
            Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s, NumberStyles.Float, Invariant), $"'{s}'");
        }
    }

    [TestMethod]
    public void ExponentForms()
    {
        (string Input, string Expected)[] cases = [
            ("1E+0005", "100000"),
            ("1e-0005", "0.00001"),
            ("1E0", "1"),
            ("1E-0", "1"),
            ("1E+0", "1"),
            ("-1.5e+3", "-1500"),
            ("+.25E2", "25"),
            ("25.E-1", "2.5"),
            ("000123.4500E-02", "1.2345"),
            ("0.000E99", "0"),
            ("-0E-99", "0"),
            ("1E0000000000000000000000000000005", "100000"),
            ("123456789E-9", "0.123456789"),
            ("1E2147483647", null!),
            ("1E-2147483648", null!),
        ];

        foreach (var (input, expectedString) in cases)
        {
            var actual = BigDecimal.Parse(input, NumberStyles.Float, Invariant);
            var (m, e) = Oracle.ParseScientific(expectedString ?? input);
            Oracle.AssertValue(m, e, actual, input);
        }

        // An exponent that does not fit in an int cannot be parsed (see the audit report regarding values like 0E99999999999 and 0.01E2147483649).
        Assert.IsFalse(BigDecimal.TryParse("1E2147483648", NumberStyles.Float, Invariant, out _));
        Assert.IsFalse(BigDecimal.TryParse("1E-2147483649", NumberStyles.Float, Invariant, out _));
        Assert.IsFalse(BigDecimal.TryParse("1E99999999999999999999", NumberStyles.Float, Invariant, out _));
    }

    [TestMethod]
    public void MatchesIndependentParser()
    {
        var random = new Random(51);
        var builder = new StringBuilder();
        int cases = 0;

        for (int i = 0; i < 6000; i++)
        {
            builder.Clear();

            if (random.Next(3) is 0)
                builder.Append(random.Next(2) is 0 ? '-' : '+');

            int wholeDigits = random.Next(4) is 0 ? 0 : random.Next(1, 80);
            int fractionDigits = random.Next(3) is 0 ? 0 : random.Next(1, 80);

            if (wholeDigits is 0 && fractionDigits is 0)
                wholeDigits = 1;

            // Leading and trailing zeros are common so that they get trimmed in both parts.
            for (int d = 0; d < wholeDigits; d++)
                builder.Append(random.Next(3) is 0 ? '0' : (char)('0' + random.Next(10)));

            if (fractionDigits > 0 || random.Next(4) is 0)
                builder.Append('.');

            for (int d = 0; d < fractionDigits; d++)
                builder.Append(random.Next(3) is 0 ? '0' : (char)('0' + random.Next(10)));

            if (random.Next(2) is 0)
                builder.Append(random.Next(2) is 0 ? 'E' : 'e').Append(random.Next(-200, 201).ToString("+0;-0", Invariant));

            string s = builder.ToString();
            var (m, e) = Oracle.ParseScientific(s);
            Oracle.AssertValue(m, e, BigDecimal.Parse(s, NumberStyles.Float, Invariant), s);
            cases++;
        }

        Assert.AreEqual(6000, cases);
    }

    [TestMethod]
    [Timeout(LongInputTimeout, CooperativeCancellation = false)]
    public void LongInputs()
    {
        var random = new Random(52);
        var builder = new StringBuilder("-");

        for (int i = 0; i < 20000; i++)
            builder.Append((char)('0' + random.Next(10)));

        builder.Append('.');

        for (int i = 0; i < 20000; i++)
            builder.Append((char)('0' + random.Next(10)));

        builder.Append("000E-12345");

        string s = builder.ToString();
        var value = BigDecimal.Parse(s, NumberStyles.Float, Invariant);
        var (m, e) = Oracle.ParseScientific(s);
        Oracle.AssertValue(m, e, value, "long input");
        Assert.AreEqual(value, BigDecimal.Parse(value.ToString("R", Invariant), NumberStyles.Float, Invariant));
        Assert.AreEqual(value, BigDecimal.Parse(value.ToString(null, Invariant), NumberStyles.Float, Invariant));

        // Many leading and trailing zeros and whitespace.
        string padded = " \t" + new string('0', 100000) + "1." + new string('0', 100000) + " ";
        Assert.AreEqual(BigDecimal.One, BigDecimal.Parse(padded, Invariant));

        string zeros = new string('0', 100000) + "." + new string('0', 100000);
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Parse(zeros, Invariant));
    }

    [TestMethod]
    public void TryParseNeverThrows()
    {
        var random = new Random(53);
        string alphabet = "0123456789000.,.,-+()¤$€ \t\0eEEaxnNIf<>dgcpo−";
        NumberStyles[] styles = [NumberStyles.Number, NumberStyles.Float, NumberStyles.Currency, NumberStyles.Any & ~NumberStyles.AllowHexSpecifier, NumberStyles.Integer, NumberStyles.None];
        var infos = FormattingTestData.FormatInfos.Select(i => i.Info).ToArray();
        var chars = new char[30];
        int successes = 0;
        int comparedWithDecimal = 0;

        for (int i = 0; i < 20000; i++)
        {
            int length = random.Next(chars.Length + 1);

            for (int c = 0; c < length; c++)
                chars[c] = alphabet[random.Next(alphabet.Length)];

            string s = new string(chars, 0, length);
            var style = styles[random.Next(styles.Length)];
            var info = infos[random.Next(infos.Length)];

            if (BigDecimal.TryParse(s, style, info, out var result))
            {
                successes++;

                // Successful results agree with decimal whenever decimal also succeeds.
                if (decimal.TryParse(s, style, info, out decimal d))
                {
                    Oracle.AssertValue(d, result, $"'{s}' [{style}]");
                    comparedWithDecimal++;
                }

                Oracle.Decompose(result);
            }
            else
            {
                Assert.AreEqual(BigDecimal.Zero, result);
            }
        }

        Assert.IsTrue(successes >= 100 && comparedWithDecimal >= 100, $"only {successes} successful parses, {comparedWithDecimal} compared with decimal");
    }

    [TestMethod]
    public void CulturesWithDifferentSeparatorsAndNegativePatterns()
    {
        var expected = new BigDecimal(-1234567891, -3);

        (NumberFormatInfo Info, string Number, string Currency)[] cases = [
            (FormattingTestData.Euro, "−1.234.567,891", "−1.234.567,891 €"),
            (FormattingTestData.Weird, "neg1<g>234<g>567<d>891", "(USD 1<cg>234<cg>567<cd>891)"),
            (FormattingTestData.Trailing, "1234567.891-", "(1234567.891$)"),
            (new NumberFormatInfo { NumberGroupSeparator = " ", NumberDecimalSeparator = ",", CurrencyGroupSeparator = " ", CurrencyDecimalSeparator = ",", CurrencySymbol = "kr", CurrencyNegativePattern = 8 }, "-1 234 567,891", "-1 234 567,891 kr"),
            (new NumberFormatInfo { NumberGroupSeparator = "'", NumberDecimalSeparator = ".", CurrencyGroupSeparator = "'", CurrencyDecimalSeparator = ".", CurrencySymbol = "CHF", CurrencyNegativePattern = 9 }, "-1'234'567.891", "-CHF 1'234'567.891"),
        ];

        foreach (var (info, number, currency) in cases)
        {
            Assert.AreEqual(expected, BigDecimal.Parse(number, NumberStyles.Number, info), number);
            Assert.AreEqual(expected, BigDecimal.Parse(currency, NumberStyles.Currency, info), currency);
            Oracle.AssertValue(decimal.Parse(number, NumberStyles.Number, info), BigDecimal.Parse(number, NumberStyles.Number, info), number);
            Oracle.AssertValue(decimal.Parse(currency, NumberStyles.Currency, info), BigDecimal.Parse(currency, NumberStyles.Currency, info), currency);
        }
    }
}
