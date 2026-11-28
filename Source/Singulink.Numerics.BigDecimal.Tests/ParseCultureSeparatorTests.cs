using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests parsing with format infos that mirror real cultures whose group separators are no-break spaces, apostrophes or periods, with input typed with a
/// regular space, a no-break space (U+00A0) or a narrow no-break space (U+202F) as the group separator. Which of those match the group separator of the culture
/// depends on the runtime (.NET 11 treats all three as the same, and every runtime matches a regular space to U+00A0), and BigDecimal leaves that to the
/// runtime: the whole part is parsed by the runtime's <see cref="BigInteger"/> parsing. The expected result is therefore the runtime's own parsing of the same
/// input: <see cref="decimal"/> parsing of the input, provided <see cref="BigInteger"/> parsing accepts its whole part (on .NET 8, decimal matches a regular
/// space to U+202F but BigInteger does not). The test project uses invariant globalization, so the format infos are built by hand.
/// </summary>
/// <remarks>
/// <para>The inputs avoid the known differences between BigDecimal and decimal parsing that don't depend on the group separator:</para>
/// <list type="bullet">
/// <item>Whitespace: BigDecimal trims any Unicode whitespace around signs and currency symbols, decimal only tabs, line breaks and spaces, and BigDecimal
/// accepts whitespace between a leading sign and the digits ("- 5").</item>
/// <item>Group separators that are trailing, leading or directly after the decimal separator, which decimal accepts and BigDecimal rejects.</item>
/// <item>A hyphen-minus for a minus sign like negative sign, which BigDecimal accepts on every framework and decimal only on .NET 5 and later.</item>
/// </list>
/// </remarks>
[PrefixTestClass]
public class ParseCultureSeparatorTests
{
    private const NumberStyles AllStyles = NumberStyles.Any & ~NumberStyles.AllowHexSpecifier;

    private static readonly string[] SpaceLikeSeparators = [" ", "\u00A0", "\u202F"];

    // The separators, currency symbols and negative signs of the real cultures on Windows 11 as .NET Framework 4.8 (NLS), .NET 8 and .NET 11 (ICU) report
    // them, where all three agree unless the name says which data the format info mirrors: the ICU data has U+2212 MINUS SIGN as the negative sign of sv-SE,
    // nb-NO and fi-FI (NLS has a hyphen-minus) and other currency separators for en-AT and en-FI. Names without a culture's own data are variants.
    private static readonly (string Name, NumberFormatInfo Info)[] Cultures = [
        ("fr-FR", Create(",", "\u202F", ",", "\u202F", "\u20AC", "-")),
        ("fr-CH", Create(",", "\u202F", ".", "\u202F", "CHF", "-")),
        ("ru-RU", Create(",", "\u00A0", ",", "\u00A0", "\u20BD", "-")),
        ("sv-SE (ICU)", Create(",", "\u00A0", ",", "\u00A0", "kr", "\u2212")),
        ("sv-SE (NLS)", Create(",", "\u00A0", ",", "\u00A0", "kr", "-")),
        ("nb-NO (ICU)", Create(",", "\u00A0", ",", "\u00A0", "kr", "\u2212")),
        ("fi-FI (ICU)", Create(",", "\u00A0", ",", "\u00A0", "\u20AC", "\u2212")),
        ("pl-PL", Create(",", "\u00A0", ",", "\u00A0", "z\u0142", "-")),
        ("cs-CZ", Create(",", "\u00A0", ",", "\u00A0", "K\u010D", "-")),
        ("hu-HU", Create(",", "\u00A0", ",", "\u00A0", "Ft", "-")),
        ("de-AT", Create(",", "\u00A0", ",", ".", "\u20AC", "-")),
        ("de-CH", Create(".", "\u2019", ".", "\u2019", "CHF", "-")),
        ("de-CH with an apostrophe", Create(".", "'", ".", "'", "CHF", "-")),
        ("fr-CA", Create(",", "\u00A0", ",", "\u00A0", "$", "-")),
        ("fr-CA with a space", Create(",", " ", ",", " ", "$", "-")),
        ("en-AT (ICU)", Create(",", ".", ".", ",", "\u20AC", "-")),
        ("en-FI (ICU)", Create(",", "\u00A0", ".", ",", "\u20AC", "-")),
        ("de-DE", Create(",", ".", ",", ".", "\u20AC", "-")),
        ("en-US", Create(".", ",", ".", ",", "$", "-")),
    ];

