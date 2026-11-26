using System;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests for the explicit conversion operators to integer types. These also run on .NET Framework since the operators (and their huge value guard) are
/// part of the .NET Standard build.
/// </summary>
[PrefixTestClass]
public class ExplicitConversionTests
{
    // These tests complete in milliseconds when the huge value guard works, so this only fails fast if it regresses.
    private const int ExtremeValuesTimeout = 5000;

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponentsBelowOne()
    {
        var values = new[] {
            BigDecimal.Pow10(-2147483647), BigDecimal.Pow10(int.MinValue), BigDecimal.Pow10(-1000000), -BigDecimal.Pow10(-1000000),
            BigDecimal.One - BigDecimal.Pow10(-10000), BigDecimal.Pow10(-10000) - BigDecimal.One, BigDecimal.Parse("0.999"), BigDecimal.Parse("-0.5"),
        };

        foreach (var value in values)
        {
            Assert.AreEqual(BigInteger.Zero, (BigInteger)value);
            Assert.AreEqual((byte)0, (byte)value);
            Assert.AreEqual((sbyte)0, (sbyte)value);
            Assert.AreEqual((short)0, (short)value);
            Assert.AreEqual((ushort)0, (ushort)value);
            Assert.AreEqual(0, (int)value);
            Assert.AreEqual(0u, (uint)value);
            Assert.AreEqual(0L, (long)value);
            Assert.AreEqual(0ul, (ulong)value);
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponentsAboveRange()
    {
        foreach (var value in new[] { BigDecimal.Pow10(2147483647), -BigDecimal.Pow10(2147483647), BigDecimal.Pow10(10000000), -BigDecimal.Pow10(10000000) })
        {
            Assert.ThrowsExactly<OverflowException>(() => (byte)value);
            Assert.ThrowsExactly<OverflowException>(() => (sbyte)value);
            Assert.ThrowsExactly<OverflowException>(() => (short)value);
            Assert.ThrowsExactly<OverflowException>(() => (ushort)value);
            Assert.ThrowsExactly<OverflowException>(() => (int)value);
            Assert.ThrowsExactly<OverflowException>(() => (uint)value);
            Assert.ThrowsExactly<OverflowException>(() => (long)value);
            Assert.ThrowsExactly<OverflowException>(() => (ulong)value);
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void HugeValueGuardBoundary()
    {
        var fraction = BigDecimal.Parse("0.999");

        // In range after truncating the fraction.
        Assert.AreEqual(ulong.MaxValue, (ulong)((BigDecimal)ulong.MaxValue + fraction));
        Assert.AreEqual(long.MinValue, (long)((BigDecimal)long.MinValue - fraction));
        Assert.ThrowsExactly<OverflowException>(() => (ulong)((BigDecimal)ulong.MaxValue + 1));

        // Largest values with 39 integer digits and smallest with 40.
        var below = BigDecimal.Pow10(39) - BigDecimal.Pow10(-5);
        Assert.ThrowsExactly<OverflowException>(() => (ulong)below);
        Assert.ThrowsExactly<OverflowException>(() => (long)-below);
        Assert.ThrowsExactly<OverflowException>(() => (ulong)BigDecimal.Pow10(39));
        Assert.ThrowsExactly<OverflowException>(() => (long)-BigDecimal.Pow10(39));
        Assert.ThrowsExactly<OverflowException>(() => (int)(BigDecimal.Pow10(39) + fraction));

        // BigInteger keeps the exact value on both sides of the boundary.
        Assert.AreEqual(BigInteger.Pow(10, 39) - 1, (BigInteger)below);
        Assert.AreEqual(BigInteger.Pow(10, 39), (BigInteger)(BigDecimal.Pow10(39) + fraction));
        Assert.AreEqual(-BigInteger.Pow(10, 45), (BigInteger)(-BigDecimal.Pow10(45) - fraction));
    }
}