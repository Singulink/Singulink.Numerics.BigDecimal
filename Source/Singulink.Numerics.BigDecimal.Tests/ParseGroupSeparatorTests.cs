using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests group separators that follow leading zeros (i.e. "0,001"), which used to fail to parse because the leading zeros were removed before the group
/// separator aware parsing. The results are compared with <see cref="decimal"/> parsing. Also tests currency input with a currency group separator that
/// differs from the number group separator, whose whole part is parsed with a cached copy of the format info.
/// </summary>
[PrefixTestClass]
public class ParseGroupSeparatorTests
{
    // Inputs that end with a group separator (i.e. "0,") are not included: decimal accepts them but BigDecimal does not, independently of leading zeros.
    private static readonly string[] Inputs = [
        "0,001",
        "-0,001",
        "0,000",
        "0,000.5",
        "00,123,456",
        "0,0,1",
        "000,000",
        "0,001,000",
        "(0,001)",
        "0,001-",
        "1,000",
        "1,000.25",
        ",001",
        "0,.5",
        "0,00,1.5",
        "0.001,5",
    ];

    private static readonly NumberStyles[] Styles = [
        NumberStyles.Number,
        NumberStyles.Currency,
        NumberStyles.Number | NumberStyles.AllowExponent | NumberStyles.AllowParentheses,
        NumberStyles.Integer | NumberStyles.AllowThousands,
        NumberStyles.Float,
        NumberStyles.Integer,
    ];

    private static readonly NumberStyles[] CurrencyStyles = [
        NumberStyles.Currency,
        NumberStyles.Currency | NumberStyles.AllowExponent,
        NumberStyles.Number | NumberStyles.AllowCurrencySymbol,
        NumberStyles.AllowThousands | NumberStyles.AllowCurrencySymbol,
    ];

    // Inputs for the format info with differing group separators (see CreateDifferingGroupSeparators).
    private static readonly string[] DifferingGroupSeparatorInputs = [
        "1'234",
        "1'234'567.89",
        "$1'234.5",
        "(1'234 $)",
        "1,234",
        "1'2'3",
        "1''234",
        "'1",
        "0'000",
        "1'000'000'000'000'000'000'000",
        "1'234.5E2",
    ];

    [TestMethod]
    public void MatchesDecimal()
    {
        foreach (var (name, info) in new[] { ("Invariant", NumberFormatInfo.InvariantInfo), ("Euro", FormattingTestData.Euro) })
        {
            foreach (var style in Styles)
            {
                foreach (string input in Inputs)
                {
                    // The Euro format info uses '.' to group digits and ',' for decimals.
                    string s = name is "Euro" ? input.Replace(',', '_').Replace('.', ',').Replace('_', '.').Replace("-", "−") : input;
                    string context = $"'{s}', {style}, {name}";

                    bool expectedSuccess = decimal.TryParse(s, style, info, out decimal expected);
                    bool success = BigDecimal.TryParse(s, style, info, out var actual);

                    Assert.AreEqual(expectedSuccess, success, context);

                    if (success)
                        Assert.AreEqual((BigDecimal)expected, actual, context);
                }
            }
        }
    }