    private static readonly NumberStyles[] Styles = [
        NumberStyles.Number,
        NumberStyles.Currency,
        AllStyles,
        NumberStyles.Float | NumberStyles.AllowThousands,
        NumberStyles.AllowThousands,
    ];

    [TestMethod]
    public void SpaceLikeGroupSeparatorsMatchTheRuntime()
    {
        var failures = new Oracle.Failures();
        int cases = 0;
        int accepted = 0;
        int bigIntegerRejected = 0;

        foreach (var (name, info) in Cultures)
        {
            foreach (string typed in SpaceLikeSeparators)
            {
                foreach (var style in Styles)
                {
                    foreach (var (s, whole) in GetInputs(info, typed))
                    {
                        bool decimalSuccess = decimal.TryParse(s, style, info, out decimal expected);
                        bool bigIntegerSuccess = BigInteger.TryParse(whole, NumberStyles.AllowThousands, info, out var expectedWhole);
                        bool expectedSuccess = decimalSuccess && bigIntegerSuccess;
                        bool success = BigDecimal.TryParse(s, style, info, out var actual);
                        cases++;

                        if (success)
                            accepted++;

                        if (decimalSuccess && !bigIntegerSuccess)
                            bigIntegerRejected++;

                        failures.Check(
                            success == expectedSuccess && (!success || actual == expected) && (success || actual.IsZero),
                            () => $"{name} [{style}] '{Escape(s)}': decimal {(decimalSuccess ? expected.ToString(CultureInfo.InvariantCulture) : "fails")}, BigInteger whole part {(bigIntegerSuccess ? expectedWhole.ToString(CultureInfo.InvariantCulture) : "fails")}, BigDecimal {(success ? actual.ToString(null, CultureInfo.InvariantCulture) : "fails")}");

                        failures.Check(
                            BigDecimal.TryParse(s.AsSpan(), style, info, out var spanResult) == success && spanResult == actual,
                            () => $"{name} [{style}] '{Escape(s)}': the span overload differs");
                    }
                }
            }
        }

        failures.AssertNone();

        // Every runtime matches at least the separator of the culture itself and a regular space to U+00A0, so many of the inputs parse.
        Assert.AreEqual(4275, cases);
        Assert.IsTrue(accepted > cases / 5, $"only {accepted} of {cases} inputs parsed");
#if NET9_0_OR_GREATER || NETFRAMEWORK
        Assert.AreEqual(0, bigIntegerRejected, "BigInteger rejected whole parts that decimal accepted");
#endif
    }

    [TestMethod]
    public void TheirOwnSeparatorsParse()
    {
        // Input with the separators of the culture itself parses on every runtime, in number and currency styles, except currency input without a currency
        // symbol before the number if the currency group separator is the number decimal separator, which is then read as the decimal separator like
        // decimal parsing does.
        foreach (var (name, info) in Cultures)
        {
            string g = info.NumberGroupSeparator;
            string d = info.NumberDecimalSeparator;
            string n = info.NegativeSign;

            Oracle.AssertValue(123456, -2, BigDecimal.Parse($"1{g}234{d}56", NumberStyles.Number, info), name);
            Oracle.AssertValue(-12345678, -1, BigDecimal.Parse($"{n}1{g}234{g}567{d}8", NumberStyles.Number, info), name);
            Oracle.AssertValue(-12345678, -1, BigDecimal.Parse($"1{g}234{g}567{d}8{n}", NumberStyles.Number, info), name);

            string cg = info.CurrencyGroupSeparator;
            string cd = info.CurrencyDecimalSeparator;
            string symbol = info.CurrencySymbol;

            foreach (string s in new[] { $"1{cg}234{cd}56 {symbol}", $"1{cg}234{cd}56\u00A0{symbol}" })
            {
                if (cg == d)
                {
                    Assert.IsFalse(decimal.TryParse(s, NumberStyles.Currency, info, out _), name);
                    Assert.IsFalse(BigDecimal.TryParse(s, NumberStyles.Currency, info, out _), name);
                }
                else
                {
                    Oracle.AssertValue(123456, -2, BigDecimal.Parse(s, NumberStyles.Currency, info), name);
                }
            }

            Oracle.AssertValue(-123456, -2, BigDecimal.Parse($"{n}{symbol}1{cg}234{cd}56", NumberStyles.Currency, info), name);
            Oracle.AssertValue(-123456, -2, BigDecimal.Parse($"({symbol} 1{cg}234{cd}56)", NumberStyles.Currency, info), name);
        }
    }

