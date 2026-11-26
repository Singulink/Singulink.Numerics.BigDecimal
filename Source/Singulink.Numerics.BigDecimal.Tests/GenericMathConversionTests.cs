#if NET

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Singulink.Numerics.Tests;

[PrefixTestClass]
public class GenericMathConversionTests
{
    // Extreme value tests complete in milliseconds when the huge value guards work, so this only fails fast if they regress.
    private const int ExtremeValuesTimeout = 5000;

    private static readonly BigInteger LargePositive = BigInteger.Pow(10, 50) + 123;
    private static readonly BigInteger LargeNegative = -LargePositive;

    [TestMethod]
    public void ByteRoundTrips()
    {
        AssertRoundTrips(byte.MinValue);
        AssertRoundTrips((byte)1);
        AssertRoundTrips((byte)42);
        AssertRoundTrips(byte.MaxValue);
    }

    [TestMethod]
    public void SByteRoundTrips()
    {
        AssertRoundTrips(sbyte.MinValue);
        AssertRoundTrips((sbyte)-1);
        AssertRoundTrips((sbyte)0);
        AssertRoundTrips((sbyte)42);
        AssertRoundTrips(sbyte.MaxValue);
    }

    [TestMethod]
    public void Int16RoundTrips()
    {
        AssertRoundTrips(short.MinValue);
        AssertRoundTrips((short)-1);
        AssertRoundTrips((short)0);
        AssertRoundTrips((short)42);
        AssertRoundTrips(short.MaxValue);
    }

    [TestMethod]
    public void UInt16RoundTrips()
    {
        AssertRoundTrips(ushort.MinValue);
        AssertRoundTrips((ushort)42);
        AssertRoundTrips(ushort.MaxValue);
    }

    [TestMethod]
    public void Int32RoundTrips()
    {
        AssertRoundTrips(int.MinValue);
        AssertRoundTrips(-1);
        AssertRoundTrips(0);
        AssertRoundTrips(42);
        AssertRoundTrips(int.MaxValue);
    }

    [TestMethod]
    public void UInt32RoundTrips()
    {
        AssertRoundTrips(uint.MinValue);
        AssertRoundTrips(42u);
        AssertRoundTrips(uint.MaxValue);
    }

    [TestMethod]
    public void Int64RoundTrips()
    {
        AssertRoundTrips(long.MinValue);
        AssertRoundTrips(-1L);
        AssertRoundTrips(0L);
        AssertRoundTrips(42L);
        AssertRoundTrips(long.MaxValue);
    }

    [TestMethod]
    public void UInt64RoundTrips()
    {
        AssertRoundTrips(ulong.MinValue);
        AssertRoundTrips(42ul);
        AssertRoundTrips(ulong.MaxValue);
    }

    [TestMethod]
    public void IntPtrRoundTrips()
    {
        AssertRoundTrips(nint.MinValue);
        AssertRoundTrips((nint)(-1));
        AssertRoundTrips((nint)0);
        AssertRoundTrips((nint)42);
        AssertRoundTrips(nint.MaxValue);
    }

    [TestMethod]
    public void UIntPtrRoundTrips()
    {
        AssertRoundTrips(nuint.MinValue);
        AssertRoundTrips((nuint)42);
        AssertRoundTrips(nuint.MaxValue);
    }

    [TestMethod]
    public void Int128RoundTrips()
    {
        AssertRoundTrips(Int128.MinValue);
        AssertRoundTrips(Int128.NegativeOne);
        AssertRoundTrips(Int128.Zero);
        AssertRoundTrips((Int128)42);
        AssertRoundTrips((Int128)ulong.MaxValue + 1);
        AssertRoundTrips(-(Int128)ulong.MaxValue - 1);
        AssertRoundTrips(Int128.MaxValue);
    }

    [TestMethod]
    public void UInt128RoundTrips()
    {
        AssertRoundTrips(UInt128.MinValue);
        AssertRoundTrips((UInt128)42);
        AssertRoundTrips((UInt128)ulong.MaxValue + 1);
        AssertRoundTrips(UInt128.MaxValue);
    }

    [TestMethod]
    public void CharRoundTrips()
    {
        AssertRoundTrips(char.MinValue);
        AssertRoundTrips('A');
        AssertRoundTrips(char.MaxValue);
    }

    [TestMethod]
    public void BigIntegerRoundTrips()
    {
        AssertRoundTrips(BigInteger.MinusOne);
        AssertRoundTrips(BigInteger.Zero);
        AssertRoundTrips(new BigInteger(42));
        AssertRoundTrips((BigInteger)ulong.MaxValue + 1);
        AssertRoundTrips(LargePositive);
        AssertRoundTrips(LargeNegative);
    }

    [TestMethod]
    public void FromIntegerIsExactInAllModes()
    {
        Assert.AreEqual("42", BigDecimal.CreateChecked(42).ToString());
        Assert.AreEqual("-42", BigDecimal.CreateSaturating(-42L).ToString());
        Assert.AreEqual("42", BigDecimal.CreateTruncating((Int128)42).ToString());

        // Values that would be out of range for most types are still exact because BigDecimal is unbounded.
        Assert.AreEqual(LargePositive.ToString(CultureInfo.InvariantCulture), BigDecimal.CreateSaturating(LargePositive).ToString());
        Assert.AreEqual(LargeNegative.ToString(CultureInfo.InvariantCulture), BigDecimal.CreateTruncating(LargeNegative).ToString());
        Assert.AreEqual("340282366920938463463374607431768211455", BigDecimal.CreateTruncating(UInt128.MaxValue).ToString());
        Assert.AreEqual("-170141183460469231731687303715884105728", BigDecimal.CreateSaturating(Int128.MinValue).ToString());
    }

