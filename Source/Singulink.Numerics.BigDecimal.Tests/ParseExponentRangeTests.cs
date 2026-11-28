using System;
using System.Globalization;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests parsing values whose exponent fits in an <see cref="int"/> but whose combined exponent (after accounting for the digits) does not. TryParse used to
/// throw <see cref="OverflowException"/> for these. Parse throws <see cref="OverflowException"/> for them like version 3.6.0 did (and like <see
/// cref="decimal.Parse(string)"/> does for values out of its range), while exponents that don't fit in an <see cref="int"/> at all are a format error.
/// </summary>
[PrefixTestClass]
public class ParseExponentRangeTests
{
    private const NumberStyles Float = NumberStyles.Float;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    [DataRow("10E2147483647")]
    [DataRow("1230E2147483647")]
    [DataRow("-1230E+2147483647")]
    [DataRow("1.5E-2147483648")]
    [DataRow("0.1E-2147483648")]
    [DataRow("-0.01E-2147483647")]
    [DataRow("123456789.123456789E-2147483640")]
    [DataRow("100000000000000000000E2147483640")]
    public void OutOfRangeFailsWithoutThrowing(string s)
    {
        Assert.IsFalse(BigDecimal.TryParse(s, Float, Invariant, out var result));
        Assert.AreEqual(BigDecimal.Zero, result);

        Assert.IsFalse(BigDecimal.TryParse(s.AsSpan(), Float, Invariant, out result));
        Assert.AreEqual(BigDecimal.Zero, result);

        Assert.IsFalse(BigDecimal.TryParse($"({s})", NumberStyles.Float | NumberStyles.AllowParentheses, Invariant, out result));
        Assert.AreEqual(BigDecimal.Zero, result);

        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Parse(s, Float, Invariant));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Parse(s.AsSpan(), Float, Invariant));

        // A sign inside parentheses is a format error, which takes precedence.
        if (s[0] is '-')
            Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse($"({s})", NumberStyles.Float | NumberStyles.AllowParentheses, Invariant));
        else
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Parse($"({s})", NumberStyles.Float | NumberStyles.AllowParentheses, Invariant));
    }

    [TestMethod]
    [DataRow("1E2147483648")]
    [DataRow("1E-2147483649")]
    [DataRow("1E99999999999999999999")]
    [DataRow("-1E-99999999999999999999")]
    [DataRow("0E99999999999")]
    [DataRow("10E2147483647x")]
    [DataRow("10E2147483647E1")]
    public void ExponentThatDoesNotFitInIntIsFormatError(string s)
    {
        // Version 3.6.0 threw FormatException for these because the exponent is parsed as an int, including zero with such an exponent, and for invalid
        // input that would otherwise overflow.
        Assert.IsFalse(BigDecimal.TryParse(s, Float, Invariant, out var result));
        Assert.AreEqual(BigDecimal.Zero, result);
        Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s, Float, Invariant));
        Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s.AsSpan(), Float, Invariant));
    }

    [TestMethod]
    [DataRow("5E")]
    [DataRow("5e")]
    [DataRow("5E+")]
    [DataRow("5E-")]
    [DataRow("-5E-")]
    [DataRow("5.5E")]
    [DataRow("5E ")]
    [DataRow("E5")]
    [DataRow("5E1E")]
    public void EmptyOrMissingExponentDigitsAreFormatError(string s)
    {
        // An exponent character must be followed by an exponent (version 3.6.0 rejected these too, on every runtime).
        foreach (var style in new[] { NumberStyles.Float, NumberStyles.Any & ~NumberStyles.AllowHexSpecifier })
        {
            Assert.IsFalse(BigDecimal.TryParse(s, style, Invariant, out var result), s);
            Assert.AreEqual(BigDecimal.Zero, result);
            Assert.ThrowsExactly<FormatException>(() => BigDecimal.Parse(s, style, Invariant), s);
        }

        // decimal rejects them as well.
        Assert.IsFalse(decimal.TryParse(s, Float, Invariant, out _), s);
    }

    [TestMethod]
    public void BoundariesInRange()
    {
        Assert.AreEqual(new BigDecimal(1, int.MaxValue), BigDecimal.Parse("10E2147483646", Float, Invariant));
        Assert.AreEqual(new BigDecimal(1, int.MaxValue), BigDecimal.Parse("1E2147483647", Float, Invariant));
        Assert.AreEqual(new BigDecimal(-123, int.MaxValue - 2), BigDecimal.Parse("-12.3E2147483646", Float, Invariant));
        Assert.AreEqual(new BigDecimal(1, int.MinValue), BigDecimal.Parse("0.1E-2147483647", Float, Invariant));
        Assert.AreEqual(new BigDecimal(1, int.MinValue), BigDecimal.Parse("1E-2147483648", Float, Invariant));
        Assert.AreEqual(new BigDecimal(15, int.MinValue), BigDecimal.Parse("0.150E-2147483646", Float, Invariant));

        // Zero is zero regardless of the exponent.
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Parse("0E2147483647", Float, Invariant));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Parse("0.000E-2147483648", Float, Invariant));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Parse("-000E+2147483647", Float, Invariant));
    }
}
