using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

[PrefixTestClass]
public class ConvertToBigDecimalTests
{
    // Values that are exactly representable as double (so every conversion mode produces the same number), many of them with trailing zeros.
    private static readonly double[] NormalizationTestValues = [
        0, 1, -1, 7, 0.5, -0.25, 2.5, 10, 20, 100, -100, 120, 1500, -1500, 2000, 10000, 65500, 1e6, 1e7, 1e10, -1e10, 1.5e10, 1e14, 1e15, 9e15, 1e16, 1e17,
        1e20, -1e20, 1e22, 1024000, 16777216, 33554430,
    ];

    private static readonly FloatConversion[] AllFloatConversions = [
        FloatConversion.Roundtrip, FloatConversion.Truncate, FloatConversion.Exact, FloatConversion.ParseString,
    ];

    [TestMethod]
    public void FromDoubleExact()
    {
        Assert.AreEqual("0.1000000000000000055511151231257827021181583404541015625", BigDecimal.FromDouble(0.1, FloatConversion.Exact).ToString());
    }

    [TestMethod]
    public void FromSingleExact()
    {
        Assert.AreEqual("0.100000001490116119384765625", BigDecimal.FromSingle(0.1f, FloatConversion.Exact).ToString());
    }

    [TestMethod]
    public void FromDoubleTruncate()
    {
        Assert.AreEqual("0.1", BigDecimal.FromDouble(0.1, FloatConversion.Truncate).ToString());
    }

    [TestMethod]
    public void FromSingleTruncate()
    {
        Assert.AreEqual("0.1", BigDecimal.FromSingle(0.1f, FloatConversion.Truncate).ToString());
    }

    [TestMethod]
    public void FromDoubleParseString()
    {
        Assert.AreEqual("0.1", BigDecimal.FromDouble(0.1, FloatConversion.ParseString).ToString());
    }

    [TestMethod]
    public void FromSingleParseString()
    {
        Assert.AreEqual("0.1", BigDecimal.FromSingle(0.1f, FloatConversion.ParseString).ToString());
    }

    [TestMethod]
    public void FromDecimal()
    {
        // https://github.com/Singulink/Singulink.Numerics.BigDecimal/issues/7

        decimal d = 0.04m / 3;
        Assert.AreEqual(d.ToString(), ((BigDecimal)d).ToString());

        d = 1m / 3;
        Assert.AreEqual(d.ToString(), ((BigDecimal)d).ToString());

        d = -1m / 3;
        Assert.AreEqual(d.ToString(), ((BigDecimal)d).ToString());
    }

    [TestMethod]
    public void FromDoubleIsNormalized()
    {
        // Values with trailing zeros (e.g. 100) must be equal to the same value created any other way. Float conversions used to keep the trailing zeros in
        // the mantissa, which made them compare unequal and have different hash codes and precision.

        foreach (double value in NormalizationTestValues)
        {
            foreach (FloatConversion mode in AllFloatConversions)
                AssertSameValue(value, BigDecimal.FromDouble(value, mode), $"double {value:R} {mode}");

            AssertSameValue(value, (BigDecimal)value, $"(BigDecimal){value:R}");
        }
    }

    [TestMethod]
    public void FromSingleIsNormalized()
    {
        foreach (double value in NormalizationTestValues)
        {
            float f = (float)value;

            // Only values that are exactly representable as float and have no more than the 7 digits FloatConversion.Truncate keeps, so every conversion
            // mode produces the same number.
            if (f != value || ParseRoundtripString(value).Precision > 7)
                continue;

            foreach (FloatConversion mode in AllFloatConversions)
                AssertSameValue(value, BigDecimal.FromSingle(f, mode), $"float {value:R} {mode}");

            AssertSameValue(value, (BigDecimal)f, $"(BigDecimal){value:R}f");
        }
    }

    private static void AssertSameValue(double expected, BigDecimal actual, string message)
    {
        var others = new List<BigDecimal> { ParseRoundtripString(expected) };

        if (Math.Floor(expected) == expected)
            others.Add(new BigInteger(expected));

        if (Math.Abs(expected) < 7.9e28)
            others.Add((decimal)expected);

        foreach (var other in others)
        {
            Assert.IsTrue(actual == other, message);
            Assert.IsTrue(actual.Equals(other), message);
            Assert.IsTrue(actual.Equals((object)other), message);
            Assert.AreEqual(other.GetHashCode(), actual.GetHashCode(), message);
            Assert.AreEqual(0, actual.CompareTo(other), message);
            Assert.AreEqual(other.Precision, actual.Precision, message);
            Assert.AreEqual(other.ToString(), actual.ToString(), message);
            Assert.AreEqual(other.ToString("R", CultureInfo.InvariantCulture), actual.ToString("R", CultureInfo.InvariantCulture), message);
        }
    }

    private static BigDecimal ParseRoundtripString(double value)
    {
        return BigDecimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}