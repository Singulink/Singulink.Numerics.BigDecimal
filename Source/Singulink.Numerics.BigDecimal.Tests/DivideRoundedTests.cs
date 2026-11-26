using System;
using System.Collections.Generic;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that <see cref="BigDecimal.DivideRounded(BigDecimal, BigDecimal, int, RoundingMode)"/> rounds the exact quotient once, from the true remainder.
/// </summary>
[PrefixTestClass]
public class DivideRoundedTests
{
    private const int ExtremeValuesTimeout = 5000;

    private static readonly RoundingMode[] AllModes = (RoundingMode[])Enum.GetValues(typeof(RoundingMode));

    [TestMethod]
    public void ReportedDoubleRoundingCases()
    {
        // Exact quotient 3.49966...: rounding to 1 decimal first gives the false midpoint 3.5.
        Assert.AreEqual(3m, BigDecimal.DivideRounded(10.499m, 3, 0, RoundingMode.MidpointToEven));
        Assert.AreEqual(3m, BigDecimal.DivideRounded(10.499m, 3, 0));

        // Exact quotient -0.205475.
        Assert.AreEqual(-0.205m, BigDecimal.DivideRounded(-0.8219m, 4, 3, RoundingMode.MidpointAwayFromZero));

        // Exact quotient 0.24960...
        Assert.AreEqual(0.2m, BigDecimal.DivideRounded(1, 4.0064m, 1, RoundingMode.MidpointAwayFromZero));

        // Exact quotient -8.533... where the operands are stored as -256E1 and 3E2.
        Assert.AreEqual(-9m, BigDecimal.DivideRounded(-2560, 300, 0, RoundingMode.MidpointToEven));
    }

    // Each row lists the results for the quotients 1.24975, 1.25, 1.25025, 1.34975, 1.35 and 1.35025 (dividend / 4 rounded to 1 decimal), followed by the
    // results for the same quotients negated. The values just below and above a midpoint round to a false midpoint at 2 decimals.
    [TestMethod]
    [DataRow(RoundingMode.MidpointToEven, "1.2 1.2 1.3 1.3 1.4 1.4", "-1.2 -1.2 -1.3 -1.3 -1.4 -1.4")]
    [DataRow(RoundingMode.MidpointAwayFromZero, "1.2 1.3 1.3 1.3 1.4 1.4", "-1.2 -1.3 -1.3 -1.3 -1.4 -1.4")]
    [DataRow(RoundingMode.MidpointToZero, "1.2 1.2 1.3 1.3 1.3 1.4", "-1.2 -1.2 -1.3 -1.3 -1.3 -1.4")]
    [DataRow(RoundingMode.MidpointToPositiveInfinity, "1.2 1.3 1.3 1.3 1.4 1.4", "-1.2 -1.2 -1.3 -1.3 -1.3 -1.4")]
    [DataRow(RoundingMode.MidpointToNegativeInfinity, "1.2 1.2 1.3 1.3 1.3 1.4", "-1.2 -1.3 -1.3 -1.3 -1.4 -1.4")]
    [DataRow(RoundingMode.ToZero, "1.2 1.2 1.2 1.3 1.3 1.3", "-1.2 -1.2 -1.2 -1.3 -1.3 -1.3")]
    [DataRow(RoundingMode.AwayFromZero, "1.3 1.3 1.3 1.4 1.4 1.4", "-1.3 -1.3 -1.3 -1.4 -1.4 -1.4")]
    [DataRow(RoundingMode.ToPositiveInfinity, "1.3 1.3 1.3 1.4 1.4 1.4", "-1.2 -1.2 -1.2 -1.3 -1.3 -1.3")]
    [DataRow(RoundingMode.ToNegativeInfinity, "1.2 1.2 1.2 1.3 1.3 1.3", "-1.3 -1.3 -1.3 -1.4 -1.4 -1.4")]
    public void AroundMidpoints(RoundingMode mode, string positiveResults, string negativeResults)
    {
        decimal[] dividends = [4.999m, 5m, 5.001m, 5.399m, 5.4m, 5.401m];
        string[] positive = positiveResults.Split(' ');
        string[] negative = negativeResults.Split(' ');

        for (int i = 0; i < dividends.Length; i++)
        {
            Assert.AreEqual(BigDecimal.Parse(positive[i]), BigDecimal.DivideRounded(dividends[i], 4, 1, mode), $"{dividends[i]} / 4");
            Assert.AreEqual(BigDecimal.Parse(negative[i]), BigDecimal.DivideRounded(-dividends[i], 4, 1, mode), $"{-dividends[i]} / 4");
            Assert.AreEqual(BigDecimal.Parse(negative[i]), BigDecimal.DivideRounded(dividends[i], -4, 1, mode), $"{dividends[i]} / -4");
            Assert.AreEqual(BigDecimal.Parse(positive[i]), BigDecimal.DivideRounded(-dividends[i], -4, 1, mode), $"{-dividends[i]} / -4");

            // Same quotients with the divisor scaled down and the dividend scaled up, so the exponent shift goes the other way.
            Assert.AreEqual(BigDecimal.Parse(positive[i]), BigDecimal.DivideRounded(dividends[i] * 1000000, 4000000, 1, mode), $"{dividends[i]}E6 / 4E6");
            Assert.AreEqual(BigDecimal.Parse(negative[i]), BigDecimal.DivideRounded(-dividends[i] / 1000, 0.004m, 1, mode), $"{-dividends[i]}E-3 / 4E-3");
        }
    }