    [TestMethod]
    public void ToIntegerTruncatesFractionTowardZero()
    {
        // Matches what the BCL does for floating point sources, i.e. int.CreateChecked(1.9) == 1.
        Assert.AreEqual(int.CreateChecked(1.9), int.CreateChecked(BigDecimal.Parse("1.9")));
        Assert.AreEqual(int.CreateChecked(-1.9), int.CreateChecked(BigDecimal.Parse("-1.9")));

        AssertAllModes(1, BigDecimal.Parse("1.9"));
        AssertAllModes(-1, BigDecimal.Parse("-1.9"));
        AssertAllModes(0, BigDecimal.Parse("0.5"));
        AssertAllModes(0, BigDecimal.Parse("-0.5"));
        AssertAllModes(0, BigDecimal.Parse("0.0000000001"));
        AssertAllModes(0L, BigDecimal.Parse("-0.9999999999"));
        AssertAllModes((byte)255, BigDecimal.Parse("255.99"));
        AssertAllModes((byte)0, BigDecimal.Parse("-0.99"));
        AssertAllModes(0ul, BigDecimal.Parse("-0.5"));
        AssertAllModes(Int128.MaxValue, BigDecimal.CreateChecked(Int128.MaxValue) + BigDecimal.Parse("0.75"));
        AssertAllModes(Int128.MinValue, BigDecimal.CreateChecked(Int128.MinValue) - BigDecimal.Parse("0.75"));
        AssertAllModes(LargePositive, BigDecimal.CreateChecked(LargePositive) + BigDecimal.Parse("0.999"));
        AssertAllModes(LargeNegative, BigDecimal.CreateChecked(LargeNegative) - BigDecimal.Parse("0.999"));
        AssertAllModes((BigInteger)1234, BigDecimal.Parse("1234.5678"));
    }

    [TestMethod]
    public void ToIntegerCheckedOverflowThrows()
    {
        Assert.ThrowsExactly<OverflowException>(() => int.CreateChecked((BigDecimal)int.MaxValue + 1));
        Assert.ThrowsExactly<OverflowException>(() => int.CreateChecked((BigDecimal)int.MinValue - 1));
        Assert.ThrowsExactly<OverflowException>(() => byte.CreateChecked((BigDecimal)256));
        Assert.ThrowsExactly<OverflowException>(() => byte.CreateChecked(BigDecimal.Parse("-1")));
        Assert.ThrowsExactly<OverflowException>(() => sbyte.CreateChecked(BigDecimal.Parse("128.5")));
        Assert.ThrowsExactly<OverflowException>(() => uint.CreateChecked(BigDecimal.Parse("-1.5")));
        Assert.ThrowsExactly<OverflowException>(() => ulong.CreateChecked((BigDecimal)ulong.MaxValue + 1));
        Assert.ThrowsExactly<OverflowException>(() => CreateChecked<char>((BigDecimal)65536));
        Assert.ThrowsExactly<OverflowException>(() => Int128.CreateChecked(BigDecimal.CreateChecked(Int128.MaxValue) + 1));
        Assert.ThrowsExactly<OverflowException>(() => UInt128.CreateChecked(BigDecimal.CreateChecked(UInt128.MaxValue) + 1));
        Assert.ThrowsExactly<OverflowException>(() => UInt128.CreateChecked(BigDecimal.MinusOne));
        Assert.ThrowsExactly<OverflowException>(() => long.CreateChecked(BigDecimal.Pow10(40)));

        // In range after the fraction is truncated, so these must not throw.
        Assert.AreEqual(byte.MaxValue, byte.CreateChecked(BigDecimal.Parse("255.5")));
        Assert.AreEqual(sbyte.MinValue, sbyte.CreateChecked(BigDecimal.Parse("-128.5")));
    }

    [TestMethod]
    public void ToIntegerSaturatingClamps()
    {
        Assert.AreEqual(int.MaxValue, int.CreateSaturating(BigDecimal.Pow10(20)));
        Assert.AreEqual(int.MinValue, int.CreateSaturating(-BigDecimal.Pow10(20)));
        Assert.AreEqual(byte.MaxValue, byte.CreateSaturating((BigDecimal)300));
        Assert.AreEqual(byte.MinValue, byte.CreateSaturating(BigDecimal.Parse("-5.5")));
        Assert.AreEqual(sbyte.MaxValue, sbyte.CreateSaturating(BigDecimal.Parse("1000.9")));
        Assert.AreEqual(sbyte.MinValue, sbyte.CreateSaturating(BigDecimal.Parse("-1000.9")));
        Assert.AreEqual(ulong.MaxValue, ulong.CreateSaturating(BigDecimal.Pow10(30)));
        Assert.AreEqual(ulong.MinValue, ulong.CreateSaturating(-BigDecimal.Pow10(30)));
        Assert.AreEqual(char.MaxValue, CreateSaturating<char>((BigDecimal)70000));
        Assert.AreEqual(nint.MaxValue, nint.CreateSaturating(BigDecimal.Pow10(40)));
        Assert.AreEqual(nuint.MinValue, nuint.CreateSaturating(-BigDecimal.Pow10(40)));
        Assert.AreEqual(Int128.MaxValue, Int128.CreateSaturating(BigDecimal.Pow10(50)));
        Assert.AreEqual(Int128.MinValue, Int128.CreateSaturating(-BigDecimal.Pow10(50)));
        Assert.AreEqual(UInt128.MaxValue, UInt128.CreateSaturating(BigDecimal.Pow10(50)));
        Assert.AreEqual(UInt128.MinValue, UInt128.CreateSaturating(-BigDecimal.Pow10(50)));
    }

