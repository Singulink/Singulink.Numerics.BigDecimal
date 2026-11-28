using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests formatting with ASCII digits inside the currency and percent symbols, the signs and the separators. 3.6.0 misplaced the decimal separator and
/// mangled the output of negative values that round to zero when a symbol or the negative sign contained a digit, because it located the number in the
/// runtime's output by looking for digits.
/// </summary>
[PrefixTestClass]
public class FormattingSymbolDigitTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly (string Name, Action<NumberFormatInfo> Configure)[] DigitSymbols = [
        ("currency symbol 1$", info => info.CurrencySymbol = "1$"),
        ("currency symbol $9", info => info.CurrencySymbol = "$9"),
        ("percent symbol 0%", info => info.PercentSymbol = "0%"),
        ("negative sign -1", info => info.NegativeSign = "-1"),
        ("positive sign +0", info => info.PositiveSign = "+0"),
        ("per mille symbol 1\u2030", info => info.PerMilleSymbol = "1\u2030"),

        // The per mille symbol of en-US-POSIX in the ICU data of .NET 8 and .NET 11 (NLS has the usual U+2030).
        ("per mille symbol 0/00", info => info.PerMilleSymbol = "0/00"),
        ("group separators 0", info => (info.NumberGroupSeparator, info.CurrencyGroupSeparator, info.PercentGroupSeparator) = ("0", "0", "0")),
        ("decimal separators 5", info => (info.NumberDecimalSeparator, info.CurrencyDecimalSeparator, info.PercentDecimalSeparator) = ("5", "5", "5")),
        ("decimal separator 0 and group separator 00", info => (info.NumberDecimalSeparator, info.NumberGroupSeparator) = ("0", "00")),
        (
            "all of them",
            info =>
            {
                info.CurrencySymbol = "1$";
                info.PercentSymbol = "0%";
                info.NegativeSign = "-1";
                info.PositiveSign = "+0";
                info.PerMilleSymbol = "1\u2030";
                (info.NumberGroupSeparator, info.CurrencyGroupSeparator, info.PercentGroupSeparator) = ("0", "9", "1");
                (info.NumberDecimalSeparator, info.CurrencyDecimalSeparator, info.PercentDecimalSeparator) = ("5", "0", "2");
            }
        ),
    ];

    // Patterns that put the symbols and signs before, after and around the number, with and without spaces and parentheses.
    private static readonly (int NumberNegative, int CurrencyPositive, int CurrencyNegative, int PercentPositive, int PercentNegative)[] PatternSets = [
        (1, 0, 1, 0, 0),
        (3, 1, 5, 1, 1),
        (4, 3, 8, 2, 4),
        (0, 2, 14, 3, 11),
        (2, 0, 12, 1, 7),
        (1, 1, 6, 2, 10),
    ];

    // Includes negative values that round to zero at the precisions below (the "-0" case), values with zeros and ones next to the decimal point, grouping
    // and a carry into a new digit.
    private static readonly (BigInteger Mantissa, int Exponent)[] Values = [
        (0, 0),
        (1, 0),
        (-1, 0),
        (10, 0),
        (-100, 0),
        (15, -1),
        (-15, -1),
        (-5, -1),
        (-5, -2),
        (1, -3),
        (-4, -3),
        (-4, -5),
        (9995, -3),
        (-9995, -3),
        (1001, -2),
        (1234567891, -3),
        (-1234567891, -3),
        (-1010101, -4),
    ];

    private static readonly string[] Formats = [
        string.Empty,
        "G",
        "F",
        "F0",
        "F2",
        "N",
        "N0",
        "N2",
        "C",
        "C0",
        "C2",
        "P",
        "P0",
        "P1",
        "E",
        "E0",
        "E2",
        "e3",
    ];

    [TestMethod]
    public void DigitsInSymbolsMatchDecimal()
    {
        var failures = new Oracle.Failures();

        foreach (var info in GetInfos())
        {
            foreach (var (mantissa, exponent) in Values)
            {
                foreach (string format in Formats)
                    FormattingParity.CheckAgainstDecimal(failures, mantissa, exponent, format, info.Info, info.Name);
            }
        }

        failures.AssertNone(DigitSymbols.Length * PatternSets.Length * Values.Length * Formats.Length * 5);
    }

    [TestMethod]
    public void NegativeValuesThatRoundToZeroHaveNoSign()
    {
        // The case that 3.6.0 mangled: with a negative sign of "-1" it wrote "-10.00" for -0.004 in "F2" (and C2, N2...) instead of "0.00".
        var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        info.NegativeSign = "-1";
        info.CurrencySymbol = "1$";
        info.PercentSymbol = "0%";
        info.NumberNegativePattern = 1;
        info.CurrencyNegativePattern = 1;
        info.PercentNegativePattern = 0;

        // The exponent of decimal output is zero padded, which BigDecimal output is not.
        (BigDecimal Value, decimal Decimal, string Format, string DecimalExpected, string Expected)[] cases = [
            (new BigDecimal(-4, -3), -0.004m, "F2", "0.00", "0.00"),
            (new BigDecimal(-4, -3), -0.004m, "N2", "0.00", "0.00"),
            (new BigDecimal(-4, -3), -0.004m, "C2", "1$0.00", "1$0.00"),
            (new BigDecimal(-4, -4), -0.0004m, "P1", "0.0 0%", "0.0 0%"),
            (new BigDecimal(-4, -1), -0.4m, "F0", "0", "0"),

            // Values that don't round to zero keep the sign, and the digits of the sign are not mistaken for digits of the number.
            (new BigDecimal(-4, -3), -0.004m, "E1", "-14.0E-1003", "-14.0E-13"),
            (new BigDecimal(-4, -3), -0.004m, "G", "-10.004", "-10.004"),
            (new BigDecimal(-5, -3), -0.005m, "C2", "-11$0.01", "-11$0.01"),
            (new BigDecimal(-5, -4), -0.0005m, "P1", "-10.1 0%", "-10.1 0%"),
        ];

        foreach (var (value, d, format, decimalExpected, expected) in cases)
        {
            Assert.AreEqual(decimalExpected, d.ToString(format, info), $"decimal {d} '{format}'");
            Assert.AreEqual(expected, FormattingParity.FormatLikeBigDecimal(d, format, info), $"decimal without exponent padding {d} '{format}'");
            Assert.AreEqual(expected, value.ToString(format, info), $"{d} '{format}'");
        }
    }

    [TestMethod]
    public void DigitStringOracleHandlesDigitsInSymbols()
    {
        // The oracle used for values beyond the range of decimal locates the number in decimal output with the same format info, so check it with digits in
        // the symbols first and then use it for values that decimal cannot represent.
        var failures = new Oracle.Failures();

        (string Format, char Style, Func<NumberFormatInfo, int> Decimals)[] decimalFormats = [
            ("F0", 'F', _ => 0),
            ("F2", 'F', _ => 2),
            ("N", 'N', info => info.NumberDecimalDigits),
            ("N0", 'N', _ => 0),
            ("C", 'C', info => info.CurrencyDecimalDigits),
            ("C3", 'C', _ => 3),
            ("P0", 'P', _ => 0),
            ("P", 'P', info => info.PercentDecimalDigits),
        ];

        (BigInteger Mantissa, int Exponent)[] largeValues = [
            (1, 40),
            (-1, 40),
            (BigInteger.Parse("-123456789012345678901234567890123", Invariant), -3),
            (BigInteger.Parse("999999999999999999999999999999995", Invariant), -3),
            (-7, -35),
            (-5, -33),
        ];

        foreach (var (name, info) in GetInfos())
        {
            foreach (var (format, style, decimals) in decimalFormats)
            {
                foreach (var (mantissa, exponent) in Values)
                {
                    var (_, d) = FormattingParity.Create(mantissa, exponent);
                    var (m, e) = Oracle.Normalize(mantissa, exponent);
                    string expected = d.ToString(format, info);
                    string oracle = DigitStringOracle.Decimal(m, e, style, decimals(info), info);
                    failures.Check(oracle == expected, () => $"{name}: oracle '{format}' of {d}: decimal '{expected}', oracle '{oracle}'");
                }

                foreach (var (mantissa, exponent) in largeValues)
                {
                    string expected = DigitStringOracle.Decimal(mantissa, exponent, style, decimals(info), info);
                    FormattingParity.Check(failures, new BigDecimal(mantissa, exponent), format, info, expected, name);
                }
            }

            foreach (var (mantissa, exponent) in largeValues)
            {
                string expected = DigitStringOracle.Exponential(mantissa, exponent, 4, 'E', info);
                FormattingParity.Check(failures, new BigDecimal(mantissa, exponent), "E4", info, expected, name);

                var (m, e) = Oracle.Normalize(mantissa, exponent);
                FormattingParity.Check(failures, new BigDecimal(m, e), "G", info, DigitStringOracle.Decimal(m, e, 'G', -1, info), name);
            }
        }

        failures.AssertNone(DigitSymbols.Length * PatternSets.Length * 8 * (Values.Length + 6));
    }

    private static (string Name, NumberFormatInfo Info)[] GetInfos()
    {
        var infos = new (string Name, NumberFormatInfo Info)[DigitSymbols.Length * PatternSets.Length];
        int count = 0;

        foreach (var (name, configure) in DigitSymbols)
        {
            foreach (var patterns in PatternSets)
            {
                var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
                info.NumberNegativePattern = patterns.NumberNegative;
                info.CurrencyPositivePattern = patterns.CurrencyPositive;
                info.CurrencyNegativePattern = patterns.CurrencyNegative;
                info.PercentPositivePattern = patterns.PercentPositive;
                info.PercentNegativePattern = patterns.PercentNegative;
                configure(info);

                infos[count++] = ($"{name}, patterns {patterns}", info);
            }
        }

        return infos;
    }
}
