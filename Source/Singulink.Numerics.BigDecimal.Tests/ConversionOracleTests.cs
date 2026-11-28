using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests conversions into <see cref="BigDecimal"/> from floating-point (against the exact value from the IEEE bits), <see cref="decimal"/> and integer
/// types, and conversions out to integer types and <see cref="decimal"/> against exact <see cref="BigInteger"/> results.
/// </summary>
[PrefixTestClass]
public class ConversionOracleTests
{
    private const int ExtremeValuesTimeout = 5000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void FromDoubleMatchesExactValue()
    {
        var failures = new Oracle.Failures();

        foreach (double d in GetDoubles())
        {
            string context = d.ToString("R", Invariant);
            var exact = Oracle.ExactDouble(d);
            var truncate = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, 15, RoundingMode.MidpointToEven);
            var roundtrip = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, 17, RoundingMode.MidpointToEven);

            CheckValue(failures, exact, BigDecimal.FromDouble(d, FloatConversion.Exact), context + " Exact");
            CheckValue(failures, truncate, BigDecimal.FromDouble(d, FloatConversion.Truncate), context + " Truncate");
            CheckValue(failures, truncate, BigDecimal.FromDouble(d), context + " default");
            CheckValue(failures, truncate, (BigDecimal)d, context + " explicit");
            CheckValue(failures, roundtrip, BigDecimal.FromDouble(d, FloatConversion.Roundtrip), context + " Roundtrip");
            CheckValue(failures, Oracle.ParseScientific(d.ToString("G", Invariant)), BigDecimal.FromDouble(d, FloatConversion.ParseString), context + " ParseString");

#if NET
            // The BCL parser is correctly rounded on .NET Core 3.0+, so 17 correctly rounded digits must parse back to the same double.
            double parsed = double.Parse(BigDecimal.FromDouble(d, FloatConversion.Roundtrip).ToString("R", Invariant), NumberStyles.Float, Invariant);
            failures.Check(BitConverter.DoubleToInt64Bits(parsed) == BitConverter.DoubleToInt64Bits(d == 0 ? 0 : d), () => context + " Roundtrip does not round trip");
#endif
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void FromSingleMatchesExactValue()
    {
        var failures = new Oracle.Failures();

        foreach (float f in GetSingles())
        {
            string context = f.ToString("R", Invariant) + "f";
            var exact = Oracle.ExactDouble(f);
            var truncate = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, 7, RoundingMode.MidpointToEven);
            var roundtrip = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, 9, RoundingMode.MidpointToEven);

            CheckValue(failures, exact, BigDecimal.FromSingle(f, FloatConversion.Exact), context + " Exact");
            CheckValue(failures, truncate, BigDecimal.FromSingle(f, FloatConversion.Truncate), context + " Truncate");
            CheckValue(failures, truncate, BigDecimal.FromSingle(f), context + " default");
            CheckValue(failures, truncate, (BigDecimal)f, context + " explicit");
            CheckValue(failures, roundtrip, BigDecimal.FromSingle(f, FloatConversion.Roundtrip), context + " Roundtrip");
            CheckValue(failures, Oracle.ParseScientific(f.ToString("G", Invariant)), BigDecimal.FromSingle(f, FloatConversion.ParseString), context + " ParseString");

#if NET
            float parsed = float.Parse(BigDecimal.FromSingle(f, FloatConversion.Roundtrip).ToString("R", Invariant), NumberStyles.Float, Invariant);
            failures.Check(BitConverter.SingleToInt32Bits(parsed) == BitConverter.SingleToInt32Bits(f == 0 ? 0 : f), () => context + " Roundtrip does not round trip");
#endif
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void TruncateKeepsSignificantDigitsWithoutJunk()
    {
        // These are the results of the floating-point to decimal conversions on .NET Framework and .NET 8, which the Truncate mode is documented to match.
        // .NET 11 changed those conversions to keep more digits (i.e. (decimal)0.1 is 0.1000000000000000055511151231 there), so they are not used here.
        (double Value, string Expected)[] doubles = [
            (0.1, "0.1"),
            (0.2, "0.2"),
            (0.3, "0.3"),
            (1.0 / 3, "0.333333333333333"),
            (2.0 / 3, "0.666666666666667"),
            (0.7, "0.7"),
            (1.1, "1.1"),
            (123.456, "123.456"),
            (-987.654321, "-987.654321"),
            (1e-5, "0.00001"),
            (3.14159265358979, "3.14159265358979"),
            (1e15, "1000000000000000"),
            (123456789012345, "123456789012345"),
            (0.000123456789, "0.000123456789"),
            (1e20, "100000000000000000000"),
            (-2.5e-10, "-0.00000000025"),
        ];

        foreach (var (value, expected) in doubles)
            Assert.AreEqual(expected, ((BigDecimal)value).ToString(null, Invariant), value.ToString("R", Invariant));

        (float Value, string Expected)[] singles = [
            (0.1f, "0.1"),
            (0.2f, "0.2"),
            (0.3f, "0.3"),
            (1.0f / 3, "0.3333333"),
            (123.456f, "123.456"),
            (-987.6543f, "-987.6543"),
            (1e-5f, "0.00001"),
            (3.141593f, "3.141593"),
            (1234567f, "1234567"),
        ];

        foreach (var (value, expected) in singles)
            Assert.AreEqual(expected, ((BigDecimal)value).ToString(null, Invariant), value.ToString("R", Invariant));
    }