    [TestMethod]
    [DataRow(RoundingMode.MidpointToEven, "200 200 300 300 400 400")]
    [DataRow(RoundingMode.MidpointAwayFromZero, "200 300 300 300 400 400")]
    [DataRow(RoundingMode.MidpointToZero, "200 200 300 300 300 400")]
    [DataRow(RoundingMode.ToZero, "200 200 200 300 300 300")]
    [DataRow(RoundingMode.AwayFromZero, "300 300 300 400 400 400")]
    public void NegativeDecimalsAroundMidpoints(RoundingMode mode, string results)
    {
        // Quotients 249.966..., 250, 250.033..., 349.966..., 350 and 350.033... rounded to the nearest hundred.
        decimal[] dividends = [749.9m, 750m, 750.1m, 1049.9m, 1050m, 1050.1m];
        string[] expected = results.Split(' ');

        for (int i = 0; i < dividends.Length; i++)
        {
            Assert.AreEqual(BigDecimal.Parse(expected[i]), BigDecimal.DivideRounded(dividends[i], 3, -2, mode), $"{dividends[i]} / 3");
            Assert.AreEqual(-BigDecimal.Parse(expected[i]), BigDecimal.DivideRounded(-dividends[i], 3, -2, mode), $"{-dividends[i]} / 3");
        }
    }

    // DivideRounded skips the division when the divisor mantissa scaled by the negative exponent shift has at least 2 more digits than the dividend
    // mantissa, since the quotient is then known to be below 1/10. These cases sit exactly one digit short of that condition, where the quotient can be
    // exactly 1/2 or above, so taking the shortcut one step too early fails them for the midpoint modes. Directed modes cannot catch that since the
    // quotient is still below 1 there. Taking the shortcut later than necessary only costs speed and cannot be caught by value tests.
    [TestMethod]
    public void ShortcutBoundary()
    {
        Assert.AreEqual(1m, BigDecimal.DivideRounded(5, 10, 0, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(-1m, BigDecimal.DivideRounded(-5, 10, 0, RoundingMode.MidpointToNegativeInfinity));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(5, 10, 0, RoundingMode.MidpointToEven));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(6, 10, 0, RoundingMode.MidpointToEven));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(99, 100, 0, RoundingMode.MidpointToZero));
        Assert.AreEqual(10000000m, BigDecimal.DivideRounded(50, 0.00001m, -7, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(0.01m, BigDecimal.DivideRounded(0.05m, 10, 2, RoundingMode.MidpointToPositiveInfinity));

        // Multi-digit divisor one digit short of the condition: quotients 0.4992, 0.5 and 0.5008.
        Assert.AreEqual(0m, BigDecimal.DivideRounded(624, 1250, 0, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(625, 1250, 0, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(-1m, BigDecimal.DivideRounded(-625, 1250, 0, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(625, 1250, 0, RoundingMode.MidpointToEven));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(626, 1250, 0, RoundingMode.MidpointToEven));
        Assert.AreEqual(-1m, BigDecimal.DivideRounded(626, -1250, 0, RoundingMode.MidpointToZero));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(624, 1250, 0, RoundingMode.ToPositiveInfinity));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(626, 1250, 0, RoundingMode.ToZero));
        Assert.AreEqual(-1m, BigDecimal.DivideRounded(-624, 1250, 0, RoundingMode.AwayFromZero));

        // Multi-digit divisor that meets the condition: quotients 0.0496 and 0.0980..., below 1/10.
        Assert.AreEqual(0m, BigDecimal.DivideRounded(62, 1250, 0, RoundingMode.MidpointAwayFromZero));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(99, 1010, 0, RoundingMode.MidpointToPositiveInfinity));
        Assert.AreEqual(1m, BigDecimal.DivideRounded(62, 1250, 0, RoundingMode.AwayFromZero));
        Assert.AreEqual(-1m, BigDecimal.DivideRounded(-99, 1010, 0, RoundingMode.ToNegativeInfinity));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(-99, 1010, 0, RoundingMode.ToPositiveInfinity));
        Assert.AreEqual(10m, BigDecimal.DivideRounded(99999, 123456789, -1, RoundingMode.ToPositiveInfinity));
        Assert.AreEqual(0m, BigDecimal.DivideRounded(99999, 123456789, -1, RoundingMode.MidpointToEven));
    }

