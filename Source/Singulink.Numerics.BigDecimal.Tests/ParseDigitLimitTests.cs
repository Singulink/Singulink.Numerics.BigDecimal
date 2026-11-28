using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that parsing decides up front, from the digit counts, that a value needs more digits than the largest <see cref="BigInteger"/> on .NET 9 and later
/// can hold, so that TryParse returns <see langword="false"/> and Parse throws <see cref="OverflowException"/> instead of trying to parse it (adding the whole
/// and fractional parts of such a value threw <see cref="OverflowException"/> out of TryParse). Inputs at the limit are hundreds of megabytes, so the decision
/// itself is tested directly with digit counts.
/// </summary>
[PrefixTestClass]
public class ParseDigitLimitTests
{
    private const int TestTimeout = 30000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly long Limit = (int)typeof(BigDecimal).GetField("MaxIntegerDigits", BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;

    // The parser with its digit limit as a parameter, and a single attempt of it (without the retry).
    private static readonly ParseWithDigitLimit TryParseWithLimit = (ParseWithDigitLimit)GetParseMethod(6).CreateDelegate(typeof(ParseWithDigitLimit));

    private static readonly ParseAttempt FirstParseAttempt = (ParseAttempt)GetParseMethod(8).CreateDelegate(typeof(ParseAttempt));

    [TestMethod]
    public void LimitIsTheBigIntegerDigitLimit() => Assert.AreEqual(646456974L, Limit);

    [TestMethod]
    public void DecisionFromDigitCounts()
    {
        // (whole digits, whole mantissa digits, fractional digits, fractional mantissa digits, exceeds): the counts of "W.F" where the whole part W has its
        // digits from the first nonzero digit to the units digit and the mantissa digits without its trailing zeros, and the fractional part F has its digits
        // up to the last nonzero digit and the mantissa digits from the first nonzero digit.
        (long WholeDigits, long WholeMantissaDigits, long FractionalDigits, long FractionalMantissaDigits, bool Exceeds)[] cases = [
            // Only a whole part: its mantissa must fit, any number of trailing zeros only adds to the exponent.
            (Limit, Limit, 0, 0, false),
            (Limit + 1, Limit + 1, 0, 0, true),
            (Limit + 1000, 1, 0, 0, false),
            (long.MaxValue / 4, Limit, 0, 0, false),

            // Only a fractional part: its mantissa must fit, any number of leading zeros only adds to the exponent.
            (0, 0, Limit, Limit, false),
            (0, 0, Limit + 1, Limit + 1, true),
            (0, 0, Limit + 1000, 1, false),
            (0, 0, Limit + 1000, Limit, false),

            // Both: the sum has all the digits from the first nonzero whole digit to the last nonzero fractional digit ("5." + zeros + "1").
            (1, 1, Limit - 1, 1, false),
            (1, 1, Limit, 1, true),
            (Limit - 1, 1, 1, 1, false),
            (Limit, 1, 1, 1, true),
            (Limit / 2, Limit / 2, Limit - (Limit / 2), 1, false),
            (Limit / 2, Limit / 2, Limit - (Limit / 2) + 1, 1, true),
            (Limit, Limit, 1, 1, true),
            (Limit + 1, Limit + 1, 1, 1, true),
            (1, 1, Limit + 1, Limit + 1, true),
            (1, 1, 1, 1, false),
        ];

        var method = typeof(BigDecimal).GetMethod("ExceedsDigitLimit", BindingFlags.NonPublic | BindingFlags.Static)!;

        foreach (var (wholeDigits, wholeMantissaDigits, fractionalDigits, fractionalMantissaDigits, exceeds) in cases)
        {
            bool actual = (bool)method.Invoke(null, [wholeDigits, wholeMantissaDigits, fractionalDigits, fractionalMantissaDigits, Limit])!;
            Assert.AreEqual(exceeds, actual, $"whole {wholeDigits} ({wholeMantissaDigits} mantissa), fractional {fractionalDigits} ({fractionalMantissaDigits} mantissa)");
        }
    }

    /// <summary>
    /// Checks that the whole digit scanner accepts exactly the text that <see cref="BigInteger"/> parsing of the runtime under test accepts, with the same
    /// separator, and that its digit counts match the parsed value: every text of up to four characters and random longer ones, for separators that are
    /// ordinary, multi-character, empty, made of digits or have null characters at every position.
    /// </summary>
    [TestMethod]
    public void WholeDigitScannerAgreesWithTheRuntime()
    {
        string?[] separators = [
            null,
            string.Empty,
            ",",
            ",,",
            "''",
            ".,",
            "x",
            "0",
            ",0",
            "1",
            "\u0663",
            "\0",
            "\0\0",
            ",\0",
            "\0,",
            ",\0x",
            "x\0",
            ",\0\0",
        ];

        char[] alphabet = ['1', '0', ',', '\0', 'x', '.', '\'', '\u0663', '\uFF11'];
        CheckScannerAgainstTheRuntime(separators, alphabet, 4, 2000);
    }

    /// <summary>
    /// Like <see cref="WholeDigitScannerAgreesWithTheRuntime"/> for space-like characters in both the separator and the input, which the runtimes match to
    /// each other differently.
    /// </summary>
    [TestMethod]
    public void WholeDigitScannerAgreesWithTheRuntimeForSpaceLikeSeparators()
    {
        string?[] separators = [
            " ",
            "\u00A0",
            "\u202F",
            "\u2009",
            " \u00A0",
            "\u00A0 ",
            "\u202F\u202F",
            ",\u00A0",
            "\u00A0\0",
        ];

        char[] alphabet = ['1', '0', ' ', '\u00A0', '\u202F', '\u2009', ','];
        CheckScannerAgainstTheRuntime(separators, alphabet, 4, 2000);
    }

    /// <summary>
    /// Checks that input longer than the digit limit whose group separators are space-like characters that the runtime matches to the separator (i.e. a
    /// no-break space typed for a space separator, which .NET 11 accepts) overflows or parses like shorter input does, instead of being rejected.
    /// </summary>
    [TestMethod]
    public void SpaceLikeSeparatorsBeyondTheDigitLimitMatchTheRuntime()
    {
        const int L = 20;

        foreach (string separator in new[] { " ", "\u00A0", "\u202F" })
        {
            var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
            info.NumberGroupSeparator = separator;

            foreach (string typed in new[] { " ", "\u00A0", "\u202F" })
            {
                // (input, the result if the runtime accepts the typed separator): one mantissa digit fits, 22 overflow.
                foreach (var (input, ifAccepted) in new[] { ("1" + Repeat(typed + "000", 10), "1E30"), ("1" + Repeat(typed + "234", 7), "overflow") })
                {
                    bool runtimeAccepts = BigInteger.TryParse(input, NumberStyles.AllowThousands, info, out _);
                    bool success = TryParseWithLimit(input.AsSpan(), NumberStyles.Number, info, L, out var result, out bool overflow);
                    string actual = success ? Oracle.ToRoundTripString(Oracle.Decompose(result).Mantissa, Oracle.Decompose(result).Exponent) : overflow ? "overflow" : "format";
                    Assert.AreEqual(runtimeAccepts ? ifAccepted : "format", actual, $"'{Escape(input)}' with separator '{Escape(separator)}'");
                }
            }
        }
    }

    /// <summary>
    /// Checks that a group separator with a null character parses like the runtime parses it: .NET Framework and .NET 10 and earlier match it up to the
    /// null character and .NET 11 matches the whole separator.
    /// </summary>
    [TestMethod]
    public void NullInGroupSeparatorMatchesTheRuntime()
    {
        foreach (string separator in new[] { ",\0x", ",\0" })
        {
            var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
            info.NumberGroupSeparator = separator;

            foreach (string input in new[] { "27,000", "1,000,000", "1,000.5", "12,345" })
            {
                bool expectedSuccess = decimal.TryParse(input, NumberStyles.Number, info, out decimal expected);
                bool success = BigDecimal.TryParse(input, NumberStyles.Number, info, out var actual);
                string context = $"'{input}' with separator '{separator.Replace("\0", "\\0")}'";

                Assert.AreEqual(expectedSuccess, success, context);
                Assert.AreEqual(expectedSuccess, BigInteger.TryParse(input.Split('.')[0], NumberStyles.AllowThousands, info, out _), context + ": BigInteger");

                if (success)
                    Oracle.AssertValue(expected, actual, context);
                else
                    Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(input, NumberStyles.Number, info), context);
            }
        }
    }

