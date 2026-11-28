using System;
using System.Globalization;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that NaN and infinity values throw the same exception in every <see cref="FloatConversion"/> mode. The <see cref="FloatConversion.ParseString"/>
/// mode used to throw <see cref="FormatException"/> because the "NaN" and "∞" strings failed to parse.
/// </summary>
[PrefixTestClass]
public class FloatConversionNonFiniteTests
{
    private static readonly FloatConversion[] AllModes = (FloatConversion[])Enum.GetValues(typeof(FloatConversion));

    [TestMethod]
    public void AllModesThrowTheSameException()
    {
        foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var expectedType = GetExceptionType(() => BigDecimal.FromDouble(value, FloatConversion.Exact));
            Assert.IsTrue(typeof(ArgumentException).IsAssignableFrom(expectedType), expectedType.Name);

            foreach (var mode in AllModes)
            {
                Assert.AreEqual(expectedType, GetExceptionType(() => BigDecimal.FromDouble(value, mode)), $"{value} {mode}");
                Assert.AreEqual(expectedType, GetExceptionType(() => BigDecimal.FromSingle((float)value, mode)), $"{value}f {mode}");
            }

            Assert.AreEqual(expectedType, GetExceptionType(() => (BigDecimal)value), $"(BigDecimal){value}");
            Assert.AreEqual(expectedType, GetExceptionType(() => (BigDecimal)(float)value), $"(BigDecimal){value}f");
        }
    }

    [TestMethod]
    public void ParseStringModeStillParsesFiniteValues()
    {
        Assert.AreEqual(BigDecimal.Parse("0.1", CultureInfo.InvariantCulture), BigDecimal.FromDouble(0.1, FloatConversion.ParseString));
        Assert.AreEqual(BigDecimal.Parse("-1.5", CultureInfo.InvariantCulture), BigDecimal.FromSingle(-1.5f, FloatConversion.ParseString));
        Assert.AreEqual(BigDecimal.Pow10(20), BigDecimal.FromDouble(1e20, FloatConversion.ParseString));
        Assert.AreEqual(BigDecimal.Pow10(-20), BigDecimal.FromSingle(1e-20f, FloatConversion.ParseString));
    }

    private static Type GetExceptionType(Func<BigDecimal> action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            return ex.GetType();
        }

        Assert.Fail("No exception was thrown.");
        return null!;
    }
}
