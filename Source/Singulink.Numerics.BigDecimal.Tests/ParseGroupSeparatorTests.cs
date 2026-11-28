using System.Globalization;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests group separators that follow leading zeros (i.e. "0,001"), which used to fail to parse because the leading zeros were removed before the group
/// separator aware parsing. The results are compared with <see cref="decimal"/> parsing.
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
}