    [TestMethod]
    public void ToIntegerTruncatingSaturates()
    {
        // Matches the BCL for non-integer sources (decimal, double, etc.): only integer to integer conversions wrap in truncating mode.

        Assert.AreEqual(byte.CreateTruncating(-1.9m), byte.CreateTruncating(BigDecimal.Parse("-1.9")));
        Assert.AreEqual(int.CreateTruncating(1E+20m), int.CreateTruncating(BigDecimal.Pow10(20)));
        Assert.AreEqual(sbyte.CreateTruncating(128m), sbyte.CreateTruncating((BigDecimal)128));

        Assert.AreEqual(int.MaxValue, int.CreateTruncating((BigDecimal)int.MaxValue + 1));
        Assert.AreEqual(int.MaxValue, int.CreateTruncating((BigDecimal)(1L << 32) + 5));
        Assert.AreEqual(int.MinValue, int.CreateTruncating(-BigDecimal.Pow10(20)));
        Assert.AreEqual(byte.MaxValue, byte.CreateTruncating((BigDecimal)263));
        Assert.AreEqual(byte.MaxValue, byte.CreateTruncating(BigDecimal.Parse("257.9")));
        Assert.AreEqual(byte.MinValue, byte.CreateTruncating(BigDecimal.MinusOne));
        Assert.AreEqual(byte.MinValue, byte.CreateTruncating(BigDecimal.Parse("-1.5")));
        Assert.AreEqual(sbyte.MaxValue, sbyte.CreateTruncating((BigDecimal)128));
        Assert.AreEqual(sbyte.MinValue, sbyte.CreateTruncating(BigDecimal.Parse("-128.9")));
        Assert.AreEqual(ulong.MinValue, ulong.CreateTruncating(BigDecimal.MinusOne));
        Assert.AreEqual(char.MaxValue, CreateTruncating<char>((BigDecimal)65537));
        Assert.AreEqual(nint.MaxValue, nint.CreateTruncating(BigDecimal.Pow10(40)));
        Assert.AreEqual(UInt128.MinValue, UInt128.CreateTruncating(BigDecimal.MinusOne));
        Assert.AreEqual(Int128.MaxValue, Int128.CreateTruncating(BigDecimal.CreateChecked(Int128.MaxValue) + 1));
        Assert.AreEqual(UInt128.MaxValue, UInt128.CreateTruncating(BigDecimal.CreateChecked(UInt128.MaxValue) + 1));
        Assert.AreEqual(UInt128.MaxValue, UInt128.CreateTruncating(BigDecimal.Pow10(50)));
    }

    [TestMethod]
    public void ToIntegerMatchesDecimal()
    {
        AssertDecimalParity<byte>();
        AssertDecimalParity<sbyte>();
        AssertDecimalParity<short>();
        AssertDecimalParity<ushort>();
        AssertDecimalParity<int>();
        AssertDecimalParity<uint>();
        AssertDecimalParity<long>();
        AssertDecimalParity<ulong>();
        AssertDecimalParity<nint>();
        AssertDecimalParity<nuint>();
        AssertDecimalParity<Int128>();
        AssertDecimalParity<UInt128>();
        AssertDecimalParity<char>();
    }

    [TestMethod]
    public void GenericConsumerCode()
    {
        int[] values = [1, 2, 3, int.MaxValue, int.MaxValue];

        Assert.AreEqual(BigDecimal.Parse("4294967300"), Sum<BigDecimal>(values));

        Assert.AreEqual(BigDecimal.Parse("123"), Convert<int, BigDecimal>(123));
        Assert.AreEqual(BigDecimal.Parse("-123"), Convert<BigInteger, BigDecimal>(-123));
        Assert.AreEqual(123L, Convert<BigDecimal, long>(BigDecimal.Parse("123.99")));
        Assert.AreEqual(-123L, Convert<BigDecimal, long>(BigDecimal.Parse("-123.99")));
        Assert.AreEqual(LargePositive, Convert<BigDecimal, BigInteger>(BigDecimal.CreateChecked(LargePositive) + BigDecimal.Parse("0.5")));
        Assert.AreEqual(1.5, Convert<BigDecimal, double>(BigDecimal.Parse("1.5")));
        Assert.AreEqual(BigDecimal.Parse("1.5"), Convert<double, BigDecimal>(1.5));
        Assert.ThrowsExactly<OverflowException>(() => Convert<BigDecimal, short>((BigDecimal)short.MaxValue + 1));

        static T Sum<T>(int[] values) where T : INumber<T>
        {
            T sum = T.Zero;

            foreach (int value in values)
                sum += T.CreateChecked(value);

            return sum;
        }

        static TTo Convert<TFrom, TTo>(TFrom value)
            where TFrom : INumberBase<TFrom>
            where TTo : INumberBase<TTo>
        {
            return TTo.CreateChecked(value);
        }
    }