    [TestMethod]
    public void NaNAndInfinityThrow()
    {
        // Thrown as ArgumentOutOfRangeException; whether that should be OverflowException (like decimal and the generic math conversions) is a judgment call
        // noted in the audit report, so only the ArgumentException base type is asserted here.
        FloatConversion[] modes = [FloatConversion.Exact, FloatConversion.Truncate, FloatConversion.Roundtrip, FloatConversion.ParseString];

        foreach (double d in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentException>(() => (BigDecimal)d);
            Assert.Throws<ArgumentException>(() => (BigDecimal)(float)d);

            foreach (var mode in modes)
            {
                Assert.Throws<ArgumentException>(() => BigDecimal.FromDouble(d, mode), mode.ToString());
                Assert.Throws<ArgumentException>(() => BigDecimal.FromSingle((float)d, mode), mode.ToString());
            }
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.FromDouble(1, (FloatConversion)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.FromDouble(1, (FloatConversion)modes.Length));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.FromSingle(1, (FloatConversion)modes.Length));
    }

#if NET
    [TestMethod]
    public void FromEveryHalfValue()
    {
        var failures = new Oracle.Failures();

        for (int bits = 0; bits <= ushort.MaxValue; bits++)
        {
            var h = BitConverter.UInt16BitsToHalf((ushort)bits);

            if (Half.IsNaN(h) || Half.IsInfinity(h))
                continue;

            var exact = Oracle.ExactDouble((double)h);
            var expected = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, 3, RoundingMode.MidpointToEven);
            string context = $"Half 0x{bits:X4} ({(double)h:R})";

            CheckValue(failures, expected, BigDecimal.CreateChecked(h), context + " checked");
            CheckValue(failures, expected, BigDecimal.CreateSaturating(h), context + " saturating");
            CheckValue(failures, expected, BigDecimal.CreateTruncating(h), context + " truncating");
        }

        failures.AssertNone();
    }

    [TestMethod]
    public void FromNFloat()
    {
        int digits = System.Runtime.InteropServices.NFloat.Size is sizeof(double) ? 15 : 7;
        int cases = 0;

        foreach (double d in GetDoubles())
        {
            var n = (System.Runtime.InteropServices.NFloat)d;
            var exact = Oracle.ExactDouble((double)n);
            var expected = Oracle.RoundToPrecision(exact.Mantissa, exact.Exponent, digits, RoundingMode.MidpointToEven);
            Oracle.AssertValue(expected.Mantissa, expected.Exponent, BigDecimal.CreateChecked(n), d.ToString("R", Invariant));
            cases++;
        }

        Assert.IsTrue(cases > 1000, $"only {cases} values were checked");
    }