    [TestMethod]
    public void ResultIsNormalized()
    {
        var result = BigDecimal.DivideRounded(1, 4, 10);
        Assert.AreEqual(0.25m, result);
        Assert.AreEqual(2, result.Precision);
        Assert.AreEqual("0.25", result.ToString());

        result = BigDecimal.DivideRounded(1000, 0.5m, 3);
        Assert.AreEqual(2000m, result);
        Assert.AreEqual(1, result.Precision);

        Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(1, 3, -1, RoundingMode.MidpointToEven));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(0, 3, 5, RoundingMode.AwayFromZero));
    }

    [TestMethod]
    public void InvalidArguments()
    {
        Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideRounded(1, 0, 2));
        Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideRounded(0, 0, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideRounded(1, 3, 2, (RoundingMode)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideRounded(1, 3, 2, (RoundingMode)AllModes.Length));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void TinyQuotientsWithExtremeExponents()
    {
        // These quotients are far below one unit in the last place and must not require building a power of ten for the exponent difference.

        var tinyDividend = new BigDecimal(7, -1000000000);
        var hugeDivisor = new BigDecimal(-3, 1000000000);

        foreach (var (dividend, divisor) in new[] { (tinyDividend, (BigDecimal)3), ((BigDecimal)7, hugeDivisor), ((BigDecimal)(-7), -hugeDivisor) })
        {
            bool negative = BigDecimal.IsNegative(dividend) != BigDecimal.IsNegative(divisor);
            var unit = negative ? -0.01m : 0.01m;

            Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.MidpointToEven));
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.MidpointAwayFromZero));
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.ToZero));
            Assert.AreEqual((BigDecimal)unit, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.AwayFromZero));
            Assert.AreEqual(negative ? BigDecimal.Zero : unit, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.ToPositiveInfinity));
            Assert.AreEqual(negative ? unit : BigDecimal.Zero, BigDecimal.DivideRounded(dividend, divisor, 2, RoundingMode.ToNegativeInfinity));
        }

        Assert.AreEqual(BigDecimal.Pow10(1000000000), BigDecimal.DivideRounded(7, 3, -1000000000, RoundingMode.AwayFromZero));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(7, 3, -1000000000, RoundingMode.MidpointToEven));

        // The exponent difference does not fit in an int.
        var tiniest = new BigDecimal(7, int.MinValue + 1);
        var largest = new BigDecimal(3, int.MaxValue - 1);
        Assert.AreEqual(BigDecimal.One, BigDecimal.DivideRounded(tiniest, largest, 0, RoundingMode.AwayFromZero));
    }

    [TestMethod]
    public void MatchesExactOracle()
    {
        var random = new Random(20261126);
        var failures = new List<string>();
        int cases = 0;

        for (int i = 0; i < 1500; i++)
        {
            var divisorMantissa = RandomMantissa(random, random.Next(3) is 0 ? random.Next(1, 41) : random.Next(1, 4));
            int divisorExponent = random.Next(-40, 41);
            int decimals = random.Next(-6, 31);

            BigInteger dividendMantissa;
            int dividendExponent;

            switch (random.Next(4))
            {
                case 0:
                    // Exact division.
                    dividendMantissa = divisorMantissa * RandomMantissa(random, random.Next(1, 20));
                    dividendExponent = random.Next(-40, 41);
                    break;

                case 1:
                    // Exactly on a midpoint: quotient = (2k + 1) / 2 * 10^-decimals.
                    dividendMantissa = divisorMantissa * ((2 * RandomMantissa(random, random.Next(1, 10))) + 1) * 5;
                    dividendExponent = divisorExponent - decimals - 1;
                    break;

                case 2:
                    // Just below or above a midpoint by one unit in the last place of the dividend.
                    int extra = random.Next(1, 6);
                    dividendMantissa = (divisorMantissa * ((2 * RandomMantissa(random, random.Next(1, 10))) + 1) * 5 * BigInteger.Pow(10, extra)) +
                                       (random.Next(2) is 0 ? 1 : -1);
                    dividendExponent = divisorExponent - decimals - 1 - extra;
                    break;

                default:
                    dividendMantissa = RandomMantissa(random, random.Next(3) is 0 ? random.Next(1, 41) : random.Next(1, 7));
                    dividendExponent = random.Next(-40, 41);
                    break;
            }

            if (random.Next(2) is 0)
                dividendMantissa = -dividendMantissa;

            if (random.Next(2) is 0)
                divisorMantissa = -divisorMantissa;

            var dividend = new BigDecimal(dividendMantissa, dividendExponent);
            var divisor = new BigDecimal(divisorMantissa, divisorExponent);

            foreach (var mode in AllModes)
            {
                cases++;
                var expected = new BigDecimal(OracleDivide(dividendMantissa, dividendExponent, divisorMantissa, divisorExponent, decimals, mode), -decimals);
                var actual = BigDecimal.DivideRounded(dividend, divisor, decimals, mode);

                if (!actual.Equals(expected))
                    failures.Add($"{dividend} / {divisor}, {decimals} decimals, {mode}: expected {expected}, actual {actual}");
            }
        }

        if (failures.Count > 0)
        {
            string firstFailures = string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(10, failures.Count)));
            Assert.Fail($"{failures.Count} of {cases} cases failed. First failures:{Environment.NewLine}{firstFailures}");
        }
    }

    private static BigInteger RandomMantissa(Random random, int digits)
    {
        var value = new BigInteger(random.Next(1, 10));

        for (int i = 1; i < digits; i++)
            value = (value * 10) + random.Next(10);

        return value;
    }

    /// <summary>
    /// Computes round(m1 * 10^e1 / (m2 * 10^e2) * 10^decimals) independently of the library: the floor quotient and remainder are computed exactly and the
    /// rounding mode is applied by comparing twice the remainder with the divisor.
    /// </summary>
    private static BigInteger OracleDivide(BigInteger m1, int e1, BigInteger m2, int e2, int decimals, RoundingMode mode)
    {
        int shift = e1 - e2 + decimals;
        var numerator = shift > 0 ? m1 * BigInteger.Pow(10, shift) : m1;
        var denominator = shift < 0 ? m2 * BigInteger.Pow(10, -shift) : m2;

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        // Floor division so that 0 <= remainder < denominator, i.e. the exact value lies in [floor, floor + 1).
        var floor = BigInteger.DivRem(numerator, denominator, out var remainder);

        if (remainder.Sign < 0)
        {
            floor--;
            remainder += denominator;
        }

        if (remainder.IsZero)
            return floor;

        var ceiling = floor + 1;
        bool positive = floor.Sign >= 0;
        int half = (remainder * 2).CompareTo(denominator);

        return mode switch {
            RoundingMode.ToZero => positive ? floor : ceiling,
            RoundingMode.AwayFromZero => positive ? ceiling : floor,
            RoundingMode.ToNegativeInfinity => floor,
            RoundingMode.ToPositiveInfinity => ceiling,
            _ when half < 0 => floor,
            _ when half > 0 => ceiling,
            RoundingMode.MidpointToEven => floor.IsEven ? floor : ceiling,
            RoundingMode.MidpointAwayFromZero => positive ? ceiling : floor,
            RoundingMode.MidpointToZero => positive ? floor : ceiling,
            RoundingMode.MidpointToNegativeInfinity => floor,
            RoundingMode.MidpointToPositiveInfinity => ceiling,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }
}