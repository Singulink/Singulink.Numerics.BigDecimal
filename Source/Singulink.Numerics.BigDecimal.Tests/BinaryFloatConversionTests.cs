using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

#if NET
using System.Runtime.InteropServices;
#endif

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests for conversions from <see cref="BigDecimal"/> to binary floating-point types, which must be correctly rounded (to nearest, ties to even) from the exact
/// value and produce infinities for out of range values on every target framework. The oracle converts the result and its neighbors back to exact decimal
/// values, so it doesn't depend on the runtime's parser (which is not correctly rounded on .NET Framework). Inputs, midpoints and comparisons are all computed
/// with <see cref="ExactDecimal"/>, so the oracle doesn't depend on the library's arithmetic or comparisons either.
/// </summary>
[PrefixTestClass]
public class BinaryFloatConversionTests
{
    // These tests complete in milliseconds when values far out of range are decided without building huge integers, so this only fails fast if that regresses.
    private const int ExtremeValuesTimeout = 5000;

    private static readonly Format DoubleFormat = new(significandBits: 53, exponentBits: 11);
    private static readonly Format SingleFormat = new(significandBits: 24, exponentBits: 8);

#if NET
    private static readonly Format HalfFormat = new(significandBits: 11, exponentBits: 5);

    // Half conversions are only available through generic math.
    private static readonly Format[] AllFormats = [DoubleFormat, SingleFormat, HalfFormat];
#else
    private static readonly Format[] AllFormats = [DoubleFormat, SingleFormat];
#endif

