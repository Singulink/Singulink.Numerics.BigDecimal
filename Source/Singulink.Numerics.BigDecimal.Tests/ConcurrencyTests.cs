using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Hammers the static caches (the powers of ten and five used by nearly every operation, the lazily initialized generic math constants and the format info
/// copies of currency parsing) from many threads at once and checks every result against values computed independently.
/// </summary>
[PrefixTestClass]
public class ConcurrencyTests
{
    private const int HammerTimeout = 30000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    [Timeout(HammerTimeout, CooperativeCancellation = false)]
    public void PowerCachesUnderContention()
    {
        // Exponents spread across and beyond the initial cache size, in a different order on each thread, so the cache is read while it is being expanded.
        int[] exponents = Enumerable.Range(0, 400).Select(i => (i * 37) % 2500).ToArray();
        var expectedTruncated = exponents.Select(k => (BigInteger.Pow(10, k + 3) * 7) + 1234).ToArray();
        var failures = new ConcurrentQueue<string>();
        int threadCount = Math.Max(4, Environment.ProcessorCount);
        using var start = new ManualResetEventSlim();

        var tasks = Enumerable.Range(0, threadCount).Select(t => Task.Factory.StartNew(
            () => {
                start.Wait();
                var random = new Random(t);

                for (int n = 0; n < exponents.Length; n++)
                {
                    int i = (n + (t * 53)) % exponents.Length;
                    int k = exponents[i];

                    try
                    {
                        // 7E(k+3) + 1234 + 5E-(k+1): addition aligns across k digits, truncation divides by 10^(k+1), and comparison and formatting
                        // also use the cache.
                        var value = new BigDecimal(7, k + 3) + 1234 + new BigDecimal(5, -(k + 1));

                        if ((BigInteger)value != expectedTruncated[i])
                            failures.Enqueue($"thread {t}: (BigInteger) for k = {k}");

                        if (BigDecimal.Truncate(value) != expectedTruncated[i])
                            failures.Enqueue($"thread {t}: Truncate for k = {k}");

                        if (BigDecimal.Round(value, k + 1, RoundingMode.ToZero) != value || BigDecimal.Round(value, 0, RoundingMode.ToPositiveInfinity) != expectedTruncated[i] + 1)
                            failures.Enqueue($"thread {t}: Round for k = {k}");

                        if (!(value > expectedTruncated[i]) || !(value < expectedTruncated[i] + 1))
                            failures.Enqueue($"thread {t}: comparison for k = {k}");

                        if (random.Next(8) is 0 && BigDecimal.Parse(value.ToString(null, Invariant), Invariant) != value)
                            failures.Enqueue($"thread {t}: format round trip for k = {k}");
                    }
                    catch (Exception ex)
                    {
                        failures.Enqueue($"thread {t}: {ex.GetType().Name} for k = {k}: {ex.Message}");
                    }
                }
            },
            TaskCreationOptions.LongRunning)).ToArray();

        start.Set();
        Task.WaitAll(tasks);

        Assert.IsTrue(failures.IsEmpty, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Timeout(HammerTimeout, CooperativeCancellation = false)]
    public void FloatConversionsUnderContention()
    {
        // Exact double conversions use the powers of five cache, which goes up to 5^1074 for the smallest subnormal values.
        double[] values = Enumerable.Range(0, 300).Select(i => BitConverter.Int64BitsToDouble(((long)i * 3074457345618258L) + 1)).ToArray();
        var expected = values.Select(Oracle.ExactDouble).ToArray();
        var failures = new ConcurrentQueue<string>();
        using var start = new ManualResetEventSlim();

        var tasks = Enumerable.Range(0, Math.Max(4, Environment.ProcessorCount)).Select(t => Task.Factory.StartNew(
            () => {
                start.Wait();

                for (int n = 0; n < values.Length; n++)
                {
                    int i = (n + (t * 41)) % values.Length;

                    try
                    {
                        var (m, e) = Oracle.Decompose(BigDecimal.FromDouble(values[i], FloatConversion.Exact));

                        if (m != expected[i].Mantissa || e != expected[i].Exponent)
                            failures.Enqueue($"thread {t}: {values[i]:R}");
                    }
                    catch (Exception ex)
                    {
                        failures.Enqueue($"thread {t}: {ex.GetType().Name} for {values[i]:R}: {ex.Message}");
                    }
                }
            },
            TaskCreationOptions.LongRunning)).ToArray();

        start.Set();
        Task.WaitAll(tasks);

        Assert.IsTrue(failures.IsEmpty, string.Join(Environment.NewLine, failures.Take(10)));
    }

    [TestMethod]
    [Timeout(HammerTimeout, CooperativeCancellation = false)]
    public void CurrencyParsingWithSharedFormatInfoUnderContention()
    {
        // Currency input with a currency group separator that differs from the number group separator is parsed with a cached copy of the format info, which
        // is shared by all threads parsing with the same (read-only or mutable) format info.
        var infos = new[] { NumberFormatInfo.ReadOnly(ParseGroupSeparatorTests.CreateDifferingGroupSeparators()), ParseGroupSeparatorTests.CreateDifferingGroupSeparators() };
        long[] values = Enumerable.Range(0, 500).Select(i => ((long)i * 7919 * 104729) - 100000000).ToArray();
        var failures = new ConcurrentQueue<string>();
        using var start = new ManualResetEventSlim();

        var tasks = Enumerable.Range(0, Math.Max(4, Environment.ProcessorCount)).Select(t => Task.Factory.StartNew(
            () => {
                start.Wait();

                for (int n = 0; n < values.Length * 2; n++)
                {
                    int i = (n + (t * 59)) % values.Length;
                    var info = infos[(n + t) % infos.Length];
                    var expected = new BigDecimal(values[i], -2);

                    try
                    {
                        string s = expected.ToString("C2", info);

                        if (BigDecimal.Parse(s, NumberStyles.Currency, info) != expected)
                            failures.Enqueue($"thread {t}: '{s}', read-only: {info.IsReadOnly}");
                    }
                    catch (Exception ex)
                    {
                        failures.Enqueue($"thread {t}: {ex.GetType().Name} for {values[i]}, read-only: {info.IsReadOnly}: {ex.Message}");
                    }
                }
            },
            TaskCreationOptions.LongRunning)).ToArray();

        start.Set();
        Task.WaitAll(tasks);

        Assert.IsTrue(failures.IsEmpty, string.Join(Environment.NewLine, failures.Take(10)));
    }

#if NET
    [TestMethod]
    [Timeout(HammerTimeout, CooperativeCancellation = false)]
    public void ConstantsUnderContention()
    {
        var pi = BigDecimal.Parse("3.1415926535897932384626433832795028841971693993751", Invariant);
        var results = new ConcurrentBag<BigDecimal>();

        Parallel.For(0, 10000, _ => results.Add(GetPi<BigDecimal>()));

        Assert.IsTrue(results.All(r => r == pi));
    }

    private static T GetPi<T>() where T : IFloatingPointConstants<T> => T.Pi;
#endif
}
