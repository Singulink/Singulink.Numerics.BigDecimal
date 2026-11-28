using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests formatting with format infos that mirror the number format data of real cultures against <see cref="decimal"/> formatting. The test project runs
/// in invariant globalization mode, so the culture data is copied into hand-built format infos.
/// </summary>
/// <remarks>
/// The values were printed by a separate program without invariant globalization on Windows 11: "ICU" is the data of .NET 8.0.33 and .NET 11.0 (which
/// were identical for these cultures) and "NLS" the data of .NET Framework 4.8.9363. NLS differs a lot: it has none of the bidi marks in the signs, Latin
/// separators for the Arabic cultures, different patterns and two decimal digits for numbers and percentages where ICU has three.
/// </remarks>
[PrefixTestClass]
public class FormattingCultureDataTests
{
    private static readonly (string Name, Func<NumberFormatInfo> Create)[] Cultures = [
        // Arabic letter mark before the signs, Arabic decimal and group separators and a percent symbol followed by an Arabic letter mark.
        (
            "ar-SA (ICU)",
            () => new() {
                NegativeSign = "\u061C-",
                PositiveSign = "\u061C+",
                NumberDecimalSeparator = "\u066B",
                NumberGroupSeparator = "\u066C",
                NumberDecimalDigits = 3,
                NumberNegativePattern = 1,
                CurrencySymbol = "\u0631.\u0633.\u200F",
                CurrencyDecimalSeparator = "\u066B",
                CurrencyGroupSeparator = "\u066C",
                CurrencyDecimalDigits = 2,
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentSymbol = "\u066A\u061C",
                PerMilleSymbol = "\u0609",
                PercentDecimalSeparator = "\u066B",
                PercentGroupSeparator = "\u066C",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),
        (
            "ar-SA (NLS)",
            () => new() {
                CurrencySymbol = "\u20C1",
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 12,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // Left-to-right mark followed by a minus sign (U+2212), a currency symbol of letters and no currency decimals.
        (
            "fa-IR (ICU)",
            () => new() {
                NegativeSign = "\u200E\u2212",
                PositiveSign = "\u200E+",
                NumberDecimalSeparator = "\u066B",
                NumberGroupSeparator = "\u066C",
                NumberDecimalDigits = 3,
                NumberNegativePattern = 1,
                CurrencySymbol = "\u0631\u06CC\u0627\u0644",
                CurrencyDecimalSeparator = "\u066B",
                CurrencyGroupSeparator = "\u066C",
                CurrencyDecimalDigits = 0,
                CurrencyPositivePattern = 0,
                CurrencyNegativePattern = 1,
                PercentSymbol = "\u066A",
                PerMilleSymbol = "\u0609",
                PercentDecimalSeparator = "\u066B",
                PercentGroupSeparator = "\u066C",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),
        (
            "fa-IR (NLS)",
            () => new() {
                NumberDecimalSeparator = "/",
                NumberNegativePattern = 3,
                CurrencySymbol = "\u0631\u064A\u0627\u0644",
                CurrencyDecimalSeparator = "/",
                CurrencyPositivePattern = 1,
                CurrencyNegativePattern = 6,
                PercentDecimalSeparator = "/",
                PercentPositivePattern = 0,
                PercentNegativePattern = 11,
            }
        ),

        // Right-to-left mark before the signs.
        (
            "ckb-IR (ICU)",
            () => new() {
                NegativeSign = "\u200F-",
                PositiveSign = "\u200F+",
                NumberDecimalSeparator = "\u066B",
                NumberGroupSeparator = "\u066C",
                NumberDecimalDigits = 3,
                CurrencySymbol = "IRR",
                CurrencyDecimalSeparator = "\u066B",
                CurrencyGroupSeparator = "\u066C",
                CurrencyDecimalDigits = 0,
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentSymbol = "\u066A",
                PerMilleSymbol = "\u0609",
                PercentDecimalSeparator = "\u066B",
                PercentGroupSeparator = "\u066C",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // Left-to-right marks around the percent symbol.
        (
            "ar-AE (ICU)",
            () => new() {
                NegativeSign = "\u200E-",
                PositiveSign = "\u200E+",
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u062F.\u0625.\u200F",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentSymbol = "\u200E%\u200E",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // Left-to-right marks around the minus sign.
        (
            "ps-AF (ICU)",
            () => new() {
                NegativeSign = "\u200E-\u200E",
                PositiveSign = "\u200E+\u200E",
                NumberDecimalSeparator = "\u066B",
                NumberGroupSeparator = "\u066C",
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u060B",
                CurrencyDecimalSeparator = "\u066B",
                CurrencyGroupSeparator = "\u066C",
                CurrencyDecimalDigits = 0,
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 9,
                PercentSymbol = "\u066A",
                PerMilleSymbol = "\u0609",
                PercentDecimalSeparator = "\u066B",
                PercentGroupSeparator = "\u066C",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // Indian grouping (3, then 2 repeating) in all formats.
        (
            "hi-IN (ICU)",
            () => new() {
                NumberGroupSizes = [3, 2],
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u20B9",
                CurrencyGroupSizes = [3, 2],
                CurrencyPositivePattern = 0,
                CurrencyNegativePattern = 1,
                PercentGroupSizes = [3, 2],
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),
        (
            "en-IN (NLS)",
            () => new() {
                NumberGroupSizes = [3, 2],
                CurrencySymbol = "\u20B9",
                CurrencyGroupSizes = [3, 2],
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 12,
                PercentGroupSizes = [3, 2],
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // No-break space group separator and a minus sign (U+2212).
        (
            "sv-SE (ICU)",
            () => new() {
                NegativeSign = "\u2212",
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = "\u00A0",
                NumberDecimalDigits = 3,
                CurrencySymbol = "kr",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = "\u00A0",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = "\u00A0",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // Narrow no-break space group separator.
        (
            "fr-FR (ICU)",
            () => new() {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = "\u202F",
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u20AC",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = "\u202F",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = "\u202F",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // A different decimal separator for currency than for numbers and percentages.
        (
            "fr-CH (ICU)",
            () => new() {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = "\u202F",
                NumberDecimalDigits = 3,
                CurrencySymbol = "CHF",
                CurrencyDecimalSeparator = ".",
                CurrencyGroupSeparator = "\u202F",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = "\u202F",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // Right single quotation mark group separator.
        (
            "de-CH (ICU)",
            () => new() {
                NumberGroupSeparator = "\u2019",
                NumberDecimalDigits = 3,
                CurrencySymbol = "CHF",
                CurrencyGroupSeparator = "\u2019",
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 2,
                PercentGroupSeparator = "\u2019",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // No currency decimals.
        (
            "es-CL (ICU)",
            () => new() {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = ".",
                NumberDecimalDigits = 3,
                CurrencySymbol = "$",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = ".",
                CurrencyDecimalDigits = 0,
                CurrencyPositivePattern = 0,
                CurrencyNegativePattern = 2,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = ".",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // Three currency decimals.
        (
            "ar-KW (ICU)",
            () => new() {
                NegativeSign = "\u061C-",
                PositiveSign = "\u061C+",
                NumberDecimalSeparator = "\u066B",
                NumberGroupSeparator = "\u066C",
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u062F.\u0643.\u200F",
                CurrencyDecimalSeparator = "\u066B",
                CurrencyGroupSeparator = "\u066C",
                CurrencyDecimalDigits = 3,
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentSymbol = "\u066A\u061C",
                PerMilleSymbol = "\u0609",
                PercentDecimalSeparator = "\u066B",
                PercentGroupSeparator = "\u066C",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),
        (
            "ar-KW (NLS)",
            () => new() {
                CurrencySymbol = "\u062F.\u0643.\u200F",
                CurrencyDecimalDigits = 3,
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // A currency symbol that ends with a period.
        (
            "da-DK (ICU)",
            () => new() {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = ".",
                NumberDecimalDigits = 3,
                CurrencySymbol = "kr.",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = ".",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = ".",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 0,
                PercentNegativePattern = 0,
            }
        ),

        // A currency symbol with a narrow no-break space inside and no currency decimals.
        (
            "dyo-SN (ICU)",
            () => new() {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = "\u00A0",
                NumberDecimalDigits = 3,
                CurrencySymbol = "F\u202FCFA",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = "\u00A0",
                CurrencyDecimalDigits = 0,
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = "\u00A0",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // No grouping (a single zero size), six number and percent decimals and a per mille symbol with digits.
        (
            "en-US-POSIX (ICU)",
            () => new() {
                NumberGroupSizes = [0],
                NumberDecimalDigits = 6,
                CurrencySymbol = "$",
                CurrencyGroupSizes = [0],
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 9,
                PerMilleSymbol = "0/00",
                PercentGroupSizes = [0],
                PercentDecimalDigits = 6,
                PercentPositivePattern = 1,
                PercentNegativePattern = 1,
            }
        ),

        // Percent negative pattern 7 ("-% n") with a minus sign (U+2212).
        (
            "eu-ES (ICU)",
            () => new() {
                NegativeSign = "\u2212",
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = ".",
                NumberDecimalDigits = 3,
                CurrencySymbol = "\u20AC",
                CurrencyDecimalSeparator = ",",
                CurrencyGroupSeparator = ".",
                CurrencyPositivePattern = 3,
                CurrencyNegativePattern = 8,
                PercentDecimalSeparator = ",",
                PercentGroupSeparator = ".",
                PercentDecimalDigits = 3,
                PercentPositivePattern = 3,
                PercentNegativePattern = 7,
            }
        ),

        // Trailing number sign, currency negative pattern 13 and percent negative pattern 3.
        (
            "nqo-GN (NLS)",
            () => new() {
                NumberNegativePattern = 3,
                CurrencySymbol = "\u07D6\u07D5.",
                CurrencyPositivePattern = 2,
                CurrencyNegativePattern = 13,
                PercentPositivePattern = 2,
                PercentNegativePattern = 3,
            }
        ),
    ];

    private static readonly string[] Formats = [
        string.Empty,
        "G",
        "F",
        "F0",
        "F3",
        "N",
        "N0",
        "N2",
        "C",
        "C0",
        "C2",
        "C3",
        "P",
        "P0",
        "P1",
        "E",
        "E2",
        "e0",
    ];

    [TestMethod]
    public void CultureDataMatchesDecimal()
    {
        var failures = new Oracle.Failures();
        int multiByteCases = 0;

        foreach (var (name, create) in Cultures)
        {
            var info = create();

            foreach (var (mantissa, exponent) in GetValues())
            {
                foreach (string format in Formats)
                {
                    var (value, d) = FormattingParity.Create(mantissa, exponent);
                    string expected = FormattingParity.FormatLikeBigDecimal(d, format, info);
                    FormattingParity.Check(failures, value, format, info, expected, name);

                    if (Encoding.UTF8.GetByteCount(expected) > expected.Length)
                        multiByteCases++;
                }
            }
        }

        failures.AssertNone();
        Assert.IsTrue(multiByteCases > 3000, $"only {multiByteCases} outputs have multi-byte UTF-8 characters");
    }

    [TestMethod]
    public void CurrencyPatternsWithPeriodsAndSpacesInTheSymbol()
    {
        // Every currency pattern the runtime supports with the symbol of da-DK (ending with a period), dyo-SN (a narrow no-break space inside) and one with
        // an ordinary space inside, with the bidi negative sign of ar-SA (ICU) and a plain one.
        var failures = new Oracle.Failures();
        int infos = 0;

        foreach (string symbol in new[] { "kr.", "F\u202FCFA", "US $" })
        {
            foreach (string negativeSign in new[] { "-", "\u061C-" })
            {
                for (int pattern = 0; pattern <= 20; pattern++)
                {
                    var info = FormattingParity.TryCreate(NumberFormatInfo.InvariantInfo, i => {
                        i.CurrencySymbol = symbol;
                        i.NegativeSign = negativeSign;
                        i.CurrencyGroupSeparator = "\u00A0";
                        i.CurrencyDecimalSeparator = ",";
                        i.CurrencyNegativePattern = pattern;
                        i.CurrencyPositivePattern = pattern % 4;
                    });

                    if (info is null)
                        continue;

                    infos++;

                    foreach (var (mantissa, exponent) in GetValues())
                    {
                        foreach (string format in new[] { "C", "C0", "C3" })
                            FormattingParity.CheckAgainstDecimal(failures, mantissa, exponent, format, info, $"'{symbol}' '{negativeSign}' pattern {pattern}");
                    }
                }
            }
        }

        failures.AssertNone();
        Assert.IsTrue(infos >= 3 * 2 * 16, $"only {infos} format infos were checked");
    }

    [TestMethod]
    public void CurrencyNegativePattern16()
    {
        // luy-KE (ICU) is the only culture with currency negative pattern 16 ("$- n"), which .NET Framework does not have.
        var info = FormattingParity.TryCreate(NumberFormatInfo.InvariantInfo, i => {
            i.CurrencySymbol = "Ksh";
            i.CurrencyPositivePattern = 0;
            i.CurrencyNegativePattern = 16;
        });

#if NET
        Assert.IsNotNull(info);
#else
        if (info is null)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NumberFormatInfo().CurrencyNegativePattern = 16);
            return;
        }
#endif

        var failures = new Oracle.Failures();

        foreach (var (mantissa, exponent) in GetValues())
        {
            foreach (string format in new[] { "C", "C0", "C3" })
                FormattingParity.CheckAgainstDecimal(failures, mantissa, exponent, format, info, "luy-KE (ICU)");
        }

        failures.AssertNone();
        Assert.AreEqual("Ksh- 1,234,567.89", new BigDecimal(-123456789, -2).ToString("C", info));
    }

    /// <summary>
    /// Gets values with 1 to 12 whole digits (so every group boundary of the cultures is crossed), both signs, zero, negative values that round to zero,
    /// rounding midpoints and a carry into a new digit.
    /// </summary>
    private static (BigInteger Mantissa, int Exponent)[] GetValues()
    {
        var values = new (BigInteger, int)[32];
        int count = 0;
        var whole = BigInteger.Zero;

        for (int digits = 1; digits <= 12; digits++)
        {
            whole = (whole * 10) + (digits % 10);
            values[count++] = ((whole * 10000) + 5675, -4);
            values[count++] = (-((whole * 10000) + 4321), -4);
        }

        values[count++] = (0, 0);
        values[count++] = (-4, -4);
        values[count++] = (-4, -7);
        values[count++] = (5, -1);
        values[count++] = (-25, -1);
        values[count++] = (-9999995, -4);
        values[count++] = (1, 0);
        values[count++] = (-1, 0);

        return values;
    }
}
