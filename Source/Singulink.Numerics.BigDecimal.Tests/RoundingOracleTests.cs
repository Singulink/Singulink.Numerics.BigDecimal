using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the rounding methods against exact <see cref="BigInteger"/> rounding and against <see cref="decimal"/> rounding.
/// </summary>
[PrefixTestClass]
public class RoundingOracleTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void RoundMatchesOracle()
    {
        var generator = new Oracle.ValueGenerator(20);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 2500; i++)
        {
            var (m, e) = generator.NextParts(80, 30);
            var value = new BigDecimal(m, e);
            var (nm, ne) = Oracle.Normalize(m, e);

            // Positions within the digits, left of the decimal point and beyond the available digits in both directions.
            int digitCount = Oracle.DigitCount(nm);
            int decimals = generator.Random.Next(3) switch {
                0 => -ne - generator.Random.Next(0, digitCount + 1),
                1 => generator.Random.Next(-40, 41),
                _ => -ne - digitCount - generator.Random.Next(0, 4),
            };

            foreach (var mode in Oracle.AllModes)
            {
                var expected = Oracle.Normalize(Oracle.RoundToDecimals(nm, ne, decimals, mode), -(long)decimals);
                var actual = BigDecimal.Round(value, decimals, mode);
                var (am, ae) = Oracle.Decompose(actual);
                failures.Check(am == expected.Mantissa && ae == expected.Exponent, () => $"Round({value.ToString("R", Invariant)}, {decimals}, {mode}): expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {actual.ToString("R", Invariant)}");

                // Round(value, mode) rounds to an integer.
                if (decimals is 0)
                    failures.Check(BigDecimal.Round(value, mode) == actual, () => $"Round({value}, {mode}) differs from Round({value}, 0, {mode})");

                // Idempotent, and rounding with more decimals first can only differ for midpoint modes (double rounding), never for directed modes.
                failures.Check(BigDecimal.Round(actual, decimals, mode) == actual, () => $"Round is not idempotent for {value}, {decimals}, {mode}");
            }

            failures.Check(BigDecimal.Round(value, decimals) == BigDecimal.Round(value, decimals, RoundingMode.MidpointToEven), () => $"Default mode for {value}");
        }

        failures.AssertNone(2500 * Oracle.AllModes.Length * 2);
    }

    [TestMethod]
    public void RoundingIsMonotonic()
    {
        var generator = new Oracle.ValueGenerator(21);
        int cases = 0;

        for (int i = 0; i < 1500; i++)
        {
            var a = generator.Next(30, 10);
            var b = generator.Next(30, 10);

            // The order and the bound below are decided with exact arithmetic, independently of the library's comparisons and arithmetic.
            if (ExactDecimal.Of(a) > ExactDecimal.Of(b))
                (a, b) = (b, a);

            var exactA = ExactDecimal.Of(a);
            int decimals = generator.Random.Next(-5, 10);

            foreach (var mode in Oracle.AllModes)
            {
                Assert.IsTrue(ExactDecimal.Of(BigDecimal.Round(a, decimals, mode)) <= ExactDecimal.Of(BigDecimal.Round(b, decimals, mode)), $"{a} <= {b}, {decimals}, {mode}");

                int precision = generator.Random.Next(1, 20);

                // RoundToPrecision is only monotonic for values of the same sign and order of magnitude, so just check the bound property instead.
                var rounded = ExactDecimal.Of(BigDecimal.RoundToPrecision(a, precision, mode));
                Assert.IsTrue(ExactDecimal.Abs(rounded - exactA) <= ExactDecimal.Abs(exactA) * ExactDecimal.Pow10(1 - precision), $"RoundToPrecision({a}, {precision}, {mode})");
                cases++;
            }
        }

        Assert.AreEqual(1500 * Oracle.AllModes.Length, cases);
    }

    [TestMethod]
    public void RoundMatchesDecimal()
    {
        MidpointRounding[] modes = [
            MidpointRounding.ToEven,
            MidpointRounding.AwayFromZero,
#if NET
            MidpointRounding.ToZero,
            MidpointRounding.ToNegativeInfinity,
            MidpointRounding.ToPositiveInfinity,
#endif
        ];

        var generator = new Oracle.ValueGenerator(22);
        int cases = 0;

        for (int i = 0; i < 3000; i++)
        {
            // Values that fit in a decimal with digits around rounding positions 0 to 10.
            var mantissa = generator.NextMantissa(20);
            int scale = generator.Random.Next(0, 15);

            if (Oracle.DigitCount(mantissa) > 27)
                continue;

            // The decimal is built from the bits of the mantissa and the BigDecimal from the same parts, so neither goes through the library's conversions.
            var abs = BigInteger.Abs(mantissa);
            decimal d = new(unchecked((int)(uint)(abs & uint.MaxValue)), unchecked((int)(uint)((abs >> 32) & uint.MaxValue)), unchecked((int)(uint)(abs >> 64)), mantissa.Sign < 0, (byte)scale);
            var value = new BigDecimal(mantissa, -scale);

            for (int decimals = 0; decimals <= 10; decimals++)
            {
                foreach (var mode in modes)
                {
                    // RoundingMode values 0 to 4 are defined to match MidpointRounding values 0 to 4.
                    Oracle.AssertValue(decimal.Round(d, decimals, mode), BigDecimal.Round(value, decimals, (RoundingMode)mode), $"{d}, {decimals}, {mode}");
                }
            }

            Oracle.AssertValue(decimal.Truncate(d), BigDecimal.Truncate(value), $"Truncate({d})");
            Oracle.AssertValue(decimal.Floor(d), BigDecimal.Floor(value), $"Floor({d})");
            Oracle.AssertValue(decimal.Ceiling(d), BigDecimal.Ceiling(value), $"Ceiling({d})");
            Oracle.AssertValue(Math.Round(d), BigDecimal.Round(value), $"Round({d})");
            cases++;
        }

        Assert.IsTrue(cases > 2500, $"only {cases} values were compared");
    }

    [TestMethod]
    public void MidpointsInAllModes()
    {
        // Rows: value, then results for MidpointToEven, MidpointAwayFromZero, ToZero, ToNegativeInfinity, ToPositiveInfinity, AwayFromZero, MidpointToZero,
        // MidpointToNegativeInfinity, MidpointToPositiveInfinity (the RoundingMode declaration order) when rounding to an integer.
        string[] rows = [
            "2.5 2 3 2 2 3 3 2 2 3",
            "3.5 4 4 3 3 4 4 3 3 4",
            "-2.5 -2 -3 -2 -3 -2 -3 -2 -3 -2",
            "-3.5 -4 -4 -3 -4 -3 -4 -3 -4 -3",
            "2.4999999999999999999999 2 2 2 2 3 3 2 2 2",
            "2.5000000000000000000001 3 3 2 2 3 3 3 3 3",
            "-2.5000000000000000000001 -3 -3 -2 -3 -2 -3 -3 -3 -3",
            "0.5 0 1 0 0 1 1 0 0 1",
            "-0.5 0 -1 0 -1 0 -1 0 -1 0",
            "9.5 10 10 9 9 10 10 9 9 10",
            "-9.5 -10 -10 -9 -10 -9 -10 -9 -10 -9",
            "0.05 0 0 0 0 1 1 0 0 0",
            "-0.05 0 0 0 -1 0 -1 0 0 0",
            "7 7 7 7 7 7 7 7 7 7",
        ];

        Assert.AreEqual(9, Oracle.AllModes.Length);

        foreach (string row in rows)
        {
            string[] parts = row.Split(' ');
            var (m, e) = Oracle.ParseScientific(parts[0]);
            var value = new BigDecimal(m, e);

            for (int i = 0; i < Oracle.AllModes.Length; i++)
            {
                var mode = Oracle.AllModes[i];
                var (em, ee) = Oracle.ParseScientific(parts[i + 1]);
                Oracle.AssertValue(em, ee, BigDecimal.Round(value, mode), $"Round({parts[0]}, {mode})");

                // Same digits at other rounding positions.
                foreach (int shift in new[] { -3, 4, 2, -30 })
                    Oracle.AssertValue(em, (long)ee + shift, BigDecimal.Round(new BigDecimal(m, e + shift), -shift, mode), $"Round({parts[0]}E{shift}, {-shift}, {mode})");
            }
        }
    }

    [TestMethod]
    public void RoundToPrecisionMatchesOracle()
    {
        var generator = new Oracle.ValueGenerator(23);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 2500; i++)
        {
            var (m, e) = generator.NextParts(120, 40);
            var value = new BigDecimal(m, e);
            var (nm, ne) = Oracle.Normalize(m, e);
            int digitCount = Oracle.DigitCount(nm);
            int precision = generator.Random.Next(3) is 0 ? digitCount + generator.Random.Next(0, 5) : generator.Random.Next(1, digitCount + 1);

            foreach (var mode in Oracle.AllModes)
            {
                var expected = Oracle.RoundToPrecision(nm, ne, precision, mode);
                var actual = BigDecimal.RoundToPrecision(value, precision, mode);
                var (am, ae) = Oracle.Decompose(actual);
                failures.Check(am == expected.Mantissa && ae == expected.Exponent && actual.Precision <= precision, () => $"RoundToPrecision({value.ToString("R", Invariant)}, {precision}, {mode}): expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {actual.ToString("R", Invariant)}");
            }

            var truncated = Oracle.RoundToPrecision(nm, ne, precision, RoundingMode.ToZero);
            var actualTruncated = BigDecimal.TruncateToPrecision(value, precision);
            var (tm, te) = Oracle.Decompose(actualTruncated);
            failures.Check(tm == truncated.Mantissa && te == truncated.Exponent, () => $"TruncateToPrecision({value}, {precision}): expected {Oracle.ToRoundTripString(truncated.Mantissa, truncated.Exponent)}, actual {actualTruncated}");
            failures.Check(BigDecimal.RoundToPrecision(value, precision) == BigDecimal.RoundToPrecision(value, precision, RoundingMode.MidpointToEven), () => $"Default mode for {value}");
        }

        failures.AssertNone(2500 * (Oracle.AllModes.Length + 2));
    }

    [TestMethod]
    public void TruncateFloorCeilingMatchOracle()
    {
        var generator = new Oracle.ValueGenerator(24);
        int cases = 0;

        for (int i = 0; i < 6000; i++)
        {
            var (m, e) = generator.NextParts(80, 40);
            var value = new BigDecimal(m, e);
            var (nm, ne) = Oracle.Normalize(m, e);
            string context = value.ToString("R", Invariant);

            Oracle.AssertValue(Oracle.RoundToDecimals(nm, ne, 0, RoundingMode.ToZero), 0, BigDecimal.Truncate(value), "Truncate " + context);
            Oracle.AssertValue(Oracle.RoundToDecimals(nm, ne, 0, RoundingMode.ToNegativeInfinity), 0, BigDecimal.Floor(value), "Floor " + context);
            Oracle.AssertValue(Oracle.RoundToDecimals(nm, ne, 0, RoundingMode.ToPositiveInfinity), 0, BigDecimal.Ceiling(value), "Ceiling " + context);
            cases++;
        }

        Assert.AreEqual(6000, cases);
    }

    [TestMethod]
    public void CarryIncreasesDigitCount()
    {
        var value = new BigDecimal(999, -2);

        Oracle.AssertValue(1, 1, BigDecimal.Round(value, 1), "Round(9.99, 1)");
        Oracle.AssertValue(1, 1, BigDecimal.RoundToPrecision(value, 2), "RoundToPrecision(9.99, 2)");
        Oracle.AssertValue(-1, 1, BigDecimal.RoundToPrecision(new BigDecimal(-999, -2), 1, RoundingMode.AwayFromZero), "RoundToPrecision(-9.99, 1, AwayFromZero)");
        Oracle.AssertValue(1, 3, BigDecimal.Round(new BigDecimal(9995, -1), 0, RoundingMode.MidpointAwayFromZero), "Round(999.5, 0, MidpointAwayFromZero)");
        Oracle.AssertValue(1, 3, BigDecimal.Round(999, -1, RoundingMode.ToPositiveInfinity), "Round(999, -1, ToPositiveInfinity)");
        Oracle.AssertValue(1, 50, BigDecimal.RoundToPrecision(new BigDecimal(Oracle.Pow10(100) - 1, -50), 99, RoundingMode.MidpointToEven), "RoundToPrecision(1E50 - 1E-50, 99)");
        Assert.AreEqual("10.0", value.ToString("F1", Invariant));
        Assert.AreEqual("1.0E+001", value.ToString("E1", Invariant));
        Assert.AreEqual("10", value.ToString("G2", Invariant));
    }

    [TestMethod]
    public void InvalidArguments()
    {
        foreach (int precision in new[] { 0, -1, int.MinValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.RoundToPrecision(5, precision));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.RoundToPrecision(BigDecimal.Zero, precision));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.TruncateToPrecision(5, precision));
        }

        foreach (int mode in new[] { -1, Oracle.AllModes.Length, int.MaxValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Round(5, (RoundingMode)mode));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Round(5, 2, (RoundingMode)mode));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.RoundToPrecision(5, 2, (RoundingMode)mode));
        }

        // Precision greater than or equal to the current precision returns the value unchanged.
        var value = new BigDecimal(12345, -2);
        Assert.AreEqual(value, BigDecimal.RoundToPrecision(value, 5, RoundingMode.AwayFromZero));
        Assert.AreEqual(value, BigDecimal.RoundToPrecision(value, int.MaxValue, RoundingMode.AwayFromZero));
        Assert.AreEqual(value, BigDecimal.TruncateToPrecision(value, int.MaxValue));
        Assert.AreEqual(value, BigDecimal.Round(value, int.MaxValue, RoundingMode.AwayFromZero));
    }
}
