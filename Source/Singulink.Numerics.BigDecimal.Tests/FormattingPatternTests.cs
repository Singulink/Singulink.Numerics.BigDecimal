using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests every sign/symbol pattern index of <see cref="NumberFormatInfo"/> against <see cref="decimal"/> formatting. The formatter applies the patterns from
/// its own copies of the .NET pattern tables, so the runtime's formatting is an independent oracle for them. Every symbol, sign and separator is a distinct
/// multi-character string so that a wrong pattern can never produce the expected output by accident.
/// </summary>
/// <remarks>
/// The "F", "N", "C", "P" and "E" formats and "G" without a precision specifier (of normalized values) match <see cref="decimal"/> formatting, apart from
/// the zero padding of the "E" exponent (see <see cref="FormattingParity.ToBigDecimalExponent"/>). "G" with a
/// precision specifier is not compared: it is documented to choose between decimal form and scientific notation by the number of zeros needed to place the
/// significant digits, which is not the rule of
/// <see cref="decimal"/> (see FormattingOracleTests.GeneralNotationChoice).
/// </remarks>
[PrefixTestClass]
public class FormattingPatternTests
{
    private static readonly NumberFormatInfo Template = new() {
        NegativeSign = "<NEG>",
        PositiveSign = "<POS>",
        NumberDecimalSeparator = "<ND>",
        NumberGroupSeparator = "<NG>",
        NumberDecimalDigits = 1,
        CurrencySymbol = "<CUR>",
        CurrencyDecimalSeparator = "<CD>",
        CurrencyGroupSeparator = "<CG>",
        CurrencyDecimalDigits = 3,
        PercentSymbol = "<PCT>",
        PercentDecimalSeparator = "<PD>",
        PercentGroupSeparator = "<PG>",
        PercentDecimalDigits = 4,
        PerMilleSymbol = "<PM>",
    };

    // Positive, negative and zero values, values that need grouping, a rounding midpoint, a carry into a new digit and negative values that round to zero at
    // some (or all) of the precisions below, so that the positive pattern has to be used for them.
    private static readonly (BigInteger Mantissa, int Exponent)[] Values = [
        (0, 0),
        (1, 0),
        (-1, 0),
        (15, -1),
        (-15, -1),
        (5, -1),
        (-5, -1),
        (-995, -3),
        (1234567891, -3),
        (-1234567891, -3),
        (12, 5),
        (-12, 5),
        (-4, -4),
        (-4, -7),
    ];

    private static readonly string[] Formats = [
        string.Empty,
        "G",
        "F",
        "F0",
        "F2",
        "N",
        "n",
        "N0",
        "N3",
        "C",
        "c",
        "C0",
        "C2",
        "P",
        "p",
        "P0",
        "P2",
        "E",
        "e",
        "E0",
        "E3",
    ];

    // The specifiers whose output each pattern determines, and the number of indices that every runtime supports (.NET also has currency negative pattern 16).
    private static readonly (string Name, Action<NumberFormatInfo, int> Set, char[] Specifiers, int MinSupported)[] Patterns = [
        ("NumberNegativePattern", (info, i) => info.NumberNegativePattern = i, ['N'], 5),
        ("CurrencyPositivePattern", (info, i) => info.CurrencyPositivePattern = i, ['C'], 4),
        ("CurrencyNegativePattern", (info, i) => info.CurrencyNegativePattern = i, ['C'], 16),
        ("PercentPositivePattern", (info, i) => info.PercentPositivePattern = i, ['P'], 4),
        ("PercentNegativePattern", (info, i) => info.PercentNegativePattern = i, ['P'], 12),
    ];

    [TestMethod]
    public void EveryPatternIndexMatchesDecimal()
    {
        var failures = new Oracle.Failures();

        foreach (var (name, set, specifiers, minSupported) in Patterns)
        {
            var supported = new List<int>();

            // The valid range differs between runtimes (.NET Framework has currency negative patterns 0 to 15, .NET 0 to 16), so it is probed.
            for (int index = -1; index <= 20; index++)
            {
                var info = FormattingParity.TryCreate(Template, i => set(i, index));

                if (info is null)
                    continue;

                supported.Add(index);

                foreach (var (mantissa, exponent) in Values)
                {
                    foreach (string format in Formats)
                        FormattingParity.CheckAgainstDecimal(failures, mantissa, exponent, format, info, $"{name} {index}");
                }
            }

            // The indices are the documented ones (anything else would mean that the probe did not work).
            Assert.AreEqual(0, supported[0], name);
            Assert.AreEqual(supported.Count - 1, supported[supported.Count - 1], name);
#if NET
            Assert.AreEqual(name is "CurrencyNegativePattern" ? 17 : minSupported, supported.Count, name);
#else
            Assert.AreEqual(minSupported, supported.Count, name);
#endif

            // Every index produces a different output for the specifiers that use it, so each of them is actually tested by the comparisons above.
            foreach (char specifier in specifiers)
            {
                foreach (var (mantissa, exponent) in new (BigInteger, int)[] { (-1234567891, -3), (1234567891, -3) })
                {
                    var outputs = new HashSet<string>();
                    var (_, d) = FormattingParity.Create(mantissa, exponent);

                    foreach (int index in supported)
                        outputs.Add(d.ToString(specifier.ToString(), FormattingParity.TryCreate(Template, i => set(i, index))));

                    bool usesPattern = name.Contains("Negative") == (mantissa.Sign < 0);
                    Assert.AreEqual(usesPattern ? supported.Count : 1, outputs.Count, $"{name} '{specifier}' of {d}");
                }
            }
        }

        // At least the 41 pattern indices that all runtimes support, with five checks per format (more with the UTF-8 checks on .NET).
        failures.AssertNone(41 * Values.Length * Formats.Length * 5);
    }
}