    /// <summary>
    /// Checks the decisions at the digit limit with the parser's own limit lowered to 20 digits, so that the inputs are short: invalid input is a format
    /// error however long it is, valid input with too many digits overflows, and digits are counted without the characters of separators and currency
    /// symbols or the zeros of trailing groups.
    /// </summary>
    [TestMethod]
    public void DecisionsAtALowDigitLimit()
    {
        const int L = 20;
        string digits = new('7', L + 1);
        var kroner = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        kroner.CurrencySymbol = "kr.";

        // Currency input accepts the "'" currency group separator and, without a currency symbol before the digits, the "," number group separator.
        var differing = ParseGroupSeparatorTests.CreateDifferingGroupSeparators();

        // (input, style, format info, expected result: a value, "overflow" or "format")
        (string Input, NumberStyles Style, NumberFormatInfo Info, string Expected)[] cases = [
            // Invalid characters among more characters than the limit.
            ("1." + new string('a', L + 1) + "1", NumberStyles.Float, Invariant.NumberFormat, "format"),
            (digits + "x1", NumberStyles.Float, Invariant.NumberFormat, "format"),
            ("x." + digits, NumberStyles.Float, Invariant.NumberFormat, "format"),
            ("1x." + digits, NumberStyles.Float, Invariant.NumberFormat, "format"),
            (digits + ".5a", NumberStyles.Float, Invariant.NumberFormat, "format"),
            ("1" + Repeat(",000", 10) + "x", NumberStyles.Number, Invariant.NumberFormat, "format"),
            ("," + digits, NumberStyles.Number, Invariant.NumberFormat, "format"),

            // Valid input with too many digits.
            (digits, NumberStyles.Float, Invariant.NumberFormat, "overflow"),
            ("." + digits, NumberStyles.Float, Invariant.NumberFormat, "overflow"),
            ("-" + digits + "E-5", NumberStyles.Float, Invariant.NumberFormat, "overflow"),
            ("1" + new string('0', L) + ".1", NumberStyles.Float, Invariant.NumberFormat, "overflow"),
            ("1" + Repeat(",234", 7), NumberStyles.Number, Invariant.NumberFormat, "overflow"),
            ("1" + Repeat(",000", 10) + ".5", NumberStyles.Number, Invariant.NumberFormat, "overflow"),
            ("0,0" + digits, NumberStyles.Number, Invariant.NumberFormat, "overflow"),

            // Valid input that fits: separators, symbols, leading zeros and the zeros of trailing groups are not counted.
            (new string('7', L), NumberStyles.Float, Invariant.NumberFormat, "77777777777777777777"),
            ("0000" + new string('7', L) + ".000", NumberStyles.Float, Invariant.NumberFormat, "77777777777777777777"),
            ("1,234,567,890,123,456,789", NumberStyles.Number, Invariant.NumberFormat, "1234567890123456789"),
            ("1" + Repeat(",000", 10), NumberStyles.Number, Invariant.NumberFormat, "1E30"),
            ("12" + Repeat(",000", 100), NumberStyles.Number, Invariant.NumberFormat, "12E300"),
            ("1,234" + Repeat(",000", 10) + "E-5", NumberStyles.Number | NumberStyles.AllowExponent, Invariant.NumberFormat, "1234E25"),
            ("." + new string('7', L - 2) + "kr.", NumberStyles.Currency, kroner, "777777777777777777E-18"),
            ("0." + new string('0', L + 5) + "1", NumberStyles.Float, Invariant.NumberFormat, "1E-26"),

            // Both group separators of currency input count the same, and the number group separator is invalid after a currency symbol before the digits.
            ("1" + Repeat("'234", 3) + Repeat(",234", 4), NumberStyles.Currency, differing, "overflow"),
            ("$1" + Repeat("'234", 7), NumberStyles.Currency, differing, "overflow"),
            ("1" + Repeat("'000", 5) + Repeat(",000", 5), NumberStyles.Currency, differing, "1E30"),
            ("1" + Repeat(",000", 5) + Repeat("'000", 5) + " $", NumberStyles.Currency, differing, "1E30"),
            ("1,234'567" + Repeat(",000", 10) + ".5", NumberStyles.Currency, differing, "overflow"),
            ("$1" + Repeat("'000", 5) + Repeat(",000", 5), NumberStyles.Currency, differing, "format"),
            ("1" + Repeat(",234", 6) + "'x", NumberStyles.Currency, differing, "format"),
        ];

        foreach (var (input, style, info, expected) in cases)
        {
            bool success = TryParseWithLimit(input.AsSpan(), style, info, L, out var result, out bool overflow);
            string actual = success ? Oracle.ToRoundTripString(Oracle.Decompose(result).Mantissa, Oracle.Decompose(result).Exponent) : overflow ? "overflow" : "format";
            Assert.AreEqual(expected, actual, $"'{input}' ({style})");
        }

        // A fraction with exactly as many digits as the limit fits.
        Assert.IsTrue(TryParseWithLimit(("." + new string('7', L)).AsSpan(), NumberStyles.Float, Invariant, L, out var atLimit, out _));
        Assert.AreEqual(L, atLimit.Precision);
    }

