using System;
using System.Globalization;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the matching of the sign of the number: a hyphen-minus also matches a negative sign that is a single minus sign like character (i.e. U+2212 MINUS
/// SIGN, the negative sign of sv-SE, nb-NO, fi-FI and others with ICU), like <see cref="decimal"/> parsing on .NET 5 and later, and unusual signs keep
/// parsing like they did in version 3.6.0.
/// </summary>
[PrefixTestClass]
public class ParseSignTests
{
    private const NumberStyles AllStyles = NumberStyles.Any & ~NumberStyles.AllowHexSpecifier;

    // The negative signs for which .NET 5+ also accepts a hyphen-minus.
    private static readonly string[] MinusSigns = ["\u2012", "\u207B", "\u208B", "\u2212", "\u2796", "\uFE63", "\uFF0D"];

    // Dashes and other negative signs for which it does not.
    private static readonly string[] OtherSigns = ["\u2010", "\u2011", "\u2013", "\u2014", "\u058A", "\u2212\u2212", "--", "~"];

    [TestMethod]
    public void HyphenMatchesMinusSignLikeNegativeSigns()
    {
        foreach (string negativeSign in MinusSigns)
        {
            var info = new NumberFormatInfo { NegativeSign = negativeSign };
            string context = $"U+{(int)negativeSign[0]:X4}";

            (string Input, NumberStyles Style, long Mantissa, int Exponent)[] cases = [
                ("-5", NumberStyles.Number, -5, 0),
                ("5-", NumberStyles.Number, -5, 0),
                ("-1,234.5", NumberStyles.Number, -12345, -1),
                (" - 5 ", NumberStyles.Number, -5, 0),
                ("-\u00A45", NumberStyles.Currency, -5, 0),
                ("\u00A4-5", NumberStyles.Currency, -5, 0),
                ("5\u00A4-", NumberStyles.Currency, -5, 0),
                ("-5E2", NumberStyles.Float, -5, 2),
                ("5E2-", AllStyles, -5, 2),
                ("-0", NumberStyles.Number, 0, 0),
            ];

            foreach (var (input, style, mantissa, exponent) in cases)
            {
                Oracle.AssertValue(mantissa, exponent, BigDecimal.Parse(input, style, info), $"{context} '{input}'");
                Oracle.AssertValue(mantissa, exponent, BigDecimal.Parse(input.AsSpan(), style, info), $"{context} '{input}' span");

                // decimal implements the same rule on .NET 5+ (the "- 5" whitespace is a known difference, see ParsingOracleTests).
#if NET
                if (input is not " - 5 ")
                    Oracle.AssertValue(decimal.Parse(input, style, info), BigDecimal.Parse(input, style, info), $"{context} '{input}' decimal");
#endif
            }

            // The negative sign itself still works, and so does the positive sign.
            Oracle.AssertValue(-5, 0, BigDecimal.Parse(negativeSign + "5", NumberStyles.Number, info), context);
            Oracle.AssertValue(5, 0, BigDecimal.Parse("+5", NumberStyles.Number, info), context);

            // Only one sign is allowed, and parentheses already make the value negative.
            foreach (string input in new[] { "--5", "-" + negativeSign + "5", negativeSign + "-5", "+-5", "-5-", "-5" + negativeSign, "(-5)", "(5-)", "-", "5--" })
                Assert.IsFalse(BigDecimal.TryParse(input, AllStyles, info, out _), $"{context} '{input}'");

            // The sign must be allowed by the style.
            Assert.IsFalse(BigDecimal.TryParse("-5", NumberStyles.AllowTrailingSign, info, out _), context);
            Assert.IsFalse(BigDecimal.TryParse("5-", NumberStyles.AllowLeadingSign, info, out _), context);
        }
    }

    [TestMethod]
    public void HyphenIsNotMatchedIfAnotherSymbolContainsOne()
    {
        // A hyphen-minus could also be part of these symbols (decimal reads "9000-" as 9000 with a hyphen-minus group separator), so it only matches them, as
        // in version 3.6.0.
        NumberFormatInfo[] infos = [
            new NumberFormatInfo { NegativeSign = "\u2212", NumberGroupSeparator = "-", CurrencyGroupSeparator = "-" },
            new NumberFormatInfo { NegativeSign = "\u2212", NumberGroupSeparator = "-" },
            new NumberFormatInfo { NegativeSign = "\u2212", CurrencyGroupSeparator = "-" },
            new NumberFormatInfo { NegativeSign = "\u2212", NumberDecimalSeparator = "-" },
            new NumberFormatInfo { NegativeSign = "\u2212", CurrencyDecimalSeparator = "-" },
            new NumberFormatInfo { NegativeSign = "\u2212", CurrencySymbol = "-$" },
            new NumberFormatInfo { NegativeSign = "\u2212", PositiveSign = "+-" },
        ];

        foreach (var info in infos)
        {
            foreach (string input in new[] { "-5", "9000-", "-1.5", "--$902" })
            {
                // Currency styles accept both decimal separators, so a hyphen-minus that is one of them is the decimal separator there ("-5" is 0.5).
                bool success = BigDecimal.TryParse(input, AllStyles, info, out var result);

                if (info.NumberDecimalSeparator is not "-" && info.CurrencyDecimalSeparator is not "-")
                    Assert.IsFalse(success, input);
                else if (input is "-5")
                    Oracle.AssertValue(0.5m, result, input);
                else if (input is "9000-")
                    Oracle.AssertValue(9000m, result, input);
                else
                    Assert.IsFalse(success, input);
            }

            Oracle.AssertValue(-5, 0, BigDecimal.Parse("\u22125", AllStyles, info), "\u22125");
        }

        var groupHyphen = infos[0];
        Oracle.AssertValue(9000, 0, BigDecimal.Parse("9-000", NumberStyles.Number, groupHyphen), "9-000");
    }

    /// <summary>
    /// Sets each symbol that the hyphen-minus rule inspects, one at a time, to a value that contains a hyphen-minus without being one (a symbol that is
    /// exactly "-" can be matched before the sign is, which hides whether the rule inspects it, i.e. "-5" is 0.5 with a "-" decimal separator).
    /// </summary>
    [TestMethod]
    public void EachInspectedSymbolContainingAHyphenStopsTheHyphenMatching()
    {
        // (symbol, value, input that uses the symbol, its style, its value)
        (string Symbol, Action<NumberFormatInfo> Set, string Input, NumberStyles Style, long Mantissa, int Exponent)[] symbols = [
            ("PositiveSign", i => i.PositiveSign = "+-", "+-5", NumberStyles.Number, 5, 0),
            ("NumberDecimalSeparator", i => i.NumberDecimalSeparator = ".-", "5.-25", NumberStyles.Number, 525, -2),
            ("NumberGroupSeparator", i => i.NumberGroupSeparator = ",-", "1,-234", NumberStyles.Number, 1234, 0),
            ("CurrencyDecimalSeparator", i => i.CurrencyDecimalSeparator = ".-", "\u00A45.-25", NumberStyles.Currency, 525, -2),
            ("CurrencyGroupSeparator", i => i.CurrencyGroupSeparator = ",-", "\u00A41,-234", NumberStyles.Currency, 1234, 0),
            ("CurrencySymbol", i => i.CurrencySymbol = "x-y", "x-y5", NumberStyles.Currency, 5, 0),
        ];

        (string Input, NumberStyles Style)[] hyphenInputs = [
            ("-5", NumberStyles.Number),
            ("5-", NumberStyles.Number),
            ("-5", NumberStyles.Float),
            ("-5", AllStyles),
            ("5-", AllStyles),
        ];

        // With only the minus sign like negative sign, the hyphen-minus is the negative sign, like in decimal parsing on .NET 5 and later.
        var control = new NumberFormatInfo { NegativeSign = "\u2212" };

        foreach (var (input, style) in hyphenInputs)
        {
            Oracle.AssertValue(-5, 0, BigDecimal.Parse(input, style, control), $"control '{input}' [{style}]");
#if NET
            Oracle.AssertValue(decimal.Parse(input, style, control), BigDecimal.Parse(input, style, control), $"control '{input}' [{style}] decimal");
#endif
        }

        foreach (var (symbol, set, symbolInput, symbolStyle, mantissa, exponent) in symbols)
        {
            var info = new NumberFormatInfo { NegativeSign = "\u2212" };
            set(info);
            info = NumberFormatInfo.ReadOnly(info);

            // The hyphen-minus is not the negative sign, unlike in decimal parsing, which only looks at the negative sign (see ParseCultureSeparatorTests).
            foreach (var (input, style) in hyphenInputs)
                Assert.IsFalse(BigDecimal.TryParse(input, style, info, out _), $"{symbol} '{input}' [{style}]");

            // The negative sign and the symbol itself still parse.
            foreach (var (input, style, m, e) in new[] { ("\u22125", NumberStyles.Number, -5L, 0), ("5\u2212", NumberStyles.Number, -5L, 0), (symbolInput, symbolStyle, mantissa, exponent) })
            {
                Oracle.AssertValue(m, e, BigDecimal.Parse(input, style, info), $"{symbol} '{input}' [{style}]");
#if NET
                Oracle.AssertValue(decimal.Parse(input, style, info), BigDecimal.Parse(input, style, info), $"{symbol} '{input}' [{style}] decimal");
#endif
            }
        }
    }

    [TestMethod]
    public void ExponentSignIsParsedByTheRuntime()
    {
        // The exponent is parsed by int parsing of the runtime, which accepts a hyphen-minus for these negative signs on .NET 5+ but not on .NET Framework.
        foreach (string negativeSign in MinusSigns)
        {
            var info = new NumberFormatInfo { NegativeSign = negativeSign };
            bool runtimeAccepts = int.TryParse("-1", NumberStyles.AllowLeadingSign, info, out int e) && e is -1;

            Assert.AreEqual(runtimeAccepts, BigDecimal.TryParse("5E-1", NumberStyles.Float, info, out var result), negativeSign);
            Assert.AreEqual(runtimeAccepts, BigDecimal.TryParse("-5E-1", NumberStyles.Float, info, out var negative), negativeSign);

            if (runtimeAccepts)
            {
                Oracle.AssertValue(5, -1, result, negativeSign);
                Oracle.AssertValue(-5, -1, negative, negativeSign);
            }

            Oracle.AssertValue(-5, -1, BigDecimal.Parse($"-5E{negativeSign}1", NumberStyles.Float, info), negativeSign);
        }
    }

    [TestMethod]
    public void HyphenDoesNotMatchOtherNegativeSigns()
    {
        foreach (string negativeSign in OtherSigns)
        {
            var info = new NumberFormatInfo { NegativeSign = negativeSign };

            foreach (string input in new[] { "-5", "5-", "-1.5", "\u00A4-5" })
                Assert.IsFalse(BigDecimal.TryParse(input, AllStyles, info, out _), $"'{negativeSign}' '{input}'");

            Oracle.AssertValue(-5, 0, BigDecimal.Parse(negativeSign + "5", AllStyles, info), negativeSign);
        }

        // The substitution only goes one way: a minus sign does not match a hyphen-minus negative sign.
        Assert.IsFalse(BigDecimal.TryParse("\u22125", AllStyles, NumberFormatInfo.InvariantInfo, out _));
        Assert.IsFalse(BigDecimal.TryParse("5\u2212", AllStyles, NumberFormatInfo.InvariantInfo, out _));
    }

    [TestMethod]
    public void SignsThatAreHyphenMinusKeepTheirMeaning()
    {
        // A hyphen-minus positive sign matches first, so "-" is a positive sign of the number and does not become the minus sign (as in version 3.6.0). The
        // exponent is whatever int parsing of the runtime makes of it: .NET 8 to 10 treat "-10" as negative there and .NET Framework and .NET 11 as positive.
        var minusPositiveHyphen = new NumberFormatInfo { NegativeSign = "\u2212", PositiveSign = "-" };
        int exponent = int.Parse("-10", NumberStyles.AllowLeadingSign, minusPositiveHyphen);
        Assert.AreEqual(10, Math.Abs(exponent));
        Oracle.AssertValue(5, 0, BigDecimal.Parse("-5", NumberStyles.Float, minusPositiveHyphen), "-5");
        Oracle.AssertValue(5, 0, BigDecimal.Parse("5-", NumberStyles.Float | NumberStyles.AllowTrailingSign, minusPositiveHyphen), "5-");
        Oracle.AssertValue(5, exponent, BigDecimal.Parse("5e-10", NumberStyles.Float, minusPositiveHyphen), "5e-10");
        Oracle.AssertValue(-5, exponent, BigDecimal.Parse("\u22125e-10", NumberStyles.Float, minusPositiveHyphen), "\u22125e-10");

        // With "--" as the negative sign and "-" as the positive sign, the exponent sign is also whatever int parsing of the runtime makes of it (version 3.6.0
        // parsed "1E--5" as 1E-5 on .NET 11 and rejected it on .NET Framework and .NET 8 to 10).
        var doubleHyphen = new NumberFormatInfo { NegativeSign = "--", PositiveSign = "-" };
        bool runtimeAccepts = int.TryParse("--5", NumberStyles.AllowLeadingSign, doubleHyphen, out exponent);
        Assert.AreEqual(runtimeAccepts, BigDecimal.TryParse("1E--5", NumberStyles.Float, doubleHyphen, out var result));

        if (runtimeAccepts)
            Oracle.AssertValue(1, exponent, result, "1E--5");

        Oracle.AssertValue(5, 0, BigDecimal.Parse("-5", NumberStyles.Float, doubleHyphen), "-5");
    }

    [TestMethod]
    public void ParenthesisSignsAndSymbols()
    {
        // A negative sign or currency symbol that is an opening parenthesis without a closing one parses as the sign or symbol, as in version 3.6.0.
        var negativeParenthesis = new NumberFormatInfo { NegativeSign = "(" };
        Oracle.AssertValue(-5, 0, BigDecimal.Parse("(5", AllStyles, negativeParenthesis), "negative sign (");
        Oracle.AssertValue(-5, 0, BigDecimal.Parse("(5", NumberStyles.Number, negativeParenthesis), "negative sign ( Number");
        Oracle.AssertValue(-5, 0, BigDecimal.Parse("(5)", AllStyles, negativeParenthesis), "negative sign ( with parentheses");

        var symbolParenthesis = new NumberFormatInfo { CurrencySymbol = "(" };
        Oracle.AssertValue(5, 0, BigDecimal.Parse("(5", AllStyles, symbolParenthesis), "currency symbol (");
        Oracle.AssertValue(5, 0, BigDecimal.Parse("(5", NumberStyles.Currency, symbolParenthesis), "currency symbol ( Currency");
    }

    [TestMethod]
    public void EmptySigns()
    {
        // An empty sign matches anywhere, so it takes the place of the sign and a further sign is rejected (as in version 3.6.0; decimal ignores empty signs,
        // which is a known difference). Input without a sign parses normally.
        var emptyPositive = new NumberFormatInfo { PositiveSign = string.Empty };
        Oracle.AssertValue(5, 0, BigDecimal.Parse("5", NumberStyles.Number, emptyPositive), "5");
        Oracle.AssertValue(15, -1, BigDecimal.Parse(" 1.5 ", NumberStyles.Number, emptyPositive), "1.5");
        Assert.IsFalse(BigDecimal.TryParse("-5", NumberStyles.Number, emptyPositive, out _));
        Assert.IsFalse(BigDecimal.TryParse("5-", NumberStyles.Number, emptyPositive, out _));

        var emptyPositiveMinus = new NumberFormatInfo { PositiveSign = string.Empty, NegativeSign = "\u2212" };
        Assert.IsFalse(BigDecimal.TryParse("-5", NumberStyles.Number, emptyPositiveMinus, out _));
        Assert.IsFalse(BigDecimal.TryParse("\u22125", NumberStyles.Number, emptyPositiveMinus, out _));

        var emptyNegative = new NumberFormatInfo { NegativeSign = string.Empty };
        Oracle.AssertValue(5, 0, BigDecimal.Parse("5", NumberStyles.Number, emptyNegative), "5");
        Oracle.AssertValue(5, 0, BigDecimal.Parse("+5", NumberStyles.Number, emptyNegative), "+5");
        Assert.IsFalse(BigDecimal.TryParse("-5", NumberStyles.Number, emptyNegative, out _));
    }
}