    [TestMethod]
    public void FloatingPointConversionsStillWork()
    {
        Assert.AreEqual(BigDecimal.Parse("1.5"), BigDecimal.CreateChecked(1.5));
        Assert.AreEqual(BigDecimal.Parse("1.5"), BigDecimal.CreateSaturating(1.5f));
        Assert.AreEqual(BigDecimal.Parse("-1.25"), BigDecimal.CreateTruncating(-1.25m));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateSaturating(double.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateTruncating(float.NaN));

        Assert.AreEqual(1.5, double.CreateChecked(BigDecimal.Parse("1.5")));
        Assert.AreEqual(-1.5f, float.CreateSaturating(BigDecimal.Parse("-1.5")));
        Assert.AreEqual(1.25m, decimal.CreateTruncating(BigDecimal.Parse("1.25")));

        // Out of range magnitudes become infinities.
        Assert.AreEqual(float.PositiveInfinity, float.CreateChecked(BigDecimal.Pow10(40)));
        Assert.AreEqual(double.NegativeInfinity, double.CreateSaturating(-BigDecimal.Pow10(400)));

        // Only the 7 digits a float reliably carries are kept (FloatConversion.Truncate), e.g. for integers above 7 digits.
        Assert.AreEqual(BigDecimal.Parse("16777220"), BigDecimal.CreateChecked(16777216f));
    }