    /// <summary>
    /// Checks that the second attempt that removes a trailing currency symbol ending with the decimal separator (i.e. "kr.") is only made if the first
    /// attempt stopped at such a symbol, since the attempts cannot differ otherwise.
    /// </summary>
    [TestMethod]
    public void RetryOnlyWhereTheFirstAttemptStoppedAtTheSymbol()
    {
        var kroner = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        kroner.CurrencySymbol = "kr.";

        (string Input, NumberStyles Style, bool Retry)[] cases = [
            ("5kr.", NumberStyles.Currency, true),
            ("5 kr.", NumberStyles.Currency, true),
            ("-5kr.", NumberStyles.Currency, true),
            ("5kr.kr.", NumberStyles.Currency, true),
            ("1x." + new string('7', 100), NumberStyles.Currency, false),
            ("1x.", NumberStyles.Currency, false),
            ("5.", NumberStyles.Currency, false),
            ("kr.5", NumberStyles.Currency, false),
            ("5kr.", NumberStyles.Number, false),
            ("5kr", NumberStyles.Currency, false),
            ("abc", NumberStyles.Currency, false),
        ];

        foreach (var (input, style, retry) in cases)
        {
            FirstParseAttempt(input.AsSpan(), style, kroner, (int)Limit, false, out _, out _, out bool stopped);
            Assert.AreEqual(retry, stopped, $"'{input}' ({style})");
        }

        // A currency symbol that does not end with the decimal separator is never retried.
        var dollars = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        dollars.CurrencySymbol = "$";
        FirstParseAttempt("5.$".AsSpan(), NumberStyles.Currency, dollars, (int)Limit, false, out _, out _, out bool stoppedAtDollar);
        Assert.IsFalse(stoppedAtDollar);

        // Nor is one that only ends the decimal separator ("." with a ".." separator), even where the input ends with both.
        var dots = (NumberFormatInfo)Invariant.NumberFormat.Clone();
        dots.NumberDecimalSeparator = "..";
        dots.CurrencyDecimalSeparator = "..";
        dots.CurrencySymbol = ".";
        FirstParseAttempt("5..".AsSpan(), NumberStyles.Currency, dots, (int)Limit, false, out _, out _, out bool stoppedAtDot);
        Assert.IsFalse(stoppedAtDot);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void TrailingZeroGroupsAreNotParsed()
    {
        // The zeros of trailing groups only add to the exponent: the scanner reports that only the first character is parsed, and the value is right. Parsing
        // the 900,000 digits of these 300,000 groups into a BigInteger takes about 50 seconds on .NET Framework, so the test timeout also catches parsing
        // them there (it takes about a second on .NET 8 and less on .NET 11, so the scanner result is what shows it on those).
        const int Groups = 300000;
        string input = "1" + Repeat(",000", Groups);

        var count = (CountWholeDigits)typeof(BigDecimal).GetMethod("TryCountWholeDigits", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate(typeof(CountWholeDigits));
        Assert.IsTrue(count(input.AsSpan(), ",", null, default, out long digits, out long mantissaDigits, out int significantLength, out bool usedRuntimeRule));
        Assert.AreEqual((Groups * 3L) + 1, digits);
        Assert.AreEqual(1, mantissaDigits);
        Assert.AreEqual(1, significantLength);
        Assert.IsFalse(usedRuntimeRule);

        var value = BigDecimal.Parse(input, NumberStyles.Number, Invariant);
        Assert.AreEqual((BigInteger.One, Groups * 3), Oracle.Decompose(value));

        value = BigDecimal.Parse("-4,560" + Repeat(",000", Groups) + ".000E-3", NumberStyles.Number | NumberStyles.AllowExponent, Invariant);
        Assert.AreEqual((new BigInteger(-456), (Groups * 3) - 2), Oracle.Decompose(value));

        Assert.IsFalse(BigDecimal.TryParse(input + "x", NumberStyles.Number, Invariant, out _));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void LongInputsBelowTheLimitParse()
    {
        // The digits are only counted when the text is longer than the limit, and inputs far below it parse exactly (the test timeout catches a hang).
        const int Zeros = 100000;

        var value = BigDecimal.Parse("5." + new string('0', Zeros) + "1", NumberStyles.Float, Invariant);
        Assert.AreEqual(Zeros + 2, value.Precision);
        Assert.AreEqual(-(Zeros + 1), Oracle.Decompose(value).Exponent);

        value = BigDecimal.Parse("1" + new string('0', Zeros) + ".25", NumberStyles.Float, Invariant);
        Assert.AreEqual(Zeros + 3, value.Precision);

        value = BigDecimal.Parse("0," + new string('0', Zeros) + "7", NumberStyles.Number, Invariant);
        Assert.AreEqual(1, value.Precision);
    }

    [TestMethod]
    public void OutOfRangeFailsInEveryTryParseOverload()
    {
        // The values whose exponent is out of range once combined with the digits are the out of range inputs that are cheap to build.
        foreach (string s in new[] { "10E2147483647", "1.5E-2147483648" })
        {
            Assert.IsFalse(BigDecimal.TryParse(s, NumberStyles.Float, Invariant, out var result), s);
            Assert.AreEqual(BigDecimal.Zero, result);
            Assert.IsFalse(BigDecimal.TryParse(s.AsSpan(), NumberStyles.Float, Invariant, out result), s);
            Assert.AreEqual(BigDecimal.Zero, result);
#if NET
            Assert.IsFalse(TryParseUtf8<BigDecimal>(Encoding.UTF8.GetBytes(s), NumberStyles.Float, Invariant, out result), s);
            Assert.AreEqual(BigDecimal.Zero, result);
#endif
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Parse(s, NumberStyles.Float, Invariant), s);
        }
    }

#if NET
    private static bool TryParseUtf8<T>(ReadOnlySpan<byte> utf8Text, NumberStyles style, IFormatProvider? provider, out T result)
        where T : INumberBase<T> => T.TryParse(utf8Text, style, provider, out result!);
#endif

    /// <summary>
    /// Checks the scanner against <see cref="BigInteger.TryParse(string, NumberStyles, IFormatProvider, out BigInteger)"/> with <see
    /// cref="NumberStyles.AllowThousands"/> (or <see cref="NumberStyles.None"/> for a <see langword="null"/> separator) for every text over the alphabet up to
    /// the given length and for random longer texts.
    /// </summary>
    private static void CheckScannerAgainstTheRuntime(string?[] separators, char[] alphabet, int exhaustiveLength, int randomTexts)
    {
        var method = typeof(BigDecimal).GetMethod("TryCountWholeDigits", BindingFlags.NonPublic | BindingFlags.Static)!;

        // The span parameter cannot be passed by reflection, so the method is called through a delegate.
        var count = (CountWholeDigits)method.CreateDelegate(typeof(CountWholeDigits));
        var random = new Random(1128);
        var failures = new Oracle.Failures();

        foreach (string? separator in separators)
        {
            var info = (NumberFormatInfo)Invariant.NumberFormat.Clone();
            info.NumberGroupSeparator = separator ?? ",";
            var style = separator is null ? NumberStyles.None : NumberStyles.AllowThousands;
            string shownSeparator = separator is null ? "none" : Escape(separator);

            foreach (string input in Texts())
            {
                bool expected = BigInteger.TryParse(input, style, info, out var value);
                var destination = new char[input.Length];
                bool actual = count(input.AsSpan(), separator, null, destination, out long digits, out long mantissaDigits, out int significantLength, out _);
                failures.Check(actual == expected, () => $"'{Escape(input)}' with separator '{shownSeparator}': BigInteger {expected}, scanner {actual}");

                if (!actual || !expected)
                    continue;

                // The digits copied without the separators are those of the value.
                string copied = new(destination, 0, (int)digits);
                failures.Check(
                    copied == (value.IsZero ? string.Empty : BigInteger.Abs(value).ToString(Invariant)),
                    () => $"'{Escape(input)}' with separator '{shownSeparator}': value {value}, copied digits '{copied}'");

                // The digits are those of the value, its mantissa digits those without trailing zeros, and the text up to the significant length parses to
                // the value without them.
                var magnitude = BigInteger.Abs(value);
                long expectedDigits = magnitude.IsZero ? 0 : Oracle.DigitCount(magnitude);
                long trailingZeros = 0;

                while (!magnitude.IsZero && (magnitude % 10).IsZero)
                {
                    magnitude /= 10;
                    trailingZeros++;
                }

                bool prefixParses = significantLength is 0
                    ? magnitude.IsZero
                    : BigInteger.TryParse(input.Substring(0, significantLength), style, info, out var prefix) && prefix == magnitude;

                failures.Check(
                    digits == expectedDigits && mantissaDigits == expectedDigits - trailingZeros && prefixParses,
                    () => $"'{Escape(input)}' with separator '{shownSeparator}': value {value}, scanner digits {digits}, mantissa digits {mantissaDigits}, length {significantLength}");
            }
        }

        failures.AssertNone(separators.Length * (int)Math.Pow(alphabet.Length, exhaustiveLength));

        IEnumerable<string> Texts()
        {
            var chars = new char[exhaustiveLength];

            for (int length = 0; length <= exhaustiveLength; length++)
            {
                int total = (int)Math.Pow(alphabet.Length, length);

                for (int index = 0; index < total; index++)
                {
                    int rest = index;

                    for (int i = 0; i < length; i++)
                    {
                        chars[i] = alphabet[rest % alphabet.Length];
                        rest /= alphabet.Length;
                    }

                    yield return new string(chars, 0, length);
                }
            }

            for (int i = 0; i < randomTexts; i++)
            {
                var text = new char[random.Next(exhaustiveLength + 1, 16)];

                for (int j = 0; j < text.Length; j++)
                    text[j] = random.Next(3) is 0 ? alphabet[random.Next(alphabet.Length)] : (char)('0' + random.Next(10));

                yield return new string(text);
            }
        }
    }

    private static string Escape(string s)
    {
        var builder = new StringBuilder();

        foreach (char c in s)
            builder.Append(c is >= ' ' and < (char)127 ? c.ToString() : $"U+{(int)c:X4}");

        return builder.ToString();
    }

    private static string Repeat(string s, int count) => new StringBuilder(s.Length * count).Insert(0, s, count).ToString();

    private static MethodInfo GetParseMethod(int parameters) =>
        Array.Find(typeof(BigDecimal).GetMethods(BindingFlags.NonPublic | BindingFlags.Static), m => m.Name is "TryParseCore" && m.GetParameters().Length == parameters)!;

    private delegate bool ParseWithDigitLimit(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, int digitLimit, out BigDecimal result, out bool overflow);

    private delegate bool ParseAttempt(
        ReadOnlySpan<char> s,
        NumberStyles style,
        IFormatProvider? provider,
        int digitLimit,
        bool removeSymbolEndingWithSeparator,
        out BigDecimal result,
        out bool overflow,
        out bool stoppedAtSymbolEndingWithSeparator);

    private delegate bool CountWholeDigits(
        ReadOnlySpan<char> s,
        string? groupSeparator,
        string? alternateGroupSeparator,
        Span<char> destination,
        out long digits,
        out long mantissaDigits,
        out int significantLength,
        out bool usedRuntimeRule);
}
