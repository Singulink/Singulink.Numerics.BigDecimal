using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that formatting is limited by the length of its output rather than by the digits a <see cref="BigInteger"/> can hold: zeros are padded instead of
/// materialized, <see cref="BigDecimal.ToString(string?, IFormatProvider?)"/> throws <see cref="OverflowException"/> up front only if the output is longer
/// than a string can be, and <see cref="BigDecimal.TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> decides from the length of the
/// output whether the destination is large enough before writing anything.
/// </summary>
[PrefixTestClass]
public class FormattingOutputLengthTests
{
    // The maximum length of a string on .NET and 64-bit .NET Framework.
    private const int MaxStringLength = 0x3FFFFFDF;

    // Several times the duration of the slowest test on a slow configuration (Debug .NET 8), tight enough that a hang in grouping fails fast.
    private const int TestTimeout = 20000;

    // Generous enough for slow CI machines while still far below the time it takes to write hundreds of millions of characters.
    private const int MaxMillisecondsPerCase = 2000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly (string Format, char Style, Func<NumberFormatInfo, int> Decimals)[] DecimalFormats = [
        ("G", 'G', _ => -1),
        (string.Empty, 'G', _ => -1),
        ("F0", 'F', _ => 0),
        ("F3", 'F', _ => 3),
        ("F", 'F', info => info.NumberDecimalDigits),
        ("N0", 'N', _ => 0),
        ("N2", 'N', _ => 2),
        ("N", 'N', info => info.NumberDecimalDigits),
        ("C0", 'C', _ => 0),
        ("C", 'C', info => info.CurrencyDecimalDigits),
        ("P0", 'P', _ => 0),
        ("P1", 'P', _ => 1),
        ("P", 'P', info => info.PercentDecimalDigits),
    ];