#endif

    [TestMethod]
    public void FromDecimal()
    {
        var random = new Random(30);
        var values = new List<decimal> {
            decimal.MaxValue,
            decimal.MinValue,
            decimal.One,
            decimal.MinusOne,
            decimal.Zero,
            0.0000000000000000000000000001m,
            -0.0000000000000000000000000001m,
            1.0000000000000000000000000000m,
            7.9228162514264337593543950335m,
            new decimal(0, 0, 0, true, 0),
            new decimal(0, 0, 0, true, 28),
            new decimal(0, 0, 0, false, 13),
            new decimal(1000, 0, 0, false, 3),
            new decimal(-1, -1, -1, false, 28),
            new decimal(-1, -1, -1, true, 0),
        };

        for (int i = 0; i < 6000; i++)
        {
            int lo = random.Next(4) is 0 ? 0 : random.Next(int.MinValue, int.MaxValue);
            int mid = random.Next(3) is 0 ? 0 : random.Next(int.MinValue, int.MaxValue);
            int hi = random.Next(3) is 0 ? 0 : random.Next(int.MinValue, int.MaxValue);
            values.Add(new decimal(lo, mid, hi, random.Next(2) is 0, (byte)random.Next(29)));
        }

        int cases = 0;

        foreach (decimal d in values)
        {
            cases++;
            int[] bits = decimal.GetBits(d);
            var mantissa = (new BigInteger((uint)bits[2]) << 64) | (new BigInteger((uint)bits[1]) << 32) | (uint)bits[0];
            int scale = (bits[3] >> 16) & 0xFF;

            if (bits[3] < 0)
                mantissa = -mantissa;

            string context = $"{d} (scale {scale})";
            Oracle.AssertValue(mantissa, -scale, d, context);

            // Independently through the decimal's own string output.
            var parsed = Oracle.ParseScientific(d.ToString(Invariant));
            Oracle.AssertValue(parsed.Mantissa, parsed.Exponent, d, context);

            // Back to decimal is exact (the value is the same, the scale is normalized).
            Assert.AreEqual(d, (decimal)(BigDecimal)d, context);
        }

        Assert.AreEqual(6015, cases);
    }

    [TestMethod]
    public void FromIntegerTypes()
    {
        var random = new Random(31);
        int cases = 0;

        for (int i = 0; i < 1000; i++)
        {
            cases++;
            long l = random.Next(5) switch {
                0 => long.MinValue,
                1 => long.MaxValue,
                2 => (long)Math.Pow(10, random.Next(0, 19)) * (random.Next(2) is 0 ? 1 : -1),
                _ => ((long)random.Next() << 32) ^ random.Next() ^ ((long)random.Next(2) << 63),
            };

            ulong ul = unchecked((ulong)l);

            Oracle.AssertValue(l, 0, l, "long " + l);
            Oracle.AssertValue(ul, 0, ul, "ulong " + ul);
            Oracle.AssertValue(unchecked((int)l), 0, unchecked((int)l), "int");
            Oracle.AssertValue(unchecked((uint)l), 0, unchecked((uint)l), "uint");
            Oracle.AssertValue(unchecked((short)l), 0, unchecked((short)l), "short");
            Oracle.AssertValue(unchecked((ushort)l), 0, unchecked((ushort)l), "ushort");
            Oracle.AssertValue(unchecked((sbyte)l), 0, unchecked((sbyte)l), "sbyte");
            Oracle.AssertValue(unchecked((byte)l), 0, unchecked((byte)l), "byte");
            Oracle.AssertValue(unchecked((char)l), 0, unchecked((char)l), "char");

            var big = (new BigInteger(l) * ul) + l;
            Oracle.AssertValue(big, 0, big, "BigInteger " + big);
        }

        foreach (long value in new long[] { 0, 1, -1, 10, 100, -1000, 1000000000000000000, int.MinValue, int.MaxValue, uint.MaxValue })
            Oracle.AssertValue(value, 0, value, value.ToString(Invariant));

        Assert.AreEqual(1000, cases);
    }

