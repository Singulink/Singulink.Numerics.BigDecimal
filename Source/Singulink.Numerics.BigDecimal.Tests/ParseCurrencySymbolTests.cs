using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests parsing a trailing currency symbol that ends with the decimal separator, such as "kr." or "ج.س." in cultures whose decimal separator is a period
/// (i.e. ar-SD and dv-MV on .NET Framework). Parsing used to stop at the trailing separator and fail, so the "C" format output of such cultures could not be
/// parsed back.
/// </summary>
[PrefixTestClass]
public class ParseCurrencySymbolTests
{
    private const int Values = 40;

    private static readonly (string Name, NumberFormatInfo Info)[] SymbolsEndingWithSeparator = [
        ("kr.", new NumberFormatInfo { CurrencySymbol = "kr." }),
        ("ar-SD like", new NumberFormatInfo { CurrencySymbol = "\u062C.\u0633.", NumberGroupSeparator = ",", CurrencyGroupSeparator = "," }),
        ("dv-MV like", new NumberFormatInfo { CurrencySymbol = "\u0783.", CurrencyGroupSeparator = "," }),
        ("comma", new NumberFormatInfo { CurrencySymbol = "kr,", NumberDecimalSeparator = ",", CurrencyDecimalSeparator = ",", NumberGroupSeparator = ".", CurrencyGroupSeparator = "." }),
        ("multi-char", new NumberFormatInfo { CurrencySymbol = "kr<>", NumberDecimalSeparator = "<>", CurrencyDecimalSeparator = "<>" }),
        ("currency separator differs", new NumberFormatInfo { CurrencySymbol = "kr.", CurrencyDecimalSeparator = ",", CurrencyGroupSeparator = " " }),
    ];

    [TestMethod]
    public void CurrencyFormatRoundTrips()
    {
        var random = new Random(77);
        int cases = 0;

        foreach (var (name, template) in SymbolsEndingWithSeparator)
        {
            for (int positivePattern = 0; positivePattern <= 3; positivePattern++)
            {
                for (int negativePattern = 0; negativePattern <= 15; negativePattern++)
                {
                    var info = (NumberFormatInfo)template.Clone();
                    info.CurrencyPositivePattern = positivePattern;
                    info.CurrencyNegativePattern = negativePattern;

                    for (int i = 0; i < Values; i++)
                    {
                        // Two decimals so that "C2" is exact, with group separators for the larger values.
                        var mantissa = new BigInteger(random.Next()) * random.Next(1, 100000) * (i % 2 is 0 ? 1 : -1);
                        var value = new BigDecimal(mantissa, -2);
                        string s = value.ToString("C2", info);
                        string context = $"{name} +{positivePattern} -{negativePattern} '{s}'";

                        Assert.IsTrue(BigDecimal.TryParse(s, NumberStyles.Currency, info, out var parsed), context);
                        Oracle.AssertValue(mantissa, -2, parsed, context);
                        Oracle.AssertValue(mantissa, -2, BigDecimal.Parse(s.AsSpan(), NumberStyles.Currency, info), context);

                        // decimal parses the same text to the same value (the values fit in a decimal).
                        Oracle.AssertValue(decimal.Parse(s, NumberStyles.Currency, info), parsed, context + " decimal");
                        cases++;
                    }
                }
            }
        }

        Assert.AreEqual(SymbolsEndingWithSeparator.Length * 4 * 16 * Values, cases);
    }

    [TestMethod]
    public void TrailingSymbolEndingWithSeparator()
    {
        var info = new NumberFormatInfo { CurrencySymbol = "kr." };

        (string Input, long Mantissa, int Exponent)[] cases = [
            ("5kr.", 5, 0),
            ("5 kr.", 5, 0),
            ("5.kr.", 5, 0),
            ("5. kr.", 5, 0),
            ("1,234.50 kr.", 12345, -1),
            ("-5 kr.", -5, 0),
            ("5- kr.", -5, 0),
            ("5 kr.-", -5, 0),
            ("(5 kr.)", -5, 0),
            ("kr.5", 5, 0),
            (".5kr.", 5, -1),
        ];

        foreach (var (input, mantissa, exponent) in cases)
            Oracle.AssertValue(mantissa, exponent, BigDecimal.Parse(input, NumberStyles.Currency, info), input);

        Oracle.AssertValue(5, 3, BigDecimal.Parse("5E3 kr.", NumberStyles.Currency | NumberStyles.AllowExponent, info), "5E3 kr.");

        // Only one currency symbol, the symbol must be allowed by the style, and the rest must still be a number.
        foreach (string input in new[] { "kr.5kr.", "5kr.kr.", "kr.", ".kr.", "5x kr.", "5..kr." })
            Assert.IsFalse(BigDecimal.TryParse(input, NumberStyles.Currency, info, out _), input);

        Assert.IsFalse(BigDecimal.TryParse("5 kr.", NumberStyles.Number, info, out _));

        // Out of range values are still reported as such.
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Parse("10E2147483647 kr.", NumberStyles.Currency | NumberStyles.AllowExponent, info));
    }

    [TestMethod]
    public void InputThatParsedBeforeIsUnchanged()
    {
        // The symbol is only removed if parsing fails without removing it, so input that parsed before keeps its value: with "." as the currency symbol and
        // the decimal separator, a trailing "." is still the decimal separator (and the result is the same as without currency symbols allowed), and with a
        // symbol that contains digits the digits are still part of the number.
        var periodSymbol = new NumberFormatInfo { CurrencySymbol = "." };

        foreach (string input in new[] { "5.", "5,.", "1,234.", "1,234.5", "5,,.", "0,000." })
        {
            bool expected = BigDecimal.TryParse(input, NumberStyles.Number, periodSymbol, out var expectedValue);
            bool actual = BigDecimal.TryParse(input, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, periodSymbol, out var actualValue);

            if (expected)
            {
                Assert.IsTrue(actual, input);
                Oracle.AssertValue(expectedValue, actualValue, input);
            }
        }

        var digitSymbol = new NumberFormatInfo { CurrencySymbol = "0." };
        Oracle.AssertValue(10, 0, BigDecimal.Parse("10.", NumberStyles.Currency, digitSymbol), "10.");
        Oracle.AssertValue(10, 0, BigDecimal.Parse("10.", NumberStyles.Number, digitSymbol), "10. Number");
        Oracle.AssertValue(50, 0, BigDecimal.Parse("50.", NumberStyles.Currency, digitSymbol), "50.");

        // Where the first attempt fails, the symbol is removed (the "0" is not part of the number then).
        Oracle.AssertValue(15, -1, BigDecimal.Parse("1.50.", NumberStyles.Currency, digitSymbol), "1.50.");
    }
}