    [TestMethod]
    public void FormattedOutputRoundTrips()
    {
        var random = new Random(91);
        int cases = 0;
        int parsed = 0;

        foreach (var (name, info) in Cultures)
        {
            for (int positivePattern = 0; positivePattern <= 3; positivePattern++)
            {
                for (int negativePattern = 0; negativePattern <= 15; negativePattern++)
                {
                    var copy = (NumberFormatInfo)info.Clone();
                    copy.CurrencyPositivePattern = positivePattern;
                    copy.CurrencyNegativePattern = negativePattern;
                    copy.NumberNegativePattern = negativePattern % 5;

                    for (int i = 0; i < 5; i++)
                    {
                        long mantissa = (long)random.Next() * random.Next(1, 1000) * (i % 2 is 0 ? 1 : -1);
                        var value = new BigDecimal(mantissa, -2);
                        string s = value.ToString("C2", copy);
                        string context = $"{name} +{positivePattern} -{negativePattern} '{Escape(s)}'";

                        // Like decimal parsing, the "C" output of cultures whose number decimal separator is the currency group separator (en-AT and en-FI
                        // on ICU) does not parse with a group separator and no currency symbol before the number, where it is read as a decimal separator.
                        if (decimal.TryParse(s, NumberStyles.Currency, copy, out decimal expected))
                        {
                            Oracle.AssertValue(mantissa, -2, BigDecimal.Parse(s, NumberStyles.Currency, copy), context);
                            Oracle.AssertValue(expected, BigDecimal.Parse(s, NumberStyles.Currency, copy), context + " decimal");
                            parsed++;
                        }
                        else
                        {
                            Assert.IsFalse(BigDecimal.TryParse(s, NumberStyles.Currency, copy, out _), context);
                            Assert.IsTrue(copy.NumberDecimalSeparator == copy.CurrencyGroupSeparator && s.Contains(copy.CurrencyGroupSeparator), context);
                        }

                        s = value.ToString("N2", copy);
                        Oracle.AssertValue(mantissa, -2, BigDecimal.Parse(s, NumberStyles.Number | NumberStyles.AllowParentheses, copy), $"{name} '{Escape(s)}'");
                        cases++;
                    }
                }
            }
        }

        Assert.AreEqual(Cultures.Length * 4 * 16 * 5, cases);
        Assert.IsTrue(parsed > cases * 9 / 10, $"only {parsed} of {cases} parsed");
    }

    /// <summary>
    /// Pins how currency styles read the separators of cultures whose currency separators differ from their number separators: like decimal parsing, the
    /// number separators are also accepted without a currency symbol before the number, and where the number decimal separator is the currency group
    /// separator (en-AT on ICU) it is a decimal separator then, so that neither the currency nor the number format of a number with group separators parses.
    /// The format infos mirror the cultures, which are also checked where the runtime has them with the same separators.
    /// </summary>
    [TestMethod]
    public void CurrencyStylesAcceptTheNumberSeparatorsLikeDecimal()
    {
        (string Culture, string Mirror, string Input, string? Expected)[] cases = [
            ("de-AT", "de-AT", "1\u00A0234,56", "1234.56"),
            ("fr-CH", "fr-CH", "1234,56", "1234.56"),
            ("en-AT", "en-AT (ICU)", "1234,56", "1234.56"),
            ("en-AT", "en-AT (ICU)", "1,234.56", null),
            ("en-AT", "en-AT (ICU)", "1.234,56", null),
        ];

        int realCultures = 0;

        foreach (var (culture, mirror, input, expected) in cases)
        {
            var mirrorInfo = Array.Find(Cultures, c => c.Name == mirror).Info;
            var infos = new List<NumberFormatInfo> { mirrorInfo };

            if (TryGetCultureFormat(culture) is { } real && HasSameSeparators(real, mirrorInfo))
            {
                infos.Add(real);
                realCultures++;
            }

            foreach (var info in infos)
            {
                string context = $"{culture} '{Escape(input)}' ({(info == mirrorInfo ? "mirror" : "culture")})";

                if (expected is null)
                {
                    Assert.ThrowsExactly<FormatException>(() => decimal.Parse(input, NumberStyles.Any, info), context);
                    Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(input, NumberStyles.Any, info), context);
                }
                else
                {
                    Assert.AreEqual(decimal.Parse(expected, CultureInfo.InvariantCulture), decimal.Parse(input, NumberStyles.Any, info), context);
                    Assert.AreEqual(FormattingTestData.ParseValue(expected), BigDecimal.Parse(input, NumberStyles.Any, info), context);
                }
            }
        }