#if NET
    [TestMethod]
    public void FromInt128AndUInt128()
    {
        // Boundaries, powers of ten and random bit patterns. The expected values come from the BCL conversions to BigInteger.
        var random = new Random(34);
        var bytes = new byte[16];
        var values = new List<UInt128> {
            UInt128.MinValue,
            UInt128.One,
            UInt128.MaxValue,
            UInt128.MaxValue - 1,
            (UInt128)Int128.MaxValue,
            (UInt128)Int128.MaxValue + 1,
            (UInt128)ulong.MaxValue,
            (UInt128)ulong.MaxValue + 1,
        };

        for (int i = 0; i < 39; i++)
            values.Add(UInt128.Parse("1" + new string('0', i), Invariant));

        for (int i = 0; i < 500; i++)
        {
            random.NextBytes(bytes);
            var value = new UInt128(BitConverter.ToUInt64(bytes, 0), BitConverter.ToUInt64(bytes, 8));

            // Random magnitudes, not just values near 2^128.
            values.Add(value >> random.Next(128));
        }

        foreach (var u in values)
        {
            var i = unchecked((Int128)u);

            foreach (var (expected, actual, name) in new[] {
                ((BigInteger)u, BigDecimal.CreateChecked(u), "UInt128 checked"),
                ((BigInteger)u, BigDecimal.CreateSaturating(u), "UInt128 saturating"),
                ((BigInteger)u, BigDecimal.CreateTruncating(u), "UInt128 truncating"),
                ((BigInteger)i, BigDecimal.CreateChecked(i), "Int128 checked"),
                ((BigInteger)i, BigDecimal.CreateSaturating(i), "Int128 saturating"),
                ((BigInteger)i, BigDecimal.CreateTruncating(i), "Int128 truncating"),
            })
            {
                Oracle.AssertValue(expected, 0, actual, $"{name} {expected}");
            }
        }

        Assert.AreEqual(8 + 39 + 500, values.Count);
    }

    [TestMethod]
    public void ToInt128AndUInt128()
    {
        // Values just inside and outside the boundaries (with fractions in both directions), random values of up to 45 digits that cover both types'
        // ranges and beyond, and random integers near the boundaries.
        var generator = new Oracle.ValueGenerator(35);
        var values = new List<BigDecimal>();
        BigInteger int128Min = (BigInteger)Int128.MinValue;
        BigInteger int128Max = (BigInteger)Int128.MaxValue;
        BigInteger uint128Max = (BigInteger)UInt128.MaxValue;

        foreach (var bound in new[] { int128Min, int128Max, uint128Max, BigInteger.Zero, (BigInteger)ulong.MaxValue + 1, -(BigInteger)ulong.MaxValue - 1 })
        {
            foreach (string offset in new[] { "0", "1", "-1", "2", "-2", "0.5", "-0.5", "0.999999999999999999999999999999", "-0.999999999999999999999999999999", "1E-50", "-1E-50" })
                values.Add((bound + ExactDecimal.Parse(offset)).ToBigDecimal());
        }

        for (int i = 0; i < 1500; i++)
        {
            values.Add(generator.Next(45, 10));

            var nearBound = (i % 3) switch { 0 => int128Min, 1 => int128Max, _ => uint128Max };
            values.Add(new BigDecimal(nearBound + generator.NextMantissa(20), 0));
        }

        foreach (var value in values)
        {
            var (m, e) = Oracle.Decompose(value);
            var truncated = e >= 0 ? m * Oracle.Pow10(e) : BigInteger.Divide(m, Oracle.Pow10(-e));
            string context = value.ToString("R", Invariant);

            CheckInteger(truncated, int128Min, int128Max, () => Int128.CreateChecked(value), context);
            CheckInteger(truncated, BigInteger.Zero, uint128Max, () => UInt128.CreateChecked(value), context);

            // Saturating and truncating conversions clamp to the range of the target type (like the BCL conversions from decimal and double).
            var clampedInt128 = BigInteger.Min(BigInteger.Max(truncated, int128Min), int128Max);
            var clampedUInt128 = BigInteger.Min(BigInteger.Max(truncated, BigInteger.Zero), uint128Max);

            Assert.AreEqual(clampedInt128, (BigInteger)Int128.CreateSaturating(value), "saturating Int128 " + context);
            Assert.AreEqual(clampedInt128, (BigInteger)Int128.CreateTruncating(value), "truncating Int128 " + context);
            Assert.AreEqual(clampedUInt128, (BigInteger)UInt128.CreateSaturating(value), "saturating UInt128 " + context);
            Assert.AreEqual(clampedUInt128, (BigInteger)UInt128.CreateTruncating(value), "truncating UInt128 " + context);
        }

        Assert.AreEqual((6 * 11) + 3000, values.Count);

        // The BCL clamps the same way when converting from decimal.
        Assert.AreEqual(UInt128.MinValue, UInt128.CreateTruncating(-1.5m));
        Assert.AreEqual(UInt128.MinValue, UInt128.CreateSaturating(-1.5m));
        Assert.AreEqual(Int128.MaxValue, Int128.CreateTruncating(1E+40));
    }