    [TestMethod]
    public void NaNAndInfinityMatchBigInteger()
    {
        // Same as BigInteger: checked throws OverflowException for NaN and infinities, saturating/truncating convert NaN to zero and throw
        // OverflowException for infinities since there is no maximum value to saturate to.

        foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<OverflowException>(() => BigInteger.CreateChecked(value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateChecked(value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateChecked((float)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateChecked((Half)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateChecked((NFloat)value));
        }

        Assert.AreEqual(BigInteger.Zero, BigInteger.CreateSaturating(double.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateSaturating(double.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateTruncating(double.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateSaturating(float.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateTruncating(float.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateSaturating(Half.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateTruncating(Half.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateSaturating(NFloat.NaN));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.CreateTruncating(NFloat.NaN));

        foreach (double value in new[] { double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<OverflowException>(() => BigInteger.CreateSaturating(value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateSaturating(value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateTruncating(value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateSaturating((float)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateTruncating((float)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateSaturating((Half)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateTruncating((Half)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateSaturating((NFloat)value));
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.CreateTruncating((NFloat)value));
        }

        // The non-generic conversions are unchanged and still throw ArgumentOutOfRangeException.

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.FromDouble(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (BigDecimal)double.PositiveInfinity);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.FromSingle(float.NegativeInfinity));
    }

    [TestMethod]
    public void ToDecimalOutOfRange()
    {
        Assert.ThrowsExactly<OverflowException>(() => decimal.CreateChecked(BigDecimal.Pow10(40)));
        Assert.ThrowsExactly<OverflowException>(() => decimal.CreateChecked(-BigDecimal.Pow10(40)));

        Assert.AreEqual(decimal.MaxValue, decimal.CreateSaturating(BigDecimal.Pow10(40)));
        Assert.AreEqual(decimal.MinValue, decimal.CreateSaturating(-BigDecimal.Pow10(40)));
        Assert.AreEqual(decimal.MaxValue, decimal.CreateTruncating(BigDecimal.Pow10(40)));
        Assert.AreEqual(decimal.MinValue, decimal.CreateTruncating(-BigDecimal.Pow10(40)));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ToDecimalBoundaries()
    {
        var max = (BigDecimal)decimal.MaxValue; // 29 integer digits
        var min = (BigDecimal)decimal.MinValue;

        AssertDecimalAllModes(decimal.MaxValue, max);
        AssertDecimalAllModes(decimal.MinValue, min);
        AssertDecimalAllModes(decimal.MaxValue, max + BigDecimal.Parse("0.4"));
        AssertDecimalAllModes(decimal.MinValue, min - BigDecimal.Parse("0.4"));
        AssertDecimalAllModes(decimal.MaxValue, max - BigDecimal.Parse("0.4"));
        AssertOverflowAndClamp(max + 1, decimal.MaxValue);
        AssertOverflowAndClamp(min - 1, decimal.MinValue);
        AssertOverflowAndClamp(max + BigDecimal.Parse("0.5"), decimal.MaxValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(29) - BigDecimal.Parse("0.5"), decimal.MaxValue); // largest with 29 integer digits

        // 28 integer digits can't overflow, but fractions round to decimal's precision.
        var nines28 = BigDecimal.Pow10(28) - BigDecimal.Pow10(-2);
        AssertDecimalAllModes(10000000000000000000000000000m, nines28);
        AssertDecimalAllModes(-10000000000000000000000000000m, -nines28);
        AssertDecimalAllModes(1234567890123456789012345678.4m, BigDecimal.Parse("1234567890123456789012345678.4"));

        // 30 integer digits always clamp.
        AssertOverflowAndClamp(BigDecimal.Pow10(29), decimal.MaxValue);
        AssertOverflowAndClamp(-BigDecimal.Pow10(29), decimal.MinValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(29) + BigDecimal.Parse("0.5"), decimal.MaxValue);

        // Extreme exponents: clamp or zero without materializing anything.
        AssertOverflowAndClamp(BigDecimal.Pow10(int.MaxValue), decimal.MaxValue);
        AssertOverflowAndClamp(-BigDecimal.Pow10(int.MaxValue), decimal.MinValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(10000000), decimal.MaxValue);
        AssertOverflowAndClamp(-BigDecimal.Pow10(10000000), decimal.MinValue);
        AssertDecimalAllModes(0m, BigDecimal.Pow10(int.MinValue));
        AssertDecimalAllModes(0m, -BigDecimal.Pow10(-10000000));
        AssertDecimalAllModes(0.0000000000000000000000000001m, BigDecimal.Pow10(-28));
        AssertDecimalAllModes(0m, BigDecimal.Pow10(-29));
    }

    [TestMethod]
    public void ThirdPartyIntegerType()
    {
        Assert.AreEqual((BigDecimal)int.MaxValue, BigDecimal.CreateChecked(new TestNumber<IntegerKind>(int.MaxValue)));

        // Third-party targets get the exact integer (their range is unknown), so this is not affected by the huge value guard for BCL types.
        Assert.AreEqual(int.MaxValue, CreateSaturating<TestNumber<IntegerKind>>(BigDecimal.Pow10(45)).Value);
        Assert.AreEqual(BigInteger.Pow(10, 45), TestNumber<IntegerKind>.LastBigIntegerConvertedFrom);
        Assert.AreEqual(int.MinValue, CreateTruncating<TestNumber<IntegerKind>>(-BigDecimal.Pow10(45) - BigDecimal.Parse("0.5")).Value);
        Assert.AreEqual(-BigInteger.Pow(10, 45), TestNumber<IntegerKind>.LastBigIntegerConvertedFrom);
        Assert.AreEqual(0, CreateChecked<TestNumber<IntegerKind>>(BigDecimal.Pow10(-2147483647)).Value);

        // Neither BigDecimal nor BigInteger know this type, so this goes through the integer type probe and the type's own conversions to/from BigInteger.

        Assert.AreEqual(BigDecimal.Parse("-42"), BigDecimal.CreateChecked(new TestNumber<IntegerKind>(-42)));
        Assert.AreEqual(BigDecimal.Parse("42"), BigDecimal.CreateSaturating(new TestNumber<IntegerKind>(42)));
        Assert.AreEqual((BigDecimal)int.MinValue, BigDecimal.CreateTruncating(new TestNumber<IntegerKind>(int.MinValue)));

        Assert.AreEqual(42, CreateChecked<TestNumber<IntegerKind>>(BigDecimal.Parse("42.9")).Value);
        Assert.AreEqual(-42, CreateSaturating<TestNumber<IntegerKind>>(BigDecimal.Parse("-42.9")).Value);
        Assert.AreEqual(int.MaxValue, CreateTruncating<TestNumber<IntegerKind>>((BigDecimal)int.MaxValue).Value);

        Assert.ThrowsExactly<OverflowException>(() => CreateChecked<TestNumber<IntegerKind>>((BigDecimal)int.MaxValue + 1));
        Assert.AreEqual(int.MaxValue, CreateSaturating<TestNumber<IntegerKind>>(BigDecimal.Pow10(20)).Value);
        Assert.AreEqual(int.MaxValue, CreateTruncating<TestNumber<IntegerKind>>((BigDecimal)int.MaxValue + 1).Value);
        Assert.AreEqual(int.MinValue, CreateTruncating<TestNumber<IntegerKind>>(-BigDecimal.Pow10(20)).Value);
    }

    [TestMethod]
    public void FromHalf()
    {
        // Half values reliably carry 3 significant digits, so like float and double (FloatConversion.Truncate) only those are kept.

        foreach (var create in new Func<Half, BigDecimal>[] { BigDecimal.CreateChecked, BigDecimal.CreateSaturating, BigDecimal.CreateTruncating })
        {
            // (Half)0.1 is exactly 0.0999755859375.
            Assert.AreEqual(BigDecimal.Parse("0.1"), create((Half)0.1));
            Assert.AreEqual(BigDecimal.Parse("-0.1"), create((Half)(-0.1)));
            Assert.AreEqual(BigDecimal.Parse("1.5"), create((Half)1.5));
            Assert.AreEqual(BigDecimal.Parse("-2.25"), create((Half)(-2.25)));
            Assert.AreEqual(BigDecimal.Parse("0.333"), create((Half)(1.0 / 3)));
            Assert.AreEqual(BigDecimal.Zero, create(Half.Zero));
            Assert.AreEqual(BigDecimal.Zero, create(Half.NegativeZero));
            Assert.AreEqual(BigDecimal.Parse("65500"), create(Half.MaxValue));
            Assert.AreEqual(BigDecimal.Parse("-65500"), create(Half.MinValue));
            Assert.AreEqual(BigDecimal.Parse("0.0000000596"), create(Half.Epsilon));

            // Integers above 999 lose digits beyond the third, the same way float does above 7 digits (see FloatingPointConversionsStillWork).
            Assert.AreEqual(BigDecimal.Parse("1230"), create((Half)1234));
        }
    }

    [TestMethod]
    public void FromHalfIsNormalized()
    {
        // Values with trailing zeros must be equal to the same value created any other way (see ConvertToBigDecimalTests.FromDoubleIsNormalized).

        foreach (int value in new[] { 10, 20, 100, -100, 120, 500, 1000, 2000, -2000, 60000 })
        {
            var expected = (BigDecimal)value;

            var half = (Half)value;

            foreach (var actual in new[] { BigDecimal.CreateChecked(half), BigDecimal.CreateSaturating(half), BigDecimal.CreateTruncating(half) })
            {
                Assert.IsTrue(actual == expected);
                Assert.IsTrue(actual.Equals((object)expected));
                Assert.AreEqual(expected.GetHashCode(), actual.GetHashCode());
                Assert.AreEqual(0, actual.CompareTo(expected));
                Assert.AreEqual(expected.Precision, actual.Precision);
            }
        }
    }

    [TestMethod]
    public void ToHalf()
    {
        foreach (var create in new Func<BigDecimal, Half>[] { CreateChecked<Half>, CreateSaturating<Half>, CreateTruncating<Half> })
        {
            Assert.AreEqual((Half)0.1, create(BigDecimal.Parse("0.1")));
            Assert.AreEqual((Half)(-0.1), create(BigDecimal.Parse("-0.1")));
            Assert.AreEqual((Half)1.5, create(BigDecimal.Parse("1.5")));
            Assert.AreEqual((Half)(-2.25), create(BigDecimal.Parse("-2.25")));
            Assert.AreEqual(Half.MaxValue, create((BigDecimal)65504));
            Assert.AreEqual(Half.MinValue, create((BigDecimal)(-65504)));
            Assert.AreEqual(Half.Epsilon, create(BigDecimal.Parse("0.0000000596")));
            Assert.AreEqual(Half.Zero, create(BigDecimal.Parse("0.00000000001")));

            // Out of range magnitudes become infinities, the same as for float and double.
            Assert.AreEqual(Half.PositiveInfinity, create((BigDecimal)65520));
            Assert.AreEqual(Half.PositiveInfinity, create(BigDecimal.Pow10(10)));
            Assert.AreEqual(Half.NegativeInfinity, create(-BigDecimal.Pow10(10)));

            // 1 + 2^-11 + 2^-60 rounds up to 1 + 2^-10 directly, but going through double would lose the 2^-60 and round the tie to even (1).
            var value = BigDecimal.One + BigDecimal.Parse("0.00048828125") + BigDecimal.Parse("0.000000000000000000867361737988403547205962240695953369140625");
            Assert.AreEqual(BitConverter.UInt16BitsToHalf(0x3C01), create(value));
        }
    }

    [TestMethod]
    public void FromNFloat()
    {
        // Only the branch for the pointer size of the process running the tests is exercised: NFloat is a double in 64-bit processes and a float in 32-bit
        // processes. Normal test runs are 64-bit, so the 32-bit (float) branch is only covered when the tests are run as x86, e.g. after
        // "dotnet build -f net8.0 -a x86" with the x86 dotnet host.

        foreach (var create in new Func<NFloat, BigDecimal>[] { BigDecimal.CreateChecked, BigDecimal.CreateSaturating, BigDecimal.CreateTruncating })
        {
            Assert.AreEqual(BigDecimal.Parse("0.1"), create((NFloat)0.1));
            Assert.AreEqual(BigDecimal.Parse("-1.5"), create((NFloat)(-1.5)));
            Assert.AreEqual(BigDecimal.Zero, create((NFloat)0));

            // Same digits as the float or double NFloat wraps.
            Assert.AreEqual(NFloat.Size is 8 ? BigDecimal.CreateChecked(1.0 / 3) : BigDecimal.CreateChecked(1.0f / 3), create((NFloat)1 / 3));
            Assert.AreEqual(NFloat.Size is 8 ? BigDecimal.CreateChecked(double.MaxValue) : BigDecimal.CreateChecked(float.MaxValue), create(NFloat.MaxValue));
        }
    }

    [TestMethod]
    public void ToNFloat()
    {
        // See FromNFloat about the untested 32-bit branch.

        foreach (var create in new Func<BigDecimal, NFloat>[] { CreateChecked<NFloat>, CreateSaturating<NFloat>, CreateTruncating<NFloat> })
        {
            Assert.AreEqual((NFloat)0.1, create(BigDecimal.Parse("0.1")));
            Assert.AreEqual((NFloat)(-1.5), create(BigDecimal.Parse("-1.5")));
            Assert.AreEqual(NFloat.PositiveInfinity, create(BigDecimal.Pow10(400)));
            Assert.AreEqual(NFloat.NegativeInfinity, create(-BigDecimal.Pow10(400)));
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponentsBelowOne()
    {
        foreach (var value in new[] { BigDecimal.Pow10(-2147483647), BigDecimal.Pow10(-1000000), -BigDecimal.Pow10(-1000000), BigDecimal.Pow10(int.MinValue) })
        {
            AssertAllModes(0, value);
            AssertAllModes(0L, value);
            AssertAllModes(0ul, value);
            AssertAllModes((byte)0, value);
            AssertAllModes((char)0, value);
            AssertAllModes(Int128.Zero, value);
            AssertAllModes(UInt128.Zero, value);
            AssertAllModes(BigInteger.Zero, value);
        }

        // Many digits but still below one.
        var almostOne = BigDecimal.One - BigDecimal.Pow10(-10000);
        AssertAllModes(0, almostOne);
        AssertAllModes(0, -almostOne);
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponentsAboveRange()
    {
        foreach (var value in new[] { BigDecimal.Pow10(2147483647), -BigDecimal.Pow10(2147483647), BigDecimal.Pow10(10000000), -BigDecimal.Pow10(10000000) })
        {
            bool negative = BigDecimal.IsNegative(value);

            AssertOverflowAndClamp(value, negative ? int.MinValue : int.MaxValue);
            AssertOverflowAndClamp(value, negative ? long.MinValue : long.MaxValue);
            AssertOverflowAndClamp(value, negative ? ulong.MinValue : ulong.MaxValue);
            AssertOverflowAndClamp(value, negative ? byte.MinValue : byte.MaxValue);
            AssertOverflowAndClamp(value, negative ? char.MinValue : char.MaxValue);
            AssertOverflowAndClamp(value, negative ? nint.MinValue : nint.MaxValue);
            AssertOverflowAndClamp(value, negative ? Int128.MinValue : Int128.MaxValue);
            AssertOverflowAndClamp(value, negative ? UInt128.MinValue : UInt128.MaxValue);
            AssertOverflowAndClamp(value, negative ? decimal.MinValue : decimal.MaxValue);
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void HugeValueGuardBoundary()
    {
        var uint128Max = BigDecimal.CreateChecked(UInt128.MaxValue); // 39 digits
        var int128Max = BigDecimal.CreateChecked(Int128.MaxValue); // 39 digits
        var int128Min = BigDecimal.CreateChecked(Int128.MinValue); // 39 digits
        var fraction = BigDecimal.Parse("0.999");

        AssertAllModes(UInt128.MaxValue, uint128Max);
        AssertAllModes(UInt128.MaxValue, uint128Max + fraction);
        AssertOverflowAndClamp(uint128Max + 1, UInt128.MaxValue);

        AssertAllModes(Int128.MaxValue, int128Max + fraction);
        AssertAllModes(Int128.MinValue, int128Min - fraction);
        AssertOverflowAndClamp(int128Max + 1, Int128.MaxValue);
        AssertOverflowAndClamp(int128Min - 1, Int128.MinValue);

        // Largest values with 39 integer digits and smallest with 40.
        var below = BigDecimal.Pow10(39) - BigDecimal.Pow10(-5);
        AssertOverflowAndClamp(below, UInt128.MaxValue);
        AssertOverflowAndClamp(-below, Int128.MinValue);
        AssertOverflowAndClamp(-below, UInt128.MinValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(39), UInt128.MaxValue);
        AssertOverflowAndClamp(-BigDecimal.Pow10(39), Int128.MinValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(39) + fraction, Int128.MaxValue);
        AssertOverflowAndClamp(BigDecimal.Pow10(39), long.MaxValue);

        // BigInteger keeps the exact value.
        AssertAllModes(BigInteger.Pow(10, 39), BigDecimal.Pow10(39) + fraction);
        AssertAllModes(-BigInteger.Pow(10, 45), -BigDecimal.Pow10(45));
    }

    [TestMethod]
    public void NonIntegerThirdPartyTypeIsNotSupported()
    {
        // The type can convert its integral values to BigInteger, but since it can represent fractions it must not convert only some of its values.

        foreach (var value in new[] { new TestNumber<FixedPointKind>(2), new TestNumber<FixedPointKind>(2) / new TestNumber<FixedPointKind>(4) })
        {
            Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateChecked(value));
            Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateSaturating(value));
            Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateTruncating(value));
        }

        foreach (var value in new[] { BigDecimal.Parse("2"), BigDecimal.Parse("0.5") })
        {
            Assert.ThrowsExactly<NotSupportedException>(() => CreateChecked<TestNumber<FixedPointKind>>(value));
            Assert.ThrowsExactly<NotSupportedException>(() => CreateSaturating<TestNumber<FixedPointKind>>(value));
            Assert.ThrowsExactly<NotSupportedException>(() => CreateTruncating<TestNumber<FixedPointKind>>(value));
        }
    }

    [TestMethod]
    public void ModuloTwoTypeIsNotSupported()
    {
        // One plus one is zero, so the integer type probe can't divide by two and the type is treated as unsupported instead of throwing. Division by
        // zero returns zero for this type (rather than throwing), so the probe's explicit zero check is what decides this.

        var one = new TestNumber<Modulo2Kind>(1);
        Assert.IsTrue(TestNumber<Modulo2Kind>.IsZero(one + one));
        Assert.IsTrue(TestNumber<Modulo2Kind>.IsZero(one / (one + one)));

        Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateChecked(one));
        Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateSaturating(one));
        Assert.ThrowsExactly<NotSupportedException>(() => BigDecimal.CreateTruncating(one));
        Assert.ThrowsExactly<NotSupportedException>(() => CreateChecked<TestNumber<Modulo2Kind>>(BigDecimal.One));
        Assert.ThrowsExactly<NotSupportedException>(() => CreateSaturating<TestNumber<Modulo2Kind>>(BigDecimal.One));
        Assert.ThrowsExactly<NotSupportedException>(() => CreateTruncating<TestNumber<Modulo2Kind>>(BigDecimal.One));
    }

    [TestMethod]
    public void ThrowingProbeTypeUsesItsOwnConversion()
    {
        // Division and IsInteger throw, so the type is treated as not being an integer type: conversions to BigDecimal use the type's own conversion, and
        // conversions from BigDecimal are not supported (the type only converts to BigDecimal). The type's BigInteger conversions are off by 1000, so
        // going through BigInteger instead would give a different result.

        var value = new TestNumber<ThrowingProbeKind>(42);
        Assert.ThrowsExactly<NotImplementedException>(() => value / value);
        Assert.AreEqual(new BigInteger(1042), BigInteger.CreateChecked(value));

        Assert.AreEqual((BigDecimal)42, BigDecimal.CreateChecked(value));
        Assert.AreEqual((BigDecimal)42, BigDecimal.CreateSaturating(value));
        Assert.AreEqual((BigDecimal)42, BigDecimal.CreateTruncating(value));

        Assert.ThrowsExactly<NotSupportedException>(() => CreateChecked<TestNumber<ThrowingProbeKind>>((BigDecimal)42));
        Assert.ThrowsExactly<NotSupportedException>(() => CreateSaturating<TestNumber<ThrowingProbeKind>>((BigDecimal)42));
        Assert.ThrowsExactly<NotSupportedException>(() => CreateTruncating<TestNumber<ThrowingProbeKind>>((BigDecimal)42));
    }

    private static void AssertDecimalAllModes(decimal expected, BigDecimal value)
    {
        // decimal equality ignores the scale, so also compare the strings (except for zero, whose scale is not meaningful here).

        foreach (decimal result in new[] { decimal.CreateChecked(value), decimal.CreateSaturating(value), decimal.CreateTruncating(value) })
        {
            Assert.AreEqual(expected, result);

            if (expected is not 0)
                Assert.AreEqual(expected.ToString(CultureInfo.InvariantCulture), result.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void AssertOverflowAndClamp<T>(BigDecimal value, T clamped) where T : INumberBase<T>
    {
        Assert.ThrowsExactly<OverflowException>(() => T.CreateChecked(value));
        Assert.AreEqual(clamped, T.CreateSaturating(value));
        Assert.AreEqual(clamped, T.CreateTruncating(value));
    }

    private static void AssertRoundTrips<T>(T value) where T : INumberBase<T>
    {
        // BigInteger knows every BCL integer type, so use it as the reference for the expected value.
        var expectedInteger = BigInteger.CreateChecked(value);
        var expected = (BigDecimal)expectedInteger;
        string expectedString = expectedInteger.ToString(CultureInfo.InvariantCulture);

        Assert.AreEqual(expected, BigDecimal.CreateChecked(value));
        Assert.AreEqual(expected, BigDecimal.CreateSaturating(value));
        Assert.AreEqual(expected, BigDecimal.CreateTruncating(value));
        Assert.AreEqual(expectedString, BigDecimal.CreateChecked(value).ToString());

        AssertAllModes(value, expected);
    }

    private static void AssertAllModes<T>(T expected, BigDecimal value) where T : INumberBase<T>
    {
        Assert.AreEqual(expected, T.CreateChecked(value));
        Assert.AreEqual(expected, T.CreateSaturating(value));
        Assert.AreEqual(expected, T.CreateTruncating(value));
    }

    private static void AssertDecimalParity<T>() where T : INumberBase<T>, IMinMaxValue<T>
    {
        var values = new List<decimal> {
            0m, 0.5m, -0.5m, 0.999m, -0.999m, 1m, -1m, 1.9m, -1.9m,
            1E+20m, -1E+20m, 7.9E+27m, -7.9E+27m, decimal.MaxValue, decimal.MinValue, decimal.MaxValue - 0.5m, decimal.MinValue + 0.5m,
        };

        foreach (var bound in new[] { T.MinValue, T.MaxValue })
        {
            decimal d;

            try
            {
                d = decimal.CreateChecked(bound);
            }
            catch (OverflowException)
            {
                continue;
            }

            foreach (decimal offset in new[] { -1.5m, -1m, -0.5m, 0m, 0.5m, 1m, 1.5m })
            {
                if (offset < 0 ? d >= decimal.MinValue - offset : d <= decimal.MaxValue - offset)
                    values.Add(d + offset);
            }
        }

        foreach (decimal d in values)
        {
            var bd = (BigDecimal)d;
            string message = $"{typeof(T).Name} from {d}";

            Assert.AreEqual(Outcome(() => T.CreateChecked(d)), Outcome(() => T.CreateChecked(bd)), "Checked " + message);
            Assert.AreEqual(Outcome(() => T.CreateSaturating(d)), Outcome(() => T.CreateSaturating(bd)), "Saturating " + message);
            Assert.AreEqual(Outcome(() => T.CreateTruncating(d)), Outcome(() => T.CreateTruncating(bd)), "Truncating " + message);
        }

        static string Outcome(Func<T> create)
        {
            try
            {
                return "Value: " + create().ToString();
            }
            catch (Exception ex)
            {
                return "Exception: " + ex.GetType().Name;
            }
        }
    }

    // Some types (e.g. char) implement the generic math interfaces explicitly and some (e.g. TestNumber) rely on default interface
    // implementations, so these give access to the static methods on them.

    private static T CreateChecked<T>(BigDecimal value) where T : INumberBase<T> => T.CreateChecked(value);

    private static T CreateSaturating<T>(BigDecimal value) where T : INumberBase<T> => T.CreateSaturating(value);

    private static T CreateTruncating<T>(BigDecimal value) where T : INumberBase<T> => T.CreateTruncating(value);
}

#endif