using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that the conversion to <see cref="decimal"/> rounds as specified by <see cref="DecimalOracle"/> on every runtime: half to even at the largest scale
/// (at most 28) at which the rounded coefficient fits in 96 bits, like the runtime's <see cref="decimal.Parse(string, NumberStyles, IFormatProvider)"/>. That
/// is the nearest decimal value except in a narrow band just below a carry to 2^96 (see <see cref="DecimalOracle"/>), which is tested explicitly. The
/// conversion used to depend on decimal.Parse for all values, which rounds some values just above a midpoint down on .NET Framework (i.e.
/// 5.00000000000000000000001E-29 became 0 instead of 1E-28, and digit strings longer than 50 digits lose their tail).
/// </summary>
[PrefixTestClass]
public class DecimalConversionRoundingTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    [DataRow("5.00000000000000000000001E-29", "0.0000000000000000000000000001")]
    [DataRow("-5.00000000000000000000001E-29", "-0.0000000000000000000000000001")]
    [DataRow("5000000000000000000000000000000001E-62", "0.0000000000000000000000000001")]
    [DataRow("5E-29", "0")]
    [DataRow("4.99999999999999999999999E-29", "0")]
    [DataRow("15E-29", "0.0000000000000000000000000002")]
    [DataRow("25E-29", "0.0000000000000000000000000002")]
    [DataRow("2.50000000000000000000000001E-28", "0.0000000000000000000000000003")]
    [DataRow("1.00000000000000000000000000005", "1")]
    [DataRow("1.000000000000000000000000000050000000000000000001", "1.0000000000000000000000000001")]
    [DataRow("1.0000000000000000000000000000500000000000000000000000000000001", "1.0000000000000000000000000001")]
    [DataRow("0.12345678901234567890123456785", "0.1234567890123456789012345678")]
    [DataRow("0.123456789012345678901234567850000000000000001", "0.1234567890123456789012345679")]
    [DataRow("7.92281625142643375935439503345", "7.9228162514264337593543950334")]
    [DataRow("7.92281625142643375935439503354", "7.9228162514264337593543950335")]
    [DataRow("79228162514264337593543950334.5", "79228162514264337593543950334")]
    [DataRow("79228162514264337593543950334.50000000000001", "79228162514264337593543950335")]
    [DataRow("79228162514264337593543950335.4999999999999", "79228162514264337593543950335")]
    [DataRow("9.99999999999999999999999999995", "10")]

    // More than 50 digits with an exponent of at least -28, so no rounding is needed to get within the decimal scale range, but the digits beyond the
    // 50th decide the rounding. .NET Framework's decimal.Parse ignores them.
    [DataRow("61124774337342148389288998254500000000000000000000001E-26", "611247743373421483892889982.55")]
    [DataRow("-61124774337342148389288998254500000000000000000000001E-26", "-611247743373421483892889982.55")]
    [DataRow("61124774337342148389288998254499999999999999999999999E-26", "611247743373421483892889982.54")]
    [DataRow("6112477433734214838928899825450000000000000000000000E-25", "611247743373421483892889982.54")]
    [DataRow("6112477433734214838928899825350000000000000000000000E-25", "611247743373421483892889982.54")]
    [DataRow("61124774337342148389288998253500000000000000000000001E-26", "611247743373421483892889982.54")]
    [DataRow("1234567890123456789012345678.4500000000000000000000001", "1234567890123456789012345678.5")]
    [DataRow("-1234567890123456789012345678.4500000000000000000000001", "-1234567890123456789012345678.5")]
    [DataRow("1234567890123456789012345678.4499999999999999999999999", "1234567890123456789012345678.4")]
    [DataRow("12345678901234567890123.4567825000000000000000000001", "12345678901234567890123.456783")]
    [DataRow("-12345678901234567890123.4567835000000000000000000001", "-12345678901234567890123.456784")]

    // Near the band but outside it: there is no scale 29 for the first one, and the second one is just below 2^96 - 1/2 at scale 28.
    [DataRow("0.792281625142643375935439503355", "0.7922816251426433759354395034")]
    [DataRow("7.922816251426433759354395033549999", "7.9228162514264337593543950335")]
    public void RoundsToNearest(string value, string expected)
    {
        var bigDecimal = Value(value);
        var expectedDecimal = decimal.Parse(expected, NumberStyles.Float, Invariant);
        var (m, e) = Oracle.Decompose(bigDecimal);

        Assert.AreEqual(expectedDecimal, (decimal)bigDecimal, value);
        Assert.AreEqual(expectedDecimal, DecimalOracle.Convert(m, e), value);
        Assert.IsFalse(DecimalOracle.IsInBand(m, e), value);
        CollectionAssert.Contains(DecimalOracle.GetNearest(m, e), ToExact(expectedDecimal), value);

#if NET
        Assert.AreEqual(expectedDecimal, decimal.CreateChecked(bigDecimal), value);
        Assert.AreEqual(expectedDecimal, decimal.CreateSaturating(bigDecimal), value);
        Assert.AreEqual(expectedDecimal, decimal.CreateTruncating(bigDecimal), value);
#endif
    }

    /// <summary>
    /// Values in the band where |value| * 10^s is in [2^96 - 1/2, 2^96 + 3/2) for some scale s: the conversion gives 7922816251426433759354395034 at scale s -
    /// 1 (like decimal.Parse on every runtime), although the nearest decimal is (2^96 - 1) * 10^-s.
    /// </summary>
    [TestMethod]
    [DataRow("7.92281625142643375935439503355", "7.922816251426433759354395034", "7.9228162514264337593543950335")]
    [DataRow("-7.92281625142643375935439503355", "-7.922816251426433759354395034", "-7.9228162514264337593543950335")]
    [DataRow("7.92281625142643375935439503356", "7.922816251426433759354395034", "7.9228162514264337593543950335")]
    [DataRow("7.9228162514264337593543950336", "7.922816251426433759354395034", "7.9228162514264337593543950335")]
    [DataRow("7.92281625142643375935439503374999", "7.922816251426433759354395034", "7.9228162514264337593543950335")]
    [DataRow("792281625142643375935439503.355", "792281625142643375935439503.4", "792281625142643375935439503.35")]
    [DataRow("-79228162514264337593543950.3355", "-79228162514264337593543950.34", "-79228162514264337593543950.335")]
    [DataRow("7922816251426433759354395033.55", "7922816251426433759354395034", "7922816251426433759354395033.5")]
    [DataRow("7922816251426433759354395033.6", "7922816251426433759354395034", "7922816251426433759354395033.5")]
    [DataRow("7922816251426433759354395033.649999999999999999999999999999", "7922816251426433759354395034", "7922816251426433759354395033.5")]
    public void NotNearestInTheBandBelowACarry(string value, string expected, string nearest)
    {
        var bigDecimal = Value(value);
        var (m, e) = Oracle.Decompose(bigDecimal);
        var expectedDecimal = decimal.Parse(expected, NumberStyles.Float, Invariant);
        var nearestValue = ExactDecimal.Parse(nearest);

        Assert.IsTrue(DecimalOracle.IsInBand(m, e), value);
        DecimalOracle.AssertSameBits(expectedDecimal, (decimal)bigDecimal, value);
        DecimalOracle.AssertSameBits(expectedDecimal, DecimalOracle.Convert(m, e)!.Value, value);

        var nearestValues = DecimalOracle.GetNearest(m, e);
        Assert.AreEqual(1, nearestValues.Count, value);
        Assert.AreEqual(nearestValue, nearestValues[0], value);
        Assert.IsTrue(ExactDecimal.Abs(nearestValue - ExactDecimal.Of(bigDecimal)) < ExactDecimal.Abs(ToExact(expectedDecimal) - ExactDecimal.Of(bigDecimal)), value);

#if NET
        // The runtime's parser gives the same result.
        Assert.AreEqual(expectedDecimal, decimal.Parse(value, NumberStyles.Float, Invariant), value);
#endif
    }

    [TestMethod]
    [DataRow("79228162514264337593543950335.5")]
    [DataRow("-79228162514264337593543950335.5")]
    [DataRow("79228162514264337593543950336")]
    [DataRow("1E+29")]
    [DataRow("123456789012345678901234567890123E-3")]
    public void Overflows(string value)
    {
        var bigDecimal = Value(value);
        var (m, e) = Oracle.Decompose(bigDecimal);

        Assert.IsNull(DecimalOracle.Convert(m, e), value);
        Assert.ThrowsExactly<OverflowException>(() => (decimal)bigDecimal, value);
    }

    [TestMethod]
    public void OutputForm()
    {
        // Negative values that round to zero give positive zero (3.6.0 gave negative zero with scale 28, like decimal.Parse of the digits does).
        foreach (string value in new[] { "-4E-29", "-5E-29", "-1E-1000", "-0.00000000000000000000000000004999" })
            AssertBits(value, 0, 0, 0, 0);

        // Results have no trailing zeros (3.6.0 gave 0.0000000000000000000001000000, coefficient 1000000 at scale 28).
        AssertBits("999999999E-31", 1, 0, 0, 22 << 16);
        AssertBits("-999999999E-31", 1, 0, 0, (22 << 16) | int.MinValue);
        AssertBits("1.99999999999999999999999999999", 2, 0, 0, 0);
        AssertBits("0.12999999999999999999999999999999", 13, 0, 0, 2 << 16);

        // Integers keep their trailing zeros in the coefficient (scale 0) and exactly representable values keep their digits.
        AssertBits("1E+20", 0x63100000, 0x6BC75E2D, 0x5, 0);
        AssertBits("-12.5", 125, 0, 0, (1 << 16) | int.MinValue);

        static void AssertBits(string value, int lo, int mid, int hi, int flags)
        {
            int[] bits = decimal.GetBits((decimal)Value(value));
            CollectionAssert.AreEqual(new[] { lo, mid, hi, flags }, bits, $"{value}: {string.Join(", ", bits)}");
        }
    }

    [TestMethod]
    public void NearMidpointsMatchOracle()
    {
        var random = new Random(40);
        var checker = new Checker();

        for (int i = 0; i < 4000; i++)
        {
            // A mantissa of up to 29 digits at a scale of 0 to 28 (as long as it fits in 96 bits), followed by a midpoint digit and an optional nonzero tail.
            int digits = random.Next(1, 30);
            var mantissa = RandomDigits(random, digits);
            int scale = random.Next(0, 29);

            if (mantissa > DecimalOracle.MaxCoefficient)
                mantissa /= 10;

            var extended = (mantissa * 10) + random.Next(4, 7);
            int tailDigits = random.Next(3) is 0 ? 0 : random.Next(1, 25);
            var tail = tailDigits is 0 ? BigInteger.Zero : RandomDigits(random, tailDigits);
            var full = (extended * BigInteger.Pow(10, tailDigits)) + (random.Next(2) is 0 ? tail : -tail);

            checker.Check(random.Next(2) is 0 ? -full : full, -scale - 1 - tailDigits);
        }

        checker.AssertNone(4000);
    }

    /// <summary>
    /// Values with an exponent of at least -28 (which the conversion used to pass to decimal.Parse without rounding them first) and more than 50 digits, just
    /// above, exactly at and just below a midpoint at the last retained digit, with integer parts of 23 to 29 digits and both signs. .NET Framework's
    /// decimal.Parse drops the digits after the 50th, which turns the values just above a midpoint into ties.
    /// </summary>
    [TestMethod]
    public void LongMantissasNearMidpointsWithinTheScaleRange()
    {
        var random = new Random(41);
        var checker = new Checker();
        int aboveMidpoint = 0;

        for (int i = 0; i < 3000; i++)
        {
            // A retained coefficient of 29 digits (or 28 when the 29 digit coefficient does not fit), so that the scale is 29 - integerDigits (or one less).
            int integerDigits = random.Next(23, 30);
            int scale = 29 - integerDigits;
            var coefficient = RandomDigits(random, 29);

            if (coefficient > DecimalOracle.MaxCoefficient)
            {
                coefficient /= 10;
                scale--;
            }

            if (scale < 0)
                continue;

            // The midpoint digit is followed by zeros up to at least the 51st digit, and the value stays within 28 fractional digits.
            int maxZeros = 28 - scale - 1;
            int totalDigits = Oracle.DigitCount(coefficient) + 1 + maxZeros;

            if (totalDigits <= 50)
                continue;

            int zeros = random.Next(50 - Oracle.DigitCount(coefficient), maxZeros + 1);
            var midpoint = ((coefficient * 10) + 5) * BigInteger.Pow(10, zeros);
            int exponent = -scale - 1 - zeros;

            BigInteger mantissa;

            switch (random.Next(4))
            {
                case 0:
                    mantissa = midpoint - 1;
                    break;
                case 1:
                    mantissa = midpoint;
                    break;
                default:
                    mantissa = midpoint + (random.Next(2) is 0 ? 1 : RandomDigits(random, random.Next(1, zeros + 1)));
                    aboveMidpoint++;
                    break;
            }

            if (random.Next(2) is 0)
                mantissa = -mantissa;

            checker.Check(mantissa, exponent);
        }

        checker.AssertNone(2000);
        Assert.IsTrue(aboveMidpoint > 1000, $"only {aboveMidpoint} values above a midpoint");
    }

    /// <summary>
    /// Checks the band boundaries at every scale: 2^96 - 1/2, 2^96 + 3/2 and nearby values, scaled by 10^-s, and the same values plus or minus a tiny amount.
    /// </summary>
    [TestMethod]
    public void BandBoundariesAtEveryScale()
    {
        var checker = new Checker();
        var limit = BigInteger.One << 96;
        int inBand = 0;

        for (int scale = 0; scale <= 28; scale++)
        {
            // Offsets from 2^96 in units of 10^-s, in halves: -3/2, -1, -1/2, 0, 1/2, 1, 3/2, 2, 5/2, 4, 5 and 10.
            foreach (int halves in new[] { -3, -2, -1, 0, 1, 2, 3, 4, 5, 8, 10, 20 })
            {
                var twice = (limit * 2) + halves;

                foreach (int tiny in new[] { 0, 1, -1 })
                {
                    // value = (twice / 2 + tiny * 10^-40) * 10^-scale
                    var mantissa = (twice * 5 * BigInteger.Pow(10, 39)) + tiny;
                    int exponent = -scale - 40;

                    foreach (int sign in new[] { 1, -1 })
                    {
                        checker.Check(sign * mantissa, exponent);

                        if (DecimalOracle.IsInBand(mantissa, exponent))
                            inBand++;
                    }
                }
            }
        }

        checker.AssertNone(29 * 12 * 3 * 2);
        Assert.IsTrue(inBand > 29 * 4 * 2, $"only {inBand} values in the band");
    }

#if NET
    /// <summary>
    /// The runtime's decimal parser on .NET Core 3.0+ is an independent oracle for the value of the result (it keeps the trailing zeros and the sign of zero
    /// of its input, so only values are compared). It is not one on .NET Framework, which misrounds digit strings longer than 50 digits.
    /// </summary>
    [TestMethod]
    public void MatchesRuntimeParser()
    {
        var random = new Random(42);
        var cases = new List<(BigInteger Mantissa, int Exponent)>();
        var limit = BigInteger.One << 96;

        for (int i = 0; i < 6000; i++)
        {
            int scale = random.Next(0, 29);
            BigInteger mantissa;
            int exponent;

            switch (random.Next(7))
            {
                case 0:
                case 1:
                    // Concentrated on the band: (2^96 + offset) * 10^-scale with an offset in [-4, 4) and a random tail.
                    int tailDigits = random.Next(1, 30);
                    mantissa = (((limit * 2) + random.Next(-8, 9)) * 5 * BigInteger.Pow(10, tailDigits - 1)) + RandomSigned(random, random.Next(1, tailDigits + 1));
                    exponent = -scale - tailDigits;
                    break;
                case 2:
                    // Ties and near ties at every scale.
                    var coefficient = RandomDigits(random, random.Next(1, 30));
                    int zeros = random.Next(0, 40);
                    mantissa = (((coefficient * 10) + 5) * BigInteger.Pow(10, zeros)) + (random.Next(3) - 1);
                    exponent = -scale - 1 - zeros;
                    break;
                case 3:
                    // decimal.MaxValue plus or minus fractions.
                    int fractionDigits = random.Next(1, 40);
                    mantissa = (DecimalOracle.MaxCoefficient * BigInteger.Pow(10, fractionDigits)) + RandomSigned(random, random.Next(1, fractionDigits + 2));
                    exponent = -fractionDigits;
                    break;
                case 4:
                    // Tiny values around the smallest scale.
                    mantissa = RandomDigits(random, random.Next(1, 40));
                    exponent = -28 - random.Next(-3, 40) - Oracle.DigitCount(mantissa);
                    break;
                default:
                    mantissa = RandomDigits(random, random.Next(1, 70));
                    exponent = random.Next(-60, 5);
                    break;
            }

            cases.Add((random.Next(2) is 0 ? -mantissa : mantissa, exponent));
        }

        int compared = 0;

        foreach (var (mantissa, exponent) in cases)
        {
            var value = new BigDecimal(mantissa, exponent);
            var (m, e) = Oracle.Decompose(value);
            string digits = m.ToString(Invariant) + "E" + e.ToString(Invariant);
            decimal? expected;

            try
            {
                expected = decimal.Parse(digits, NumberStyles.Float, Invariant);
            }
            catch (OverflowException)
            {
                expected = null;
            }

            decimal? actual;

            try
            {
                actual = (decimal)value;
            }
            catch (OverflowException)
            {
                actual = null;
            }

            Assert.AreEqual(expected, actual, digits);
            Assert.AreEqual(expected, DecimalOracle.Convert(m, e), digits);
            compared++;
        }

        Assert.AreEqual(6000, compared);
    }