#endif

    [TestMethod]
    public void ToIntegerTypes()
    {
        var generator = new Oracle.ValueGenerator(32);
        var values = new List<BigDecimal>();

        // Boundaries of each type with fractions just inside and outside.
        foreach (var bound in new BigInteger[] { byte.MaxValue, sbyte.MinValue, sbyte.MaxValue, short.MinValue, short.MaxValue, ushort.MaxValue, int.MinValue, int.MaxValue, uint.MaxValue, long.MinValue, long.MaxValue, ulong.MaxValue, 0 })
        {
            foreach (var offset in new[] { "0", "1", "-1", "0.5", "-0.5", "0.999999999999999999999999999999", "-0.999999999999999999999999999999", "1E-50", "-1E-50" })
                values.Add((bound + ExactDecimal.Parse(offset)).ToBigDecimal());
        }

        for (int i = 0; i < 2000; i++)
            values.Add(generator.Next(25, 25));

        foreach (var value in values)
        {
            var (m, e) = Oracle.Decompose(value);
            var truncated = e >= 0 ? m * Oracle.Pow10(e) : BigInteger.Divide(m, Oracle.Pow10(-e));
            string context = value.ToString("R", Invariant);

            Assert.AreEqual(truncated, (BigInteger)value, context);
            CheckInteger(truncated, byte.MinValue, byte.MaxValue, () => (byte)value, context);
            CheckInteger(truncated, sbyte.MinValue, sbyte.MaxValue, () => (sbyte)value, context);
            CheckInteger(truncated, short.MinValue, short.MaxValue, () => (short)value, context);
            CheckInteger(truncated, ushort.MinValue, ushort.MaxValue, () => (ushort)value, context);
            CheckInteger(truncated, int.MinValue, int.MaxValue, () => (int)value, context);
            CheckInteger(truncated, uint.MinValue, uint.MaxValue, () => (uint)value, context);
            CheckInteger(truncated, long.MinValue, long.MaxValue, () => (long)value, context);
            CheckInteger(truncated, ulong.MinValue, ulong.MaxValue, () => (ulong)value, context);
        }

        Assert.AreEqual((13 * 9) + 2000, values.Count);
    }

    [TestMethod]
    public void ToDecimalMatchesOracle()
    {
        var generator = new Oracle.ValueGenerator(33);
        var failures = new Oracle.Failures();
        var max = (BigInteger.One << 96) - 1;
        var values = new List<BigDecimal> {
            new(max, 0),
            new(-max, 0),
            (max + ExactDecimal.Parse("0.4999999999")).ToBigDecimal(),
            (max + ExactDecimal.Parse("0.5")).ToBigDecimal(),
            (-max - ExactDecimal.Parse("0.5")).ToBigDecimal(),
            new(max + 1, 0),
            Value("1E-28"),
            Value("5E-29"),
            Value("15E-29"),
            Value("-25E-29"),
            Value("5.00000000000000000000001E-29"),
            Value("1E-29"),
            Value("0.12345678901234567890123456785"),
            Value("0.12345678901234567890123456775"),
            Value("1.00000000000000000000000000005"),
            Value("1.000000000000000000000000000050000000000000000001"),
            Value("7.92281625142643375935439503355"),
            Value("7.92281625142643375935439503365"),
            Value("79228162514264337593543950334.5"),
            Value("79228162514264337593543950333.5"),
        };

        static BigDecimal Value(string s) => ExactDecimal.Parse(s).ToBigDecimal();

        for (int i = 0; i < 12000; i++)
        {
            // Around the decimal range: up to 40 digits (or 70 for long tails) with exponents from -45 to 10.
            var mantissa = generator.NextMantissa(i % 4 is 0 ? 70 : 40);
            values.Add(new BigDecimal(mantissa, generator.Random.Next(-45, 11)));
        }

        foreach (var value in values)
        {
            var (m, e) = Oracle.Decompose(value);
            var expected = DecimalOracle.Convert(m, e);
            string context = Oracle.ToRoundTripString(m, e);

            try
            {
                decimal actual = (decimal)value;

                // The bits are compared, so the scale and the sign of zero have to match as well as the value.
                if (expected is not { } expectedValue)
                    failures.Add($"{context}: expected OverflowException, actual {DecimalOracle.Describe(actual)}");
                else
                    failures.Check(DecimalOracle.BitsEqual(expectedValue, actual), () => $"{context}: expected {DecimalOracle.Describe(expectedValue)}, actual {DecimalOracle.Describe(actual)}");
            }
            catch (OverflowException)
            {
                failures.Check(expected is null, () => $"{context}: expected {expected}, actual OverflowException");
            }
        }

        failures.AssertNone(12020);
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ToDecimalWithExtremeExponents()
    {
        Assert.AreEqual(0m, (decimal)new BigDecimal(7, -1000000000));
        Assert.AreEqual(0m, (decimal)new BigDecimal(-7, int.MinValue));
        Assert.ThrowsExactly<OverflowException>(() => (decimal)new BigDecimal(7, 1000000000));
        Assert.ThrowsExactly<OverflowException>(() => (decimal)new BigDecimal(-7, int.MaxValue));
    }

    private static void CheckInteger<T>(BigInteger truncated, BigInteger min, BigInteger max, Func<T> convert, string context)
        where T : struct
    {
        if (truncated >= min && truncated <= max)
            Assert.AreEqual(truncated.ToString(Invariant), Convert.ToString(convert(), Invariant), $"({typeof(T).Name}){context}");
        else
            Assert.ThrowsExactly<OverflowException>(() => convert(), $"({typeof(T).Name}){context}");
    }

    private static void CheckValue(Oracle.Failures failures, (BigInteger Mantissa, int Exponent) expected, BigDecimal actual, string context)
    {
        var (m, e) = Oracle.Normalize(expected.Mantissa, expected.Exponent);
        var (am, ae) = Oracle.Decompose(actual);
        failures.Check(m == am && e == ae && actual.Precision == Oracle.DigitCount(m) && actual.Equals(new BigDecimal(m, e)) && actual.GetHashCode() == new BigDecimal(m, e).GetHashCode(), () => $"{context}: expected {Oracle.ToRoundTripString(m, e)}, actual {actual.ToString("R", Invariant)} (precision {actual.Precision})");
    }

    private static IEnumerable<double> GetDoubles()
    {
        double[] special = [
            0.0,
            -0.0,
            double.Epsilon,
            -double.Epsilon,
            double.MaxValue,
            double.MinValue,
            2.2250738585072014E-308,
            2.2250738585072009E-308,
            1,
            -1,
            0.1,
            0.2,
            0.3,
            1.0 / 3,
            2.0 / 3,
            100,
            1e15,
            1e16,
            1e17,
            1e22,
            1e23,
            9007199254740992,
            9007199254740993,
            1000000000000005,
            1000000000000015,
            10000000000000005,
            123456789012345678,
            5e-324,
            1.7976931348623157E+308,
            4.9406564584124654E-324,
            0.5,
            0.25,
            0.125,
            1.5,
            2.5,
            1e-5,
            1e-300,
            1e300,
        ];

        foreach (double d in special)
            yield return d;

        for (int k = -1074; k <= 1023; k += 7)
            yield return Math.Pow(2, k);

        var random = new Random(34);
        var bytes = new byte[8];

        for (int i = 0; i < 1500; i++)
        {
            random.NextBytes(bytes);
            double d = BitConverter.ToDouble(bytes, 0);

            if (double.IsNaN(d) || double.IsInfinity(d))
                continue;

            yield return d;

            // Values of moderate magnitude are more interesting for the rounding of the shorter modes.
            yield return (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-20, 21));
        }
    }

    private static IEnumerable<float> GetSingles()
    {
        float[] special = [0f, -0f, float.Epsilon, -float.Epsilon, float.MaxValue, float.MinValue, 1.17549435E-38f, 1, 0.1f, 0.3f, 16777216f, 16777217f, 1000005f, 1e10f, 3.4e38f];

        foreach (float f in special)
            yield return f;

        var random = new Random(35);
        var bytes = new byte[4];

        for (int i = 0; i < 3000; i++)
        {
            random.NextBytes(bytes);
            float f = BitConverter.ToSingle(bytes, 0);

            if (float.IsNaN(f) || float.IsInfinity(f))
                continue;

            yield return f;
            yield return (float)((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-10, 11)));
        }
    }
}