    [TestMethod]
    public void Zero()
    {
        Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits((double)BigDecimal.Zero));
        Assert.AreEqual(0, SingleToBits((float)BigDecimal.Zero));
        AssertCorrectlyRounded(BigDecimal.Zero);
    }

    [TestMethod]
    public void PreviouslyWrongOnNetFramework()
    {
        // 1 + 2^-53 is exactly halfway between 1 and the next double, so anything above it must round up. The .NET Framework parser returned 1.
        var tie = ExactDecimal.One + Pow2(-53);
        Assert.AreEqual(1.0000000000000002, (double)(tie + ExactDecimal.Pow10(-64)).ToBigDecimal());
        Assert.AreEqual(1.0, (double)tie.ToBigDecimal());
        Assert.AreEqual(1.0, (double)(tie - ExactDecimal.Pow10(-64)).ToBigDecimal());

        // The .NET Framework parser threw OverflowException for these.
        Assert.AreEqual(double.PositiveInfinity, (double)new BigDecimal(1, 400));
        Assert.AreEqual(double.NegativeInfinity, (double)new BigDecimal(-1, 400));
        Assert.AreEqual(float.PositiveInfinity, (float)new BigDecimal(1, 50));
        Assert.AreEqual(float.NegativeInfinity, (float)new BigDecimal(-1, 50));
    }

    [TestMethod]
    public void RandomValuesOverFullRange()
    {
        var random = new Random(42);
        int cases = 0;

        for (int i = 0; i < 4000; i++)
        {
            int digits = random.Next(1, i % 10 is 0 ? 120 : 25);

            // Integer digit counts from below the zero threshold of double to above its infinity threshold.
            int integerDigits = random.Next(-330, 316);
            var value = new BigDecimal(RandomInteger(random, digits), integerDigits - digits);
            cases += AssertCorrectlyRounded(value);
        }

        // Concentrated on the float and Half ranges.
        for (int i = 0; i < 3000; i++)
        {
            int digits = random.Next(1, 25);
            int integerDigits = i % 2 is 0 ? random.Next(-50, 44) : random.Next(-10, 8);
            var value = new BigDecimal(RandomInteger(random, digits), integerDigits - digits);
            cases += AssertCorrectlyRounded(value);
        }

        Assert.AreEqual(7000 * AllFormats.Length, cases);
    }

    [TestMethod]
    public void RandomDoublesRoundTrip()
    {
        var random = new Random(43);
        int cases = 0;

        for (int i = 0; i < 3000; i++)
        {
            ulong bits = RandomBits(random, 64);

            if (((bits >> 52) & 0x7FF) is 0x7FF)
                continue; // NaN or infinity

            AssertRoundTrips(BitConverter.Int64BitsToDouble((long)bits));
            cases++;
        }

        foreach (double value in new[] { double.MaxValue, double.MinValue, double.Epsilon, -double.Epsilon, 1.0, -1.0, 0.1, 1e308, 1e-308, 2.2250738585072014E-308, 2.2250738585072009E-308 })
            AssertRoundTrips(value);

        Assert.IsTrue(cases > 2900, $"only {cases} random doubles were checked");
    }

    [TestMethod]
    public void RandomSinglesRoundTrip()
    {
        var random = new Random(44);
        int cases = 0;

        for (int i = 0; i < 3000; i++)
        {
            uint bits = (uint)RandomBits(random, 32);

            if (((bits >> 23) & 0xFF) is 0xFF)
                continue;

            AssertRoundTrips(BitsToSingle(bits));
            cases++;
        }

        foreach (float value in new[] { float.MaxValue, float.MinValue, float.Epsilon, -float.Epsilon, 1.0f, -1.0f, 0.1f, 1e38f, 1.17549435E-38f })
            AssertRoundTrips(value);

        Assert.IsTrue(cases > 2900, $"only {cases} random singles were checked");
    }

    [TestMethod]
    public void HalfwayCases()
    {
        var random = new Random(45);
        int cases = 0;

        foreach (var format in AllFormats)
        {
            for (int i = 0; i < 1500; i++)
            {
                // Random finite magnitudes, including subnormals and the largest finite value.
                ulong bits = RandomBits(random, format.TotalBits - 1) % format.InfinityBits;

                if (i % 5 is 0)
                    bits %= 1UL << (format.SignificandBits - 1); // subnormal

                var lower = format.ToExact(bits);
                var upper = format.ToExact(bits + 1); // the next value up, or 2^(MaxExponent + 1) for infinity
                var midpoint = ExactDecimal.Midpoint(lower, upper);

                // Ties go to the even significand, and anything that is not a tie, however close, must not.
                ulong even = (bits & 1) is 0 ? bits : bits + 1;
                var epsilon = ExactDecimal.Pow10(midpoint.IntegerDigits - 60 - random.Next(0, 1000));

                AssertConvertsTo(format, midpoint, even);
                AssertConvertsTo(format, midpoint - epsilon, bits);
                AssertConvertsTo(format, midpoint + epsilon, bits + 1);
                AssertConvertsTo(format, lower, bits);

                AssertConvertsTo(format, -midpoint, even | format.SignBit);
                AssertConvertsTo(format, -(midpoint - epsilon), bits | format.SignBit);
                AssertConvertsTo(format, -(midpoint + epsilon), (bits + 1) | format.SignBit);
                cases += 7;
            }
        }

        Assert.AreEqual(1500 * 7 * AllFormats.Length, cases);
    }

    [TestMethod]
    public void SubnormalBoundaries()
    {
        foreach (var format in AllFormats)
        {
            var minSubnormal = format.ToExact(1);
            var halfMinSubnormal = ExactDecimal.Midpoint(ExactDecimal.Zero, minSubnormal);
            var tiny = ExactDecimal.Pow10(halfMinSubnormal.IntegerDigits - 100);

            // At or below half of the smallest subnormal value the result is a zero with the sign of the value (-0.0, like double.Parse("-1e-400")).
            AssertConvertsTo(format, halfMinSubnormal, 0);
            AssertConvertsTo(format, -halfMinSubnormal, format.SignBit);
            AssertConvertsTo(format, halfMinSubnormal - tiny, 0);
            AssertConvertsTo(format, tiny, 0);
            AssertConvertsTo(format, -tiny, format.SignBit);

            AssertConvertsTo(format, halfMinSubnormal + tiny, 1);
            AssertConvertsTo(format, -(halfMinSubnormal + tiny), 1 | format.SignBit);
            AssertConvertsTo(format, minSubnormal, 1);
            AssertConvertsTo(format, ExactDecimal.Midpoint(minSubnormal, format.ToExact(2)), 2); // tie between 1 and 2 goes to even
            AssertConvertsTo(format, ExactDecimal.Midpoint(format.ToExact(2), format.ToExact(3)), 2); // tie between 2 and 3 goes to even

            // Between the largest subnormal and the smallest normal value.
            ulong maxSubnormal = (1UL << (format.SignificandBits - 1)) - 1;
            var minNormal = format.ToExact(maxSubnormal + 1);
            var subnormalMidpoint = ExactDecimal.Midpoint(format.ToExact(maxSubnormal), minNormal);
            AssertConvertsTo(format, subnormalMidpoint, maxSubnormal + 1);
            AssertConvertsTo(format, subnormalMidpoint - tiny, maxSubnormal);
            AssertConvertsTo(format, minNormal, maxSubnormal + 1);
        }

        Assert.AreEqual(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits((double)new BigDecimal(-1, -400)));
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits((double)Parse("-2.4703282292062327E-324")));
        Assert.AreEqual(double.Epsilon, (double)Parse("2.4703282292062328E-324"));
        Assert.AreEqual(0, SingleToBits((float)new BigDecimal(1, -46)));
        Assert.AreEqual(float.Epsilon, (float)Parse("7.1E-46"));
    }

    [TestMethod]
    public void OverflowBoundaries()
    {
        foreach (var format in AllFormats)
        {
            ulong maxBits = format.InfinityBits - 1;
            var max = format.ToExact(maxBits);
            var threshold = ExactDecimal.Midpoint(max, format.ToExact(format.InfinityBits)); // max + half an ulp
            var tiny = ExactDecimal.Pow10(max.IntegerDigits - 200);

            AssertConvertsTo(format, max, maxBits);
            AssertConvertsTo(format, -max, maxBits | format.SignBit);
            AssertConvertsTo(format, threshold - tiny, maxBits);
            AssertConvertsTo(format, -(threshold - tiny), maxBits | format.SignBit);

            // The largest significand is odd, so the tie goes to infinity.
            AssertConvertsTo(format, threshold, format.InfinityBits);
            AssertConvertsTo(format, -threshold, format.InfinityBits | format.SignBit);
            AssertConvertsTo(format, threshold + tiny, format.InfinityBits);
            AssertConvertsTo(format, threshold * 2, format.InfinityBits);
            AssertConvertsTo(format, -(threshold * 1000), format.InfinityBits | format.SignBit);
        }

        Assert.AreEqual(double.MaxValue, (double)Parse("1.7976931348623158E308"));
        Assert.AreEqual(double.PositiveInfinity, (double)Parse("1.7976931348623159E308"));
        Assert.AreEqual(1e308, (double)new BigDecimal(1, 308));
        Assert.AreEqual(double.PositiveInfinity, (double)new BigDecimal(1, 309));
        Assert.AreEqual(float.MaxValue, (float)Parse("3.4028235E38"));
        Assert.AreEqual(float.PositiveInfinity, (float)Parse("3.40282357E38"));
        Assert.AreEqual(float.PositiveInfinity, (float)new BigDecimal(1, 39));
    }

    [TestMethod]
    public void PowersOfTwoAndNeighbors()
    {
        int cases = 0;

        foreach (var format in AllFormats)
        {
            int minExponent = format.MinExponent - format.SignificandBits + 1;

            for (int exponent = minExponent; exponent <= format.MaxExponent; exponent++)
            {
                var power = Pow2(exponent);
                var tiny = ExactDecimal.Pow10(power.IntegerDigits - 40);

                AssertCorrectlyRounded(format, power);
                AssertCorrectlyRounded(format, power + tiny);
                AssertCorrectlyRounded(format, power - tiny);
                AssertCorrectlyRounded(format, -power);
                cases += 4;

                if (format == DoubleFormat && exponent % 7 is not 0)
                    continue;

                // Halfway to the neighbors on both sides (the spacing below a normal power of two is half the spacing above it).
                var up = power + Pow2(exponent - format.SignificandBits);
                var down = power - Pow2(exponent - format.SignificandBits - 1);

                AssertCorrectlyRounded(format, up);
                AssertCorrectlyRounded(format, up + tiny);
                AssertCorrectlyRounded(format, down);
                AssertCorrectlyRounded(format, down - tiny);
                cases += 4;
            }
        }

        Assert.IsTrue(cases > 8000, $"only {cases} cases were checked");
    }

    [TestMethod]
    public void LongMantissas()
    {
        var random = new Random(46);
        int cases = 0;

        for (int i = 0; i < 40; i++)
        {
            // Thousands of digits, with the value in the normal range of double.
            int digits = random.Next(1000, 4000);
            var value = new BigDecimal(RandomInteger(random, digits), random.Next(-300, 300) - digits);
            AssertCorrectlyRounded(value);

            // A midpoint pushed off the tie by a digit thousands of places later.
            ulong bits = RandomBits(random, 62) % DoubleFormat.InfinityBits;
            var midpoint = ExactDecimal.Midpoint(DoubleFormat.ToExact(bits), DoubleFormat.ToExact(bits + 1));
            var epsilon = ExactDecimal.Pow10(midpoint.IntegerDigits - digits);

            AssertConvertsTo(DoubleFormat, midpoint + epsilon, bits + 1);
            AssertConvertsTo(DoubleFormat, midpoint - epsilon, bits);
            cases++;
        }

        Assert.AreEqual(40, cases);
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponents()
    {
        var huge = new[] {
            new BigDecimal(1, int.MaxValue),
            new BigDecimal(1, 1000000000),
            new BigDecimal(BigInteger.Pow(10, 50) + 1, int.MaxValue - 10),
            new BigDecimal(BigInteger.Pow(10, 500) + 1, 10000000),
            new BigDecimal(BigInteger.Pow(10, 500) + 1, -501 + 310),
        };

        foreach (var value in huge)
        {
            var negated = Negate(value);
            Assert.AreEqual(double.PositiveInfinity, (double)value);
            Assert.AreEqual(double.NegativeInfinity, (double)negated);
            Assert.AreEqual(float.PositiveInfinity, (float)value);
            Assert.AreEqual(float.NegativeInfinity, (float)negated);
        }

        var tiny = new[] {
            new BigDecimal(1, int.MinValue),
            new BigDecimal(1, -2000000000),
            new BigDecimal(BigInteger.Pow(10, 50) + 1, int.MinValue),
            new BigDecimal(1, -10000000),
        };

        foreach (var value in tiny)
        {
            var negated = Negate(value);
            Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits((double)value));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits((double)negated));
            Assert.AreEqual(0, SingleToBits((float)value));
            Assert.AreEqual(SingleToBits(-0.0f), SingleToBits((float)negated));
        }

        // Many digits that are decided by the integer digit count alone, and many digits in range where the exact path has to do the work.
        var wide = ExactDecimal.Pow10(100000) + ExactDecimal.Pow10(-100000);
        Assert.AreEqual(double.PositiveInfinity, (double)wide.ToBigDecimal());
        Assert.AreEqual(float.NegativeInfinity, (float)(-wide).ToBigDecimal());

        var nearOne = ExactDecimal.One + ExactDecimal.Pow10(-20000);
        Assert.AreEqual(1.0, (double)nearOne.ToBigDecimal());
        Assert.AreEqual(-1.0f, (float)(-nearOne).ToBigDecimal());
        Assert.AreEqual(1.0000000000000002, (double)(nearOne + Pow2(-53)).ToBigDecimal());
    }

    [TestMethod]
    public void DoubleRoundingIsAvoided()
    {
        // These are just above a float (or Half) midpoint by less than half a double ulp, so rounding to double first produces an exact tie that then
        // rounds to even (down), while the correct result rounds up.

        var floatCase = (ExactDecimal.One + Pow2(-24) + Pow2(-80)).ToBigDecimal();
        Assert.AreEqual(1.0f + SinglePow2(-23), (float)floatCase);
        Assert.AreEqual(1.0f, (float)(double)floatCase);

        var random = new Random(47);
        int cases = 0;

        for (int i = 0; i < 4000; i++)
        {
            uint bits = (uint)(RandomBits(random, 31) % SingleFormat.InfinityBits);

            if ((bits & 1) is not 0)
                bits--; // even significand, so a tie rounds down

            var midpoint = ExactDecimal.Midpoint(SingleFormat.ToExact(bits), SingleFormat.ToExact(bits + 1));
            var epsilon = ExactDecimal.Pow10(midpoint.IntegerDigits - 20 - random.Next(5, 30)); // well below half a double ulp

            AssertConvertsTo(SingleFormat, midpoint + epsilon, bits + 1);
            AssertConvertsTo(SingleFormat, -(midpoint + epsilon), (bits + 1) | SingleFormat.SignBit);
            cases++;
        }

        Assert.AreEqual(4000, cases);

#if NET
        var halfCase = (ExactDecimal.One + Pow2(-11) + Pow2(-30)).ToBigDecimal();
        Assert.AreEqual(BitConverter.UInt16BitsToHalf(0x3C01), Half.CreateChecked(halfCase));
        Assert.AreEqual(BitConverter.UInt16BitsToHalf(0x3C00), (Half)(float)halfCase);

        for (int i = 0; i < 4000; i++)
        {
            ushort bits = (ushort)(RandomBits(random, 15) % HalfFormat.InfinityBits);

            if ((bits & 1) is not 0)
                bits--;

            var midpoint = ExactDecimal.Midpoint(HalfFormat.ToExact(bits), HalfFormat.ToExact(bits + 1UL));
            var epsilon = ExactDecimal.Pow10(midpoint.IntegerDigits - 10 - random.Next(0, 40)); // below half a float ulp for many of them

            AssertConvertsTo(HalfFormat, midpoint + epsilon, bits + 1UL);
            cases++;
        }

        Assert.AreEqual(8000, cases);
#endif
    }

    [TestMethod]
    public void NegativeValuesMirrorPositiveValues()
    {
        var random = new Random(48);
        int cases = 0;

        for (int i = 0; i < 4000; i++)
        {
            int digits = random.Next(1, 40);
            var mantissa = BigInteger.Abs(RandomInteger(random, digits));
            int exponent = random.Next(-340, 320);
            var value = new BigDecimal(mantissa, exponent);
            var negated = new BigDecimal(-mantissa, exponent);

            Assert.AreEqual(-(double)value, (double)negated);
            Assert.AreEqual(-(float)value, (float)negated);
            Assert.AreEqual(BitConverter.DoubleToInt64Bits((double)value) | long.MinValue, BitConverter.DoubleToInt64Bits((double)negated));
            cases++;
        }

        Assert.AreEqual(4000, cases);
    }