    [TestMethod]
    public void LeadingZerosBeforeGroupSeparator()
    {
        var info = NumberFormatInfo.InvariantInfo;

        Assert.AreEqual((BigDecimal)1, BigDecimal.Parse("0,001", info));
        Assert.AreEqual((BigDecimal)(-1000), BigDecimal.Parse("-0,001,000", info));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Parse("0,000", info));
        Assert.AreEqual(FormattingTestData.ParseValue("123456.5"), BigDecimal.Parse("00,123,456.50", info));
        Assert.AreEqual(1, BigDecimal.Parse("0,001", info).Precision);
    }

    [TestMethod]
    public void CurrencyGroupSeparatorThatDiffers()
    {
        // The whole part of currency input is parsed with a cached copy of the format info that has the currency group separator as the number group
        // separator, and parsing again (with the cached copy) or with a new copy of the format info (which is not cached yet) gives the same results.
        foreach (var info in new[] { NumberFormatInfo.ReadOnly(CreateDifferingGroupSeparators()), CreateDifferingGroupSeparators() })
        {
            for (int i = 0; i < 3; i++)
            {
                foreach (var style in CurrencyStyles)
                {
                    string context = $"{style}, read-only: {info.IsReadOnly}, attempt {i}";

                    Oracle.AssertValue(1, 0, BigDecimal.Parse("0'001", style, info), context);
                    Oracle.AssertValue(1234, 0, BigDecimal.Parse("$1'234", style, info), context);
                    Assert.IsFalse(BigDecimal.TryParse("1,234", style, info, out _), context);

                    // The styles with a decimal point also allow signs and white space.
                    if ((style & NumberStyles.AllowDecimalPoint) is not 0)
                    {
                        Oracle.AssertValue(123456789, -2, BigDecimal.Parse("1'234'567.89", style, info), context);
                        Oracle.AssertValue(-12345, -1, BigDecimal.Parse("-$1'234.5", style, info), context);
                        Oracle.AssertValue(1000000, 0, BigDecimal.Parse("1'000'000 $", style, info), context);
                    }

                    foreach (string s in DifferingGroupSeparatorInputs)
                    {
                        var copy = (NumberFormatInfo)info.Clone();
                        bool success = BigDecimal.TryParse(s, style, info, out var actual);

                        Assert.AreEqual(BigDecimal.TryParse(s, style, copy, out var expected), success, $"'{s}', {context}");
                        Assert.AreEqual(expected, actual, $"'{s}', {context}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ChangedGroupSeparatorsOfMutableInfo()
    {
        var info = CreateDifferingGroupSeparators();
        var currency = NumberStyles.Currency;

        Oracle.AssertValue(1234, 0, BigDecimal.Parse("1'234", currency, info), "initial");

        info.CurrencyGroupSeparator = "_";

        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1_234_567", currency, info), "currency '_'");
        Assert.IsFalse(BigDecimal.TryParse("1'234", currency, info, out _), "currency '_'");

        // The currency and number group separators are the same and then differ again with a changed number group separator, which currency input does not
        // use.
        info.NumberGroupSeparator = "_";

        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1_234_567", currency, info), "both '_'");
        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1_234_567", NumberStyles.Number, info), "both '_'");

        info.NumberGroupSeparator = "'";

        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1_234_567", currency, info), "currency '_', number '''");
        Assert.IsFalse(BigDecimal.TryParse("1'234", currency, info, out _), "currency '_', number '''");
        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1'234'567", NumberStyles.Number, info), "currency '_', number '''");
        Assert.IsFalse(BigDecimal.TryParse("1_234", NumberStyles.Number, info, out _), "currency '_', number '''");

        info.CurrencyGroupSeparator = "'";

        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1'234'567", currency, info), "both '''");
        Assert.IsFalse(BigDecimal.TryParse("1_234", currency, info, out _), "both '''");

        info.CurrencyGroupSeparator = ",";

        Oracle.AssertValue(1234567, 0, BigDecimal.Parse("1,234,567", currency, info), "currency ',', number '''");
        Assert.IsFalse(BigDecimal.TryParse("1'234", currency, info, out _), "currency ',', number '''");
    }

    [TestMethod]
    public void OtherChangesOfMutableInfo()
    {
        // Only the group separator of the cached copy is refreshed, so changes to the other fields must not change the results compared with a new copy of the
        // format info.
        var info = CreateDifferingGroupSeparators();
        Action<NumberFormatInfo>[] changes = [
            i => i.NumberDecimalSeparator = ",",
            i => i.CurrencyDecimalSeparator = ",",
            i => i.NegativeSign = "~",
            i => i.PositiveSign = "#",
            i => i.CurrencySymbol = "CHF",
            i => i.NumberDecimalSeparator = "'",
            i => i.CurrencyDecimalSeparator = "1",
            i => i.NegativeSign = "'",
        ];

        foreach (var change in changes)
        {
            foreach (var style in CurrencyStyles)
            {
                foreach (string s in DifferingGroupSeparatorInputs)
                    _ = BigDecimal.TryParse(s, style, info, out _);
            }

            change(info);

            foreach (var style in CurrencyStyles)
            {
                foreach (string s in DifferingGroupSeparatorInputs.Concat(["1'234,5", "~1'234", "1'234#", "1'234 CHF", "1'2341", "1'234'"]))
                {
                    var copy = (NumberFormatInfo)info.Clone();
                    bool success = BigDecimal.TryParse(s, style, info, out var actual);
                    string context = $"'{s}', {style}, {info.NumberDecimalSeparator} {info.CurrencyDecimalSeparator} {info.NegativeSign} {info.PositiveSign} {info.CurrencySymbol}";

                    Assert.AreEqual(BigDecimal.TryParse(s, style, copy, out var expected), success, context);
                    Assert.AreEqual(expected, actual, context);
                }
            }
        }
    }

    [TestMethod]
    public void IntegerParsingOnlyReadsTheGroupSeparator()
    {
        // The cached copy is only refreshed with the group separator, which is only safe if the runtime's BigInteger parsing with AllowThousands reads no
        // other field. Changing all the other string fields (to a digit and to the group separator) must not change any result.
        string[] inputs = ["1'234", "1'2'3", "0'001", "1''2", "'1", "1'", "12345", "-1", "+1", "1.5", "1,5", "1 ", " 1", "(1)", "$1", "1e5", "1%", "NaN", "∞", "1'000\0", "١٢"];
        var original = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
        original.NumberGroupSeparator = "'";

        foreach (string value in new[] { "1", "'", "$" })
        {
            var changed = (NumberFormatInfo)original.Clone();

            foreach (var property in typeof(NumberFormatInfo).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.PropertyType == typeof(string) && property.CanWrite && property.Name is not nameof(NumberFormatInfo.NumberGroupSeparator))
                    property.SetValue(changed, value);
            }

            changed.NumberGroupSizes = [1, 2];
            changed.NumberDecimalDigits = 7;
            changed.DigitSubstitution = DigitShapes.NativeNational;

            foreach (string s in inputs)
            {
                bool expectedSuccess = BigInteger.TryParse(s, NumberStyles.AllowThousands, original, out var expected);
                bool success = BigInteger.TryParse(s, NumberStyles.AllowThousands, changed, out var actual);

                Assert.AreEqual(expectedSuccess, success, $"'{s}', fields changed to '{value}'");
                Assert.AreEqual(expected, actual, $"'{s}', fields changed to '{value}'");
            }
        }
    }

#if NET
    [TestMethod]
    public void CurrencyGroupSeparatorThatDiffersDoesNotCloneEveryTime()
    {
        // Allocation is compared with a format info whose group separators are the same: cloning a NumberFormatInfo on every parse allocates hundreds of bytes.
        var differing = NumberFormatInfo.ReadOnly(CreateDifferingGroupSeparators());
        var same = (NumberFormatInfo)differing.Clone();
        same.NumberGroupSeparator = same.CurrencyGroupSeparator;
        same = NumberFormatInfo.ReadOnly(same);

        double differingBytes = GetAllocatedBytesPerParse(differing);
        double sameBytes = GetAllocatedBytesPerParse(same);

        Assert.IsTrue(differingBytes - sameBytes < 64, $"{differingBytes} bytes per parse with differing group separators, {sameBytes} with the same ones");

        static double GetAllocatedBytesPerParse(NumberFormatInfo info)
        {
            const int Count = 2000;

            for (int i = 0; i < 100; i++)
                _ = BigDecimal.Parse("1'234'567.89 $", NumberStyles.Currency, info);

            long before = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < Count; i++)
                _ = BigDecimal.Parse("1'234'567.89 $", NumberStyles.Currency, info);

            return (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Count;
        }
    }
#endif

    // A format info whose currency group separator differs from the number group separator, which is not read-only.
    internal static NumberFormatInfo CreateDifferingGroupSeparators() => new() {
        NumberGroupSeparator = ",",
        CurrencyGroupSeparator = "'",
        CurrencySymbol = "$",
    };
}