    [TestMethod]
    public void OracleMatchesDecimalFormatting()
    {
        // The oracle takes its sign/symbol patterns from decimal formatting but groups and rounds digits itself, so check it against decimal first.
        var generator = new Oracle.ValueGenerator(70);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 300; i++)
        {
            var mantissa = generator.NextMantissa(27);
            int scale = generator.Random.Next(0, 10);

            if (Oracle.DigitCount(mantissa) > 27)
                continue;

            var (m, e) = Oracle.Normalize(mantissa, -scale);
            decimal d = DecimalOracle.Create(BigInteger.Abs(m) * Oracle.Pow10(Math.Max(0, e)), m.Sign < 0, Math.Max(0, -e));

            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                foreach (var (format, style, decimals) in DecimalFormats)
                {
                    if (style is 'G')
                        continue;

                    string expected = d.ToString(format, info);
                    string actual = DigitStringOracle.Decimal(m, e, style, decimals(info), info);
                    failures.Check(actual == expected, () => $"{d} '{format}' {name}: decimal '{expected}', oracle '{actual}'");
                }
            }
        }

        failures.AssertNone(1000);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void ZeroPaddedWholeNumbersMatchOracle()
    {
        var failures = new Oracle.Failures();
        BigInteger[] mantissas = [
            1,
            -1,
            7,
            -12,
            123,
            -999999,
            BigInteger.Parse("1234567890123456789", Invariant),
            -BigInteger.Parse("98765432109876543210987654321", Invariant),
        ];

        for (int exponent = 0; exponent <= 45; exponent++)
            CheckAll(mantissas, exponent, DecimalFormats);

        foreach (int exponent in new[] { 63, 64, 100, 997, 1000, 4097, 65536 })
            CheckAll(mantissas, exponent, DecimalFormats);

        // Hundreds of thousands to millions of zeros, which are padded (and grouped) without building the integer.
        var someFormats = Array.FindAll(DecimalFormats, f => f.Format is "G" or "N0" or "C" or "P1");

        foreach (int exponent in new[] { 250001, 1000003 })
            CheckAll([1, -98765], exponent, someFormats);

        failures.AssertNone(15000);

        void CheckAll(BigInteger[] mantissas, int exponent, (string Format, char Style, Func<NumberFormatInfo, int> Decimals)[] formats)
        {
            foreach (var mantissa in mantissas)
            {
                var value = new BigDecimal(mantissa, exponent);

                foreach (var (name, info) in FormattingTestData.FormatInfos)
                {
                    foreach (var (format, style, decimals) in formats)
                    {
                        string expected = DigitStringOracle.Decimal(mantissa, exponent, style, decimals(info), info);
                        string actual = value.ToString(format, info);
                        failures.Check(actual == expected, () => $"'{format}' {name} of {mantissa}E{exponent}: expected '{Trim(expected)}', actual '{Trim(actual)}'");
                    }
                }
            }
        }
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void TryFormatWritesLargeOutputExactly()
    {
        var value = new BigDecimal(-4321, 2000000);

        foreach (var (name, info) in FormattingTestData.FormatInfos)
        {
            foreach (string format in new[] { "G", "N0", "C", "P1" })
            {
                string expected = value.ToString(format, info);
                char[] exact = new char[expected.Length];

                Assert.IsTrue(value.TryFormat(exact, out int written, format.AsSpan(), info), $"{format} {name}");
                Assert.AreEqual(expected.Length, written, $"{format} {name}");
                Assert.IsTrue(expected.AsSpan().SequenceEqual(exact), $"{format} {name}");

                Assert.IsFalse(value.TryFormat(exact.AsSpan(1), out written, format.AsSpan(), info), $"{format} {name}");
                Assert.AreEqual(0, written, $"{format} {name}");
            }
        }
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void OutputBeyondTheDigitLimitIsSizedWithoutBeingComputed()
    {
        // 10^700000000 has more digits than a BigInteger can hold on .NET 9+, but formatting only pads zeros after the mantissa digits, so the output only
        // has to fit in a string. A destination that is too small is detected from the length of the output, without writing it.
        (BigInteger Mantissa, int Exponent)[] values = [
            (1, 700000000),
            (-123456789, 699999990),
            (BigInteger.Parse("98765432109876543210987654321", Invariant), 650000000),
        ];

        int fits = 0;
        int tooLong = 0;

        foreach (var (mantissa, exponent) in values)
        {
            var value = new BigDecimal(mantissa, exponent);

            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                foreach (var (format, style, decimals) in DecimalFormats)
                {
                    // Some of the group separator settings (i.e. a 4 character separator after every digit) make the output longer than a string can be.
                    string context = $"{format} {name} of {mantissa}E{exponent}";

                    if (GetDecimalFormLength(mantissa, exponent, style, decimals(info), info) <= MaxStringLength)
                    {
                        fits++;
                        CheckFalse(context, () => value.TryFormat(new char[100], out int written, format.AsSpan(), info) || written is not 0);
                    }
                    else
                    {
                        tooLong++;
                        CheckThrows(context, () => value.TryFormat(new char[100], out _, format.AsSpan(), info));
                    }
                }
            }
        }

        Assert.IsTrue(fits > 100 && tooLong > 10, $"{fits} outputs fit and {tooLong} are too long");

        // The lengths of the oracle are right for an exponent that can be built, i.e. 1E+1000 in "N0" with groups of three has 1001 digits and 333 separators.
        Assert.AreEqual(1334L, GetDecimalFormLength(1, 1000, 'N', 0, Invariant.NumberFormat));
        Assert.AreEqual(DigitStringOracle.Decimal(-123456789, 10001, 'C', 2, FormattingTestData.Weird).Length, GetDecimalFormLength(-123456789, 10001, 'C', 2, FormattingTestData.Weird));
        Assert.AreEqual(DigitStringOracle.Decimal(98765, 9999, 'P', 1, FormattingTestData.Trailing).Length, GetDecimalFormLength(98765, 9999, 'P', 1, FormattingTestData.Trailing));
        Assert.AreEqual("1E+700000000", new BigDecimal(1, 700000000).ToString("G1", Invariant));
        Assert.AreEqual("1.000E+700000000", new BigDecimal(1, 700000000).ToString("E3", Invariant));
        Assert.AreEqual("1E700000000", new BigDecimal(1, 700000000).ToString("R", Invariant));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void LimitIsTheMaximumStringLength()
    {
        // 1E(MaxStringLength - 1) is exactly as long as the longest string: a destination that is too small returns false (and a large enough one would be
        // written). One more character can never be a string, so ToString and a TryFormat that would return false throw instead.
        var longest = new BigDecimal(1, MaxStringLength - 1);
        var tooLong = new BigDecimal(1, MaxStringLength);

        CheckFalse("G of the longest", () => longest.TryFormat(new char[100], out _, "G".AsSpan(), Invariant));
        CheckFalse("negative of one less", () => new BigDecimal(-1, MaxStringLength - 2).TryFormat(new char[100], out _, default, Invariant));
        CheckFalse("F with the longest precision", () => BigDecimal.One.TryFormat(new char[100], out _, "F1073741789".AsSpan(), Invariant));

        // "E" of one is "1." followed by the decimals and "E+0".
        CheckFalse("E with the longest precision", () => BigDecimal.One.TryFormat(new char[100], out _, "E1073741786".AsSpan(), Invariant));

        // "N0" adds a separator for every three digits: 805306344 digits and 268435447 separators.
        CheckFalse("N0 of the longest", () => new BigDecimal(1, 805306343).TryFormat(new char[100], out _, "N0".AsSpan(), Invariant));
        CheckThrows("N0 of one digit more", () => new BigDecimal(1, 805306344).TryFormat(new char[100], out _, "N0".AsSpan(), Invariant));

        CheckThrows("G", () => tooLong.ToString("G", Invariant));
        CheckThrows("G TryFormat", () => tooLong.TryFormat(new char[100], out _, "G".AsSpan(), Invariant));
        CheckThrows("negative", () => new BigDecimal(-1, MaxStringLength - 1).ToString());
        CheckThrows("F with one too many decimals", () => BigDecimal.One.ToString("F1073741790", Invariant));
        CheckThrows("F TryFormat", () => BigDecimal.One.TryFormat(new char[100], out _, "F1073741790".AsSpan(), Invariant));
        CheckThrows("E with one too many decimals", () => BigDecimal.One.ToString("E1073741787", Invariant));
        CheckThrows("E with the largest precision", () => BigDecimal.One.ToString("E2147483647", Invariant));
        CheckThrows("F with the largest precision", () => BigDecimal.One.TryFormat(new char[100], out _, "F2147483647".AsSpan(), Invariant));
        CheckThrows("P of the largest exponent", () => new BigDecimal(1, int.MaxValue).ToString("P", Invariant));
        CheckThrows("string.Format", () => string.Format(Invariant, "{0}", tooLong));
        CheckThrows("interpolation", () => $"{tooLong}");

#if NET
        IUtf8SpanFormattable utf8Longest = longest;
        IUtf8SpanFormattable utf8TooLong = tooLong;

        CheckFalse("UTF-8 of the longest", () => utf8Longest.TryFormat(new byte[100], out int written, default, Invariant) || written is not 0);
        CheckThrows("UTF-8", () => utf8TooLong.TryFormat(new byte[100], out _, default, Invariant));
#endif

        // Formats that don't write out the zeros are unaffected.
        Assert.AreEqual("1E+1073741791", tooLong.ToString("G1", Invariant));
        Assert.AreEqual("1E1073741791", tooLong.ToString("R", Invariant));
    }

    /// <summary>
    /// Gets the length of the decimal form output of an integer value with a huge exponent without building it. The output of the digit string oracle is
    /// built for small exponents and its length is extended to the given exponent: past the leading group sizes, every "period" more zeros (the repeating
    /// last group size, or one digit if there is none) add the same number of characters, which is measured on the oracle output as well.
    /// </summary>
    private static long GetDecimalFormLength(BigInteger mantissa, int exponent, char style, int decimals, NumberFormatInfo info)
    {
        int[] sizes = style switch {
            'N' => info.NumberGroupSizes,
            'C' => info.CurrencyGroupSizes,
            'P' => info.PercentGroupSizes,
            _ => [],
        };

        int period = sizes.Length > 0 && sizes[sizes.Length - 1] > 0 ? sizes[sizes.Length - 1] : 1;
        int leadingDigits = 0;

        foreach (int size in sizes)
            leadingDigits += size;

        // A small exponent past the leading sizes with the same remainder as the given exponent, so both have whole parts that end the same way.
        int smallExponent = leadingDigits + period + ((((exponent - leadingDigits) % period) + period) % period);

        long length = GetLength(smallExponent);
        long step = GetLength(smallExponent + period) - length;

        if (GetLength(smallExponent + (2 * period)) - GetLength(smallExponent + period) != step || GetLength(smallExponent + (5 * period)) - length != 5 * step)
            throw new InvalidOperationException($"The oracle output does not grow by the same length for every {period} zeros.");

        Assert.IsTrue(exponent >= smallExponent && (exponent - smallExponent) % period is 0, "unexpected small exponent");
        return length + ((long)(exponent - smallExponent) / period * step);

        long GetLength(int e) => DigitStringOracle.Decimal(mantissa, e, style, decimals, info).Length;
    }

    private static string Trim(string s) => s.Length <= 200 ? s : $"{s.Substring(0, 100)}...{s.Substring(s.Length - 100)} ({s.Length} chars)";

    private static void CheckFalse(string name, Func<bool> operation)
    {
        var stopwatch = Stopwatch.StartNew();
        Assert.IsFalse(operation(), name);
        stopwatch.Stop();

        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"{name} took {stopwatch.ElapsedMilliseconds} ms");
    }

    private static void CheckThrows(string name, Func<object> operation)
    {
        var stopwatch = Stopwatch.StartNew();
        Assert.ThrowsExactly<OverflowException>(() => operation(), name);
        stopwatch.Stop();

        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"{name} took {stopwatch.ElapsedMilliseconds} ms");
    }
}
