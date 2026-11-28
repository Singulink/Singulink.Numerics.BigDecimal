using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests rounding and truncation of values whose digits are all dropped, which used to build a power of ten as large as the exponent (hanging for tiny values
/// like 1E-1000000000) or overflow while computing the number of dropped digits.
/// </summary>
[PrefixTestClass]
public class TinyValueRoundingTests
{
    // These complete in milliseconds when no enormous power of ten is built, so this only fails fast if that regresses.
    private const int ExtremeValuesTimeout = 5000;

    private static readonly RoundingMode[] AllModes = (RoundingMode[])Enum.GetValues(typeof(RoundingMode));

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void TruncateFloorCeilingOfTinyValues()
    {
        foreach (int exponent in new[] { -1000000000, int.MinValue + 1, int.MinValue })
        {
            var tiny = new BigDecimal(7, exponent);
            var negativeTiny = new BigDecimal(-7, exponent);

            Assert.AreEqual(BigDecimal.Zero, BigDecimal.Truncate(tiny));
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.Truncate(negativeTiny));
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.Floor(tiny));
            Assert.AreEqual(BigDecimal.MinusOne, BigDecimal.Floor(negativeTiny));
            Assert.AreEqual(BigDecimal.One, BigDecimal.Ceiling(tiny));
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.Ceiling(negativeTiny));
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void RoundTinyValuesInAllModes()
    {
        foreach (int exponent in new[] { -1000000000, int.MinValue + 1, int.MinValue })
        {
            var tiny = new BigDecimal(7, exponent);

            foreach (var mode in AllModes)
            {
                foreach (int decimals in new[] { 0, 2, -3 })
                {
                    bool up = mode is RoundingMode.AwayFromZero or RoundingMode.ToPositiveInfinity;
                    bool down = mode is RoundingMode.AwayFromZero or RoundingMode.ToNegativeInfinity;

                    Oracle.AssertValue(up ? 1 : 0, -decimals, BigDecimal.Round(tiny, decimals, mode), $"{mode}, {decimals}");
                    Oracle.AssertValue(down ? -1 : 0, -decimals, BigDecimal.Round(new BigDecimal(-7, exponent), decimals, mode), $"-{mode}, {decimals}");
                }
            }
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void FixedPointFormatsOfTinyValues()
    {
        var tiny = new BigDecimal(7, -1000000000);
        var info = NumberFormatInfo.InvariantInfo;

        Assert.AreEqual("0.00", tiny.ToString("F2", info));
        Assert.AreEqual("0.00", (-tiny).ToString("F2", info));
        Assert.AreEqual("0.0", (-tiny).ToString("N1", info));
        Assert.AreEqual("¤0.00", (-tiny).ToString("C", info));
        Assert.AreEqual("0.00 %", (-tiny).ToString("P", info));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void VeryNegativeDecimals()
    {
        // Rounding to the nearest 10^2147483648 (decimals = int.MinValue) produces zero or a value that cannot be represented.

        foreach (var mode in new[] { RoundingMode.MidpointToEven, RoundingMode.MidpointAwayFromZero, RoundingMode.ToZero, RoundingMode.ToNegativeInfinity })
            Assert.AreEqual(BigDecimal.Zero, BigDecimal.Round(5, int.MinValue, mode), mode.ToString());

        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Round(-5, int.MinValue, RoundingMode.ToPositiveInfinity));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Round(5, int.MinValue, RoundingMode.AwayFromZero));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Round(-5, int.MinValue, RoundingMode.ToNegativeInfinity));

        // One digit is dropped and the result exponent would be 2^31, but the result is zero.
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Round(new BigDecimal(4, int.MaxValue), int.MinValue, RoundingMode.MidpointAwayFromZero));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Round(new BigDecimal(5, int.MaxValue), int.MinValue, RoundingMode.MidpointAwayFromZero));

        Oracle.AssertValue(1, 1000000000, BigDecimal.Round(7, -1000000000, RoundingMode.AwayFromZero), "Round(7, -1000000000, AwayFromZero)");
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Round(7, -1000000000, RoundingMode.MidpointToPositiveInfinity));
    }

    // The shortcut applies when more digits are dropped than the value has. Values one digit short of that can be exactly 1/2 or above, so taking the
    // shortcut one step early fails the midpoint modes.
    [TestMethod]
    public void ShortcutBoundaryMatchesOracle()
    {
        var failures = new List<string>();
        int cases = 0;

        foreach (string mantissaString in new[] { "1", "4", "5", "6", "9", "45", "49", "50", "51", "55", "99", "499", "500", "501", "999" })
        {
            var mantissa = BigInteger.Parse(mantissaString, CultureInfo.InvariantCulture);
            int digits = mantissaString.Length;

            foreach (int sign in new[] { 1, -1 })
            {
                for (int extraDigits = digits - 1; extraDigits <= digits + 2; extraDigits++)
                {
                    foreach (int decimals in new[] { 0, 3, -2 })
                    {
                        var value = new BigDecimal(sign * mantissa, -decimals - extraDigits);

                        foreach (var mode in AllModes)
                        {
                            var expected = Oracle.Normalize(OracleRound(sign * mantissa, BigInteger.Pow(10, extraDigits), mode), -decimals);
                            var actual = BigDecimal.Round(value, decimals, mode);
                            cases++;

                            if (Oracle.Decompose(actual) != expected)
                                failures.Add($"Round({value}, {decimals}, {mode}): expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {actual}");
                        }
                    }
                }
            }
        }

        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(10, failures.Count))));
        Assert.AreEqual(15 * 2 * 4 * 3 * AllModes.Length, cases);
    }

    /// <summary>
    /// Rounds numerator / denominator (denominator positive) to an integer by comparing twice the remainder of a floor division with the denominator.
    /// </summary>
    private static BigInteger OracleRound(BigInteger numerator, BigInteger denominator, RoundingMode mode)
    {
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