#endif

    private static BigDecimal Value(string s) => ExactDecimal.Parse(s).ToBigDecimal();

    private static ExactDecimal ToExact(decimal value)
    {
        var (m, e) = Oracle.DecomposeDecimal(value);
        return new ExactDecimal(m, e);
    }

    private static BigInteger RandomDigits(Random random, int digits)
    {
        var value = new BigInteger(random.Next(1, 10));

        for (int i = 1; i < digits; i++)
            value = (value * 10) + random.Next(10);

        return value;
    }

    private static BigInteger RandomSigned(Random random, int digits) => random.Next(2) is 0 ? RandomDigits(random, digits) : -RandomDigits(random, digits);

    /// <summary>
    /// Checks conversions against <see cref="DecimalOracle"/> (value and bits) and, by brute force over all scales, that the result is the nearest decimal
    /// value outside the band and not the nearest one inside it.
    /// </summary>
    private sealed class Checker
    {
        private readonly List<string> _failures = [];

        public int Cases { get; private set; }

        public void Check(BigInteger mantissa, int exponent)
        {
            var value = new BigDecimal(mantissa, exponent);
            var (m, e) = Oracle.Decompose(value);
            string context = Oracle.ToRoundTripString(m, e);
            var expected = DecimalOracle.Convert(m, e);
            Cases++;

            decimal? actual;

            try
            {
                actual = (decimal)value;
            }
            catch (OverflowException)
            {
                actual = null;
            }

            if (expected is null || actual is null)
            {
                if (expected != actual)
                    _failures.Add($"{context}: expected {(expected is null ? "overflow" : DecimalOracle.Describe(expected.Value))}, actual {(actual is null ? "overflow" : DecimalOracle.Describe(actual.Value))}");
            }
            else if (!DecimalOracle.BitsEqual(expected.Value, actual.Value))
            {
                _failures.Add($"{context}: expected {DecimalOracle.Describe(expected.Value)}, actual {DecimalOracle.Describe(actual.Value)}");
            }

            // The specification itself: nearest outside the band, not nearest inside it.
            var nearest = DecimalOracle.GetNearest(m, e);
            bool inBand = DecimalOracle.IsInBand(m, e);

            if (nearest.Count is 0)
            {
                if (expected is not null)
                    _failures.Add($"{context}: beyond decimal.MaxValue + 1/2 but the oracle gives {DecimalOracle.Describe(expected.Value)}");
            }
            else if (expected is null)
            {
                _failures.Add($"{context}: the oracle overflows below decimal.MaxValue + 1/2");
            }
            else if (nearest.Contains(ToExact(expected.Value)) == inBand)
            {
                _failures.Add($"{context}: {DecimalOracle.Describe(expected.Value)} is {(inBand ? string.Empty : "not ")}the nearest value, in band: {inBand}");
            }
        }

        public void AssertNone(int minCases)
        {
            if (_failures.Count > 0)
                Assert.Fail($"{_failures.Count} of {Cases} failed:{Environment.NewLine}{string.Join(Environment.NewLine, _failures.GetRange(0, Math.Min(10, _failures.Count)))}");

            Assert.IsTrue(Cases >= minCases, $"only {Cases} cases were checked");
        }
    }
}
