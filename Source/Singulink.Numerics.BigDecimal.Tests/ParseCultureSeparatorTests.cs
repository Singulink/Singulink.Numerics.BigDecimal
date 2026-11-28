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
/// <item>Currency styles for format infos whose number and currency separators differ: decimal also accepts the number separators there and BigDecimal only the
/// currency separators. Where the number decimal separator equals the currency group separator (en-AT and similar), decimal treats it as a decimal separator
/// and BigDecimal as a group separator ("88,572" is 88.572 and 88572), and decimal cannot parse the "C" format output of such cultures.</item>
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
                    bool currency = (style & NumberStyles.AllowCurrencySymbol) is not 0;

                    // See the remarks about currency styles for format infos whose number and currency separators differ.
                    if (currency && (info.NumberDecimalSeparator != info.CurrencyDecimalSeparator || info.NumberGroupSeparator != info.CurrencyGroupSeparator))
                        continue;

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
        Assert.AreEqual(3915, cases);
        Assert.IsTrue(accepted > cases / 5, $"only {accepted} of {cases} inputs parsed");
#if NET9_0_OR_GREATER || NETFRAMEWORK
        Assert.AreEqual(0, bigIntegerRejected, "BigInteger rejected whole parts that decimal accepted");
#endif
    }

    [TestMethod]
    public void TheirOwnSeparatorsParse()
    {
        // Input with the separators of the culture itself parses on every runtime, in number and currency styles.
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

            Oracle.AssertValue(123456, -2, BigDecimal.Parse($"1{cg}234{cd}56 {symbol}", NumberStyles.Currency, info), name);
            Oracle.AssertValue(123456, -2, BigDecimal.Parse($"1{cg}234{cd}56\u00A0{symbol}", NumberStyles.Currency, info), name);
            Oracle.AssertValue(-123456, -2, BigDecimal.Parse($"{n}{symbol}1{cg}234{cd}56", NumberStyles.Currency, info), name);
            Oracle.AssertValue(-123456, -2, BigDecimal.Parse($"({symbol} 1{cg}234{cd}56)", NumberStyles.Currency, info), name);
        }
    }

    [TestMethod]
    public void FormattedOutputRoundTrips()
    {
        var random = new Random(91);
        int cases = 0;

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
                        Oracle.AssertValue(mantissa, -2, BigDecimal.Parse(s, NumberStyles.Currency, copy), context);

                        // See the remarks about the number decimal separator being the currency group separator.
                        if (copy.NumberDecimalSeparator != copy.CurrencyGroupSeparator)
                            Oracle.AssertValue(decimal.Parse(s, NumberStyles.Currency, copy), BigDecimal.Parse(s, NumberStyles.Currency, copy), context + " decimal");

                        s = value.ToString("N2", copy);
                        Oracle.AssertValue(mantissa, -2, BigDecimal.Parse(s, NumberStyles.Number | NumberStyles.AllowParentheses, copy), $"{name} '{Escape(s)}'");
                        cases++;
                    }
                }
            }
        }

        Assert.AreEqual(Cultures.Length * 4 * 16 * 5, cases);
    }

    // Inputs with the typed group separator and their whole part. Currency styles are only used where the currency separators equal the number separators.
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