        // .NET Framework has these cultures, with other separators for en-AT, and the test project runs in invariant globalization mode on .NET.
#if NETFRAMEWORK
        Assert.IsTrue(realCultures >= 2, $"only {realCultures} real cultures checked");
#endif

        static NumberFormatInfo? TryGetCultureFormat(string name)
        {
            try
            {
                return CultureInfo.GetCultureInfo(name).NumberFormat;
            }
            catch (CultureNotFoundException)
            {
                return null;
            }
        }

        static bool HasSameSeparators(NumberFormatInfo a, NumberFormatInfo b) =>
            a.NumberDecimalSeparator == b.NumberDecimalSeparator && a.NumberGroupSeparator == b.NumberGroupSeparator &&
            a.CurrencyDecimalSeparator == b.CurrencyDecimalSeparator && a.CurrencyGroupSeparator == b.CurrencyGroupSeparator;
    }

    // Inputs with the typed group separator and their whole part. In currency styles, the number separators in them are only accepted without a currency
    // symbol before the number (which BigInteger parsing of the whole part does not see, but decimal parsing then rejects).
    private static IEnumerable<(string Input, string Whole)> GetInputs(NumberFormatInfo info, string g)
    {
        string d = info.NumberDecimalSeparator;
        string n = info.NegativeSign;
        string symbol = info.CurrencySymbol;

        yield return ($"1{g}234", $"1{g}234");
        yield return ($"12{g}345{g}678", $"12{g}345{g}678");
        yield return ($"1{g}234{d}56", $"1{g}234");
        yield return ($"{n}1{g}234{g}567{d}8", $"1{g}234{g}567");
        yield return ($"1{g}234{d}56{n}", $"1{g}234");
        yield return ($"1{g}2{g}3", $"1{g}2{g}3");
        yield return ($"1{g}{g}234", $"1{g}{g}234");
        yield return ($"(1{g}234)", $"1{g}234");
        yield return ($"1{g}234 {symbol}", $"1{g}234");
        yield return ($"{symbol}1{g}234{d}56", $"1{g}234");
        yield return ($"{symbol} 1{g}234{d}56", $"1{g}234");
        yield return ($"{n}1{g}234{d}56 {symbol}", $"1{g}234");
        yield return ($"1{g}234{d}5E1", $"1{g}234");
        yield return ($" 1{g}000{g}000 ", $"1{g}000{g}000");
        yield return ($"1{g}000{d}000", $"1{g}000");
    }

    private static NumberFormatInfo Create(string decimalSeparator, string groupSeparator, string currencyDecimalSeparator, string currencyGroupSeparator, string symbol, string negativeSign)
    {
        var info = new NumberFormatInfo {
            NumberDecimalSeparator = decimalSeparator,
            NumberGroupSeparator = groupSeparator,
            CurrencyDecimalSeparator = currencyDecimalSeparator,
            CurrencyGroupSeparator = currencyGroupSeparator,
            CurrencySymbol = symbol,
            NegativeSign = negativeSign,
        };

        return NumberFormatInfo.ReadOnly(info);
    }

    private static string Escape(string s) => string.Concat(s.Select(c => c < 127 && c >= ' ' ? c.ToString() : $"U+{(int)c:X4}"));
}
