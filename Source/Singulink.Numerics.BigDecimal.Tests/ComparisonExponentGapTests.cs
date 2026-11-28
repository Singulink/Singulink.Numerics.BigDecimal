using System;
using System.Collections.Generic;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests comparisons between values with large exponent differences, which used to align the mantissas by building a power of ten as large as the exponent
/// difference (hanging for 1E1000000000 &gt; 1, and overflowing when the difference does not fit in an <see cref="int"/>).
/// </summary>
[PrefixTestClass]
public class ComparisonExponentGapTests
{
    // These complete in milliseconds when the mantissas are not aligned across the exponent gap, so this only fails fast if that regresses.
    private const int ExtremeValuesTimeout = 5000;

    private const int ComparisonCampaignSeed = 1127;

    private const int ComparisonCampaignMaxDigits = 80;

    private const int ComparisonCampaignPairs = 120000;

    private const int ComparisonCampaignMinPerCategory = 2000;

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void HugeExponentGaps()
    {
        var huge = new BigDecimal(1, 1000000000);
        var tiny = new BigDecimal(1, -1000000000);
        var largest = new BigDecimal(9, int.MaxValue);
        var smallest = new BigDecimal(1, int.MinValue);

        // Each value is less than the next one.
        BigDecimal[] ordered = [
            new BigDecimal(-9, int.MaxValue),
            new BigDecimal(-1, 1000000000),
            new BigDecimal(-123456789, 999999990),
            -1,
            new BigDecimal(-1, -1000000000),
            new BigDecimal(-1, int.MinValue),
            0,
            smallest,
            tiny,
            new BigDecimal(5, -999999999),
            1,
            new BigDecimal(99999, 999999994),
            huge,
            largest,
        ];

        for (int i = 0; i < ordered.Length; i++)
        {
            for (int j = 0; j < ordered.Length; j++)
                AssertComparison(ordered[i], ordered[j], i.CompareTo(j));
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void MagnitudeFunctionsWithHugeExponentGaps()
    {
        var huge = new BigDecimal(-3, 1000000000);
        var tiny = new BigDecimal(7, -1000000000);

        Assert.AreEqual(huge, BigDecimal.MaxMagnitude(huge, tiny));
        Assert.AreEqual(huge, BigDecimal.MaxMagnitude(tiny, huge));
        Assert.AreEqual(tiny, BigDecimal.MinMagnitude(huge, tiny));
        Assert.AreEqual(tiny, BigDecimal.MinMagnitude(tiny, huge));
    }

    [TestMethod]
    public void SameIntegerDigitCount()
    {
        // Pairs (smaller, larger) with the same number of integer digits, so the mantissas must be aligned and compared.
        (string Smaller, string Larger)[] pairs = [
            ("1.25", "1.3"),
            ("0.0123", "0.0124"),
            ("0.012", "0.0123"),
            ("99.9", "99.91"),
            ("1000", "1001"),
            ("1E+20", "1.00000000000000000001E+20"),
            ("-1.3", "-1.25"),
            ("-0.0124", "-0.0123"),
            ("-1001", "-1000"),
        ];

        foreach (var (smaller, larger) in pairs)
        {
            var a = ExactDecimal.Parse(smaller).ToBigDecimal();
            var b = ExactDecimal.Parse(larger).ToBigDecimal();

            AssertComparison(a, b, -1);
            AssertComparison(b, a, 1);
            AssertComparison(a, a, 0);
        }
    }

    [TestMethod]
    public void MatchesExactOracle()
    {
        var random = new Random(1126);
        var failures = new List<string>();
        int cases = 0;

        for (int i = 0; i < 60000; i++)
        {
            var (m1, e1) = RandomParts(random);
            var (m2, e2) = random.Next(4) is 0 ? (m1 + random.Next(-1, 2), e1) : RandomParts(random);

            // Exact comparison by aligning both mantissas to the smaller exponent.
            int minExponent = Math.Min(e1, e2);
            int expected = (m1 * BigInteger.Pow(10, e1 - minExponent)).CompareTo(m2 * BigInteger.Pow(10, e2 - minExponent));
            var a = new BigDecimal(m1, e1);
            var b = new BigDecimal(m2, e2);
            cases++;

            if (!ComparisonsAgree(a, b, expected))
                failures.Add($"{a} vs {b}: expected {expected}, CompareTo {a.CompareTo(b)}");
        }

        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(10, failures.Count))));
        Assert.AreEqual(60000, cases);
    }

    /// <summary>
    /// Pairs biased toward the branch boundaries of the comparison (see <see cref="BoundaryPairGenerator"/>): equal integer digit counts, exponent gaps near
    /// the precision, adjacent and equal magnitudes, exponents at both ends of the range and gaps that do not fit in an <see cref="int"/>.
    /// </summary>
    [TestMethod]
    [Timeout(60000, CooperativeCancellation = false)]
    public void BoundaryPairsMatchExactOracle()
    {
        var generator = new BoundaryPairGenerator(ComparisonCampaignSeed, ComparisonCampaignMaxDigits);
        var failures = new List<string>();
        int aligned = 0;

        for (int i = 0; i < ComparisonCampaignPairs; i++)
        {
            var (a, b, m1, e1, m2, e2, _) = generator.Next();

            // Full alignment when it is cheap, otherwise the exact comparison, which decides different integer digit counts without aligning. Both are
            // used when the gap is small, so the latter is checked against the former.
            int expected = ExactDecimal.Compare(new ExactDecimal(m1, e1), new ExactDecimal(m2, e2));

            if (Math.Abs((long)e1 - e2) <= 10000)
            {
                int alignedExpected = Oracle.Compare(m1, e1, m2, e2);
                Assert.AreEqual(alignedExpected, Math.Sign(expected), $"{m1}E{e1} vs {m2}E{e2}: the oracles disagree");
                aligned++;
            }

            if (!ComparisonsAgree(a, b, expected) || !ComparisonsAgree(b, a, -expected))
                failures.Add($"{m1}E{e1} vs {m2}E{e2}: expected {expected}, CompareTo {a.CompareTo(b)}");
        }

        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(10, failures.Count))));
        Assert.AreEqual(ComparisonCampaignPairs, generator.Pairs);
        Assert.IsTrue(aligned > ComparisonCampaignPairs / 2, $"only {aligned} pairs were checked against both oracles");
        generator.AssertCoverage(ComparisonCampaignMinPerCategory);
    }

    [TestMethod]
    public void BoundaryPairGeneratorCoversEveryCategory()
    {
        // The same generator configuration as BoundaryPairsMatchExactOracle, without the comparisons, so a coverage failure is reported on its own.
        var generator = new BoundaryPairGenerator(ComparisonCampaignSeed, ComparisonCampaignMaxDigits);

        for (int i = 0; i < ComparisonCampaignPairs; i++)
            generator.Next();

        generator.AssertCoverage(ComparisonCampaignMinPerCategory);
    }

    private static bool ComparisonsAgree(BigDecimal a, BigDecimal b, int expected)
    {
        expected = Math.Sign(expected);

        return Math.Sign(a.CompareTo(b)) == expected && Math.Sign(((IComparable)a).CompareTo(b)) == expected && (a < b) == (expected < 0) &&
            (a > b) == (expected > 0) && (a <= b) == (expected <= 0) && (a >= b) == (expected >= 0) && (a == b) == (expected is 0) &&
            (a != b) == (expected is not 0) && a.Equals(b) == (expected is 0) && a.Equals((object)b) == (expected is 0);
    }

    private static (BigInteger Mantissa, int Exponent) RandomParts(Random random)
    {
        int digits = random.Next(4) is 0 ? random.Next(1, 60) : random.Next(1, 6);
        var mantissa = new BigInteger(random.Next(10));

        for (int i = 1; i < digits; i++)
            mantissa = (mantissa * 10) + random.Next(10);

        // Trailing zeros exercise normalization in the constructor.
        if (random.Next(4) is 0)
            mantissa *= BigInteger.Pow(10, random.Next(1, 5));

        if (random.Next(2) is 0)
            mantissa = -mantissa;

        return (mantissa, random.Next(-30, 31));
    }

    private static void AssertComparison(BigDecimal a, BigDecimal b, int expected)
    {
        string context = $"{a.ToString("E3", null)} vs {b.ToString("E3", null)}";

        Assert.AreEqual(expected, Math.Sign(a.CompareTo(b)), context);
        Assert.AreEqual(expected, Math.Sign(((IComparable)a).CompareTo(b)), context);
        Assert.AreEqual(expected < 0, a < b, context);
        Assert.AreEqual(expected > 0, a > b, context);
        Assert.AreEqual(expected <= 0, a <= b, context);
        Assert.AreEqual(expected >= 0, a >= b, context);
        Assert.AreEqual(expected is 0, a == b, context);
        Assert.AreEqual(expected is not 0, a != b, context);
        Assert.AreEqual(expected is 0, a.Equals(b), context);
    }
}