#if NET
    [TestMethod]
    public void MatchesRuntimeParser()
    {
        // The .NET Core 3.0+ parsers are correctly rounded, so they are an independent oracle where they're available.

        var random = new Random(49);
        var values = new List<BigDecimal>();

        for (int i = 0; i < 3000; i++)
        {
            int digits = random.Next(1, i % 20 is 0 ? 800 : 30);
            values.Add(new BigDecimal(RandomInteger(random, digits), random.Next(-340, 320) - digits));
            values.Add(new BigDecimal(RandomInteger(random, digits), random.Next(-50, 45) - digits));
            values.Add(new BigDecimal(RandomInteger(random, digits), random.Next(-10, 7) - digits));
        }

        foreach (var format in AllFormats)
        {
            for (int i = 0; i < 300; i++)
            {
                ulong bits = RandomBits(random, format.TotalBits - 1) % format.InfinityBits;
                var midpoint = ExactDecimal.Midpoint(format.ToExact(bits), format.ToExact(bits + 1));
                var epsilon = ExactDecimal.Pow10(midpoint.IntegerDigits - 30 - random.Next(0, 100));

                values.Add(midpoint.ToBigDecimal());
                values.Add((midpoint + epsilon).ToBigDecimal());
                values.Add((midpoint - epsilon).ToBigDecimal());
            }
        }

        const NumberStyles style = NumberStyles.Float;

        foreach (var value in values)
        {
            string s = ToScientificString(value);

            Assert.AreEqual(BitConverter.DoubleToInt64Bits(double.Parse(s, style, CultureInfo.InvariantCulture)), BitConverter.DoubleToInt64Bits((double)value), s);
            Assert.AreEqual(BitConverter.SingleToInt32Bits(float.Parse(s, style, CultureInfo.InvariantCulture)), BitConverter.SingleToInt32Bits((float)value), s);
#if NET9_0_OR_GREATER
            // The .NET 8 Half parser rounds through double, e.g. 5.33163547515869140625000000000001E-5 (just above the midpoint between the subnormals
            // 894 * 2^-24 and 895 * 2^-24) parses as 894 instead of 895, so it is only an oracle on later runtimes.
            Assert.AreEqual(BitConverter.HalfToUInt16Bits(Half.Parse(s, style, CultureInfo.InvariantCulture)), BitConverter.HalfToUInt16Bits(Half.CreateChecked(value)), s);
#endif
        }

        Assert.AreEqual(9000 + (900 * AllFormats.Length), values.Count);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(double.Parse("-1e-400", CultureInfo.InvariantCulture)), BitConverter.DoubleToInt64Bits((double)new BigDecimal(-1, -400)));
    }

    /// <summary>
    /// Gets the exact value in the form <c>d.dddE+x</c> from the fields of the value (not from the library's formatting). The .NET 8 parser returns zero for
    /// some long digit strings with an exponent far below -1000 (e.g. 787 digits followed by <c>E-1087</c>, a value near 3.2E-301), which .NET 11 parses
    /// correctly, so the exponent is kept close to the value's magnitude.
    /// </summary>
    private static string ToScientificString(BigDecimal value)
    {
        var (mantissa, exponent) = Oracle.Decompose(value);
        string digits = BigInteger.Abs(mantissa).ToString(CultureInfo.InvariantCulture);
        string sign = mantissa.Sign < 0 ? "-" : string.Empty;

        return $"{sign}{digits[0]}.{digits.Substring(1)}E{exponent + digits.Length - 1}";
    }

    [TestMethod]
    public void GenericMathMatchesExplicitConversions()
    {
        var random = new Random(50);
        var values = new List<BigDecimal> {
            BigDecimal.Zero,
            new BigDecimal(1, 400),
            new BigDecimal(-1, 400),
            new BigDecimal(1, -400),
            new BigDecimal(-1, -400),
            new BigDecimal(1, int.MaxValue),
            new BigDecimal(-1, int.MinValue),
            65520,
            (ExactDecimal.One + Pow2(-53) + ExactDecimal.Pow10(-64)).ToBigDecimal(),
        };

        for (int i = 0; i < 500; i++)
            values.Add(new BigDecimal(RandomInteger(random, random.Next(1, 40)), random.Next(-360, 330)));

        int cases = 0;

        foreach (var value in values)
        {
            long doubleBits = BitConverter.DoubleToInt64Bits((double)value);
            int singleBits = BitConverter.SingleToInt32Bits((float)value);
            ushort halfBits = (ushort)HalfFormat.Convert(value);

            Assert.AreEqual(doubleBits, BitConverter.DoubleToInt64Bits(double.CreateChecked(value)));
            Assert.AreEqual(doubleBits, BitConverter.DoubleToInt64Bits(double.CreateSaturating(value)));
            Assert.AreEqual(doubleBits, BitConverter.DoubleToInt64Bits(double.CreateTruncating(value)));

            Assert.AreEqual(singleBits, BitConverter.SingleToInt32Bits(float.CreateChecked(value)));
            Assert.AreEqual(singleBits, BitConverter.SingleToInt32Bits(float.CreateSaturating(value)));
            Assert.AreEqual(singleBits, BitConverter.SingleToInt32Bits(float.CreateTruncating(value)));

            Assert.AreEqual(halfBits, BitConverter.HalfToUInt16Bits(Half.CreateChecked(value)));
            Assert.AreEqual(halfBits, BitConverter.HalfToUInt16Bits(Half.CreateSaturating(value)));
            Assert.AreEqual(halfBits, BitConverter.HalfToUInt16Bits(Half.CreateTruncating(value)));

            // NFloat wraps a double in 64-bit processes and a float in 32-bit processes.
            double expectedNFloat = NFloat.Size is 8 ? (double)value : (float)value;
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedNFloat), BitConverter.DoubleToInt64Bits(NFloat.CreateChecked(value).Value));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedNFloat), BitConverter.DoubleToInt64Bits(NFloat.CreateSaturating(value).Value));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expectedNFloat), BitConverter.DoubleToInt64Bits(NFloat.CreateTruncating(value).Value));
            cases++;
        }

        Assert.AreEqual(509, cases);
    }
#endif

    /// <summary>
    /// Checks the value against every format and returns the number of formats checked.
    /// </summary>
    private static int AssertCorrectlyRounded(BigDecimal value)
    {
        AssertCorrectlyRounded(DoubleFormat, value);
        AssertCorrectlyRounded(SingleFormat, value);
#if NET
        AssertCorrectlyRounded(HalfFormat, value);
#endif
        return AllFormats.Length;
    }

    private static void AssertCorrectlyRounded(Format format, ExactDecimal value) => AssertCorrectlyRounded(format, value.ToBigDecimal());

    /// <summary>
    /// Checks that the conversion result is the format value nearest to the exact value (ties to even) by comparing the exact value with the exact midpoints
    /// between the result and its neighbors.
    /// </summary>
    private static void AssertCorrectlyRounded(Format format, BigDecimal value)
    {
        ulong bits = format.Convert(value);
        var exact = ExactDecimal.Of(value);
        string message = $"{format.SignificandBits}-bit significand conversion of {exact} gave 0x{bits:X}";

        bool negative = (bits & format.SignBit) is not 0;
        ulong magnitude = bits & ~format.SignBit;
        var absValue = ExactDecimal.Abs(exact);

        // Zeros keep the sign of the value (BigDecimal has no negative zero, so a zero value gives positive zero).
        Assert.AreEqual(exact.Sign < 0, negative, message);
        Assert.IsTrue(magnitude <= format.InfinityBits, message);

        // The midpoint below the result (zero for a zero result) and above it, where the value above the largest finite value is 2^(MaxExponent + 1).
        var lowerMidpoint = magnitude is 0 ? ExactDecimal.Zero : ExactDecimal.Midpoint(format.ToExact(magnitude - 1), format.ToExact(magnitude));
        bool even = (magnitude & 1) is 0;

        if (magnitude == format.InfinityBits)
        {
            Assert.IsTrue(absValue > lowerMidpoint || (absValue == lowerMidpoint && even), message);
            return;
        }

        var upperMidpoint = ExactDecimal.Midpoint(format.ToExact(magnitude), format.ToExact(magnitude + 1));

        if (magnitude is not 0)
            Assert.IsTrue(absValue > lowerMidpoint || (absValue == lowerMidpoint && even), message);

        Assert.IsTrue(absValue < upperMidpoint || (absValue == upperMidpoint && even), message);
    }

    private static void AssertConvertsTo(Format format, ExactDecimal value, ulong expectedBits)
    {
        var bigDecimal = value.ToBigDecimal();
        ulong bits = format.Convert(bigDecimal);
        Assert.AreEqual(expectedBits, bits, $"{format.SignificandBits}-bit significand conversion of {value}");
        AssertCorrectlyRounded(format, bigDecimal);
    }

    private static void AssertRoundTrips(double value)
    {
        var exact = DoubleFormat.ToExact((ulong)BitConverter.DoubleToInt64Bits(value) & ~DoubleFormat.SignBit);

        if (value < 0)
            exact = -exact;

        Assert.AreEqual(BitConverter.DoubleToInt64Bits(value is 0 ? 0 : value), BitConverter.DoubleToInt64Bits((double)exact.ToBigDecimal()), $"{value:R}");

#if NET
        // The shortest round-trippable string is also a value whose nearest double is the original value.
        Assert.AreEqual(value is 0 ? 0 : value, (double)ExactDecimal.Parse(value.ToString("R", CultureInfo.InvariantCulture)).ToBigDecimal());
#endif
    }

    private static void AssertRoundTrips(float value)
    {
        var exact = SingleFormat.ToExact((uint)SingleToBits(value) & ~(uint)SingleFormat.SignBit);

        if (value < 0)
            exact = -exact;

        var bigDecimal = exact.ToBigDecimal();
        Assert.AreEqual(SingleToBits(value is 0 ? 0 : value), SingleToBits((float)bigDecimal), $"{value:R}");
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(value is 0 ? 0 : value), BitConverter.DoubleToInt64Bits((double)bigDecimal), $"{value:R}");

#if NET
        Assert.AreEqual(value is 0 ? 0 : value, (float)ExactDecimal.Parse(value.ToString("R", CultureInfo.InvariantCulture)).ToBigDecimal());
#endif
    }

    private static ExactDecimal Pow2(int exponent) => ExactDecimal.Pow2(exponent);

    private static float SinglePow2(int exponent) => (float)Math.Pow(2, exponent);

    /// <summary>
    /// Creates a value from an invariant culture string without the library's parser.
    /// </summary>
    private static BigDecimal Parse(string s) => ExactDecimal.Parse(s).ToBigDecimal();

    private static BigDecimal Negate(BigDecimal value)
    {
        var (mantissa, exponent) = Oracle.Decompose(value);
        return new BigDecimal(-mantissa, exponent);
    }

    private static ulong RandomBits(Random random, int count)
    {
        ulong bits = ((ulong)(uint)random.Next() << 33) ^ ((ulong)(uint)random.Next() << 11) ^ (uint)random.Next();
        return count is 64 ? bits : bits & ((1UL << count) - 1);
    }

    private static BigInteger RandomInteger(Random random, int digits)
    {
        var sb = new StringBuilder(digits + 1);

        if (random.Next(2) is 0)
            sb.Append('-');

        sb.Append((char)('1' + random.Next(9)));

        for (int i = 1; i < digits; i++)
            sb.Append((char)('0' + random.Next(10)));

        return BigInteger.Parse(sb.ToString(), CultureInfo.InvariantCulture);
    }

    private static int SingleToBits(float value) => Unsafe.As<float, int>(ref value);

    private static float BitsToSingle(uint bits) => Unsafe.As<uint, float>(ref bits);

    /// <summary>
    /// An IEEE 754 binary format, with an exact conversion of its values to <see cref="ExactDecimal"/> that is independent of the library.
    /// </summary>
    private sealed class Format
    {
        public Format(int significandBits, int exponentBits)
        {
            SignificandBits = significandBits;
            TotalBits = significandBits + exponentBits;
            MaxExponent = (1 << (exponentBits - 1)) - 1;
            MinExponent = 1 - MaxExponent;
            InfinityBits = ((1UL << exponentBits) - 1) << (significandBits - 1);
            SignBit = 1UL << (TotalBits - 1);
        }

        public int SignificandBits { get; }

        public int TotalBits { get; }

        public int MaxExponent { get; }

        public int MinExponent { get; }

        public ulong InfinityBits { get; }

        public ulong SignBit { get; }

        /// <summary>
        /// Gets the exact value of the given non-negative bits, where the infinity bits give 2^(MaxExponent + 1), i.e. the value the next exponent would start at.
        /// </summary>
        public ExactDecimal ToExact(ulong bits)
        {
            ulong fractionMask = (1UL << (SignificandBits - 1)) - 1;
            int exponentField = (int)(bits >> (SignificandBits - 1));
            ulong significand = bits & fractionMask;
            int exponent;

            if (exponentField is 0)
            {
                exponent = MinExponent - (SignificandBits - 1);
            }
            else
            {
                significand |= fractionMask + 1;
                exponent = exponentField + MinExponent - 1 - (SignificandBits - 1);
            }

            return new ExactDecimal(significand, 0) * Pow2(exponent);
        }

        public ulong Convert(BigDecimal value)
        {
            if (SignificandBits is 53)
                return (ulong)BitConverter.DoubleToInt64Bits((double)value);

            if (SignificandBits is 24)
                return (uint)SingleToBits((float)value);
#if NET
            return BitConverter.HalfToUInt16Bits(Half.CreateChecked(value));
#else
            throw new NotSupportedException();
#endif
        }
    }
}
