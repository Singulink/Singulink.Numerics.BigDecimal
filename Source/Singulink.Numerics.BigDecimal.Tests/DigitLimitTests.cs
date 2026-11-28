using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that operations whose exact result would need an integer with more digits than the largest <see cref="BigInteger"/> on .NET 9+ can hold throw
/// <see cref="OverflowException"/> promptly on every runtime instead of trying to compute it (which runs out of time or memory on .NET Framework and .NET 8).
/// </summary>
[PrefixTestClass]
public class DigitLimitTests
{
    private const int TestTimeout = 30000;

    // Generous enough for slow CI machines while still far below the time any of these computations would take if they were attempted.
    private const int MaxMillisecondsPerCase = 2000;

    // The largest number of bits a BigInteger can hold on .NET 9 and later.
    private const long MaxBigIntegerBits = 2147483584;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly BigDecimal Max = new(9, int.MaxValue);

    private static readonly BigDecimal Tiny = new(3, int.MinValue);

    private static readonly BigDecimal Big = new(1, 2000000000);

    // Just beyond the limit: 10^700000000 has more digits than any .NET 9+ BigInteger.
    private static readonly BigDecimal JustTooBig = new(1, 700000000);

    [TestMethod]
    public void LimitIsTheDigitCountOfTheLargestBigInteger()
    {
        // The largest magnitude is 2^MaxBigIntegerBits - 1, which has floor(MaxBigIntegerBits * log10(2)) + 1 digits. The product is 646456973.98 so double
        // precision is more than enough to get its floor right.
        long expected = (long)Math.Floor(MaxBigIntegerBits * Math.Log10(2)) + 1;

        Assert.AreEqual(646456974L, expected);
        Assert.AreEqual(expected, (long)(int)GetField("MaxIntegerDigits").GetRawConstantValue()!);
    }

    [TestMethod]
    public void GuardRejectsOnlyValuesBeyondTheLimit()
    {
        var guard = typeof(BigDecimal).GetMethod("ThrowIfTooManyDigits", BindingFlags.NonPublic | BindingFlags.Static)!;

        foreach (long digits in new[] { 0L, 1, 1000, 646456973, 646456974 })
            guard.Invoke(null, [digits]);

        foreach (long digits in new[] { 646456975L, 646456976, int.MaxValue, 1L + int.MaxValue, long.MaxValue })
        {
            var ex = Assert.ThrowsExactly<TargetInvocationException>(() => guard.Invoke(null, [digits]), digits.ToString(Invariant));
            Assert.IsInstanceOfType<OverflowException>(ex.InnerException, digits.ToString(Invariant));
        }
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void AdditionAndSubtractionThrow()
    {
        var max = Max;
        var big = Big;

        CheckThrows("1E2000000000 + 1", () => Big + 1);
        CheckThrows("1 + 1E2000000000", () => 1 + Big);
        CheckThrows("1E2000000000 - 1", () => Big - 1);
        CheckThrows("9E2147483647 + 1", () => Max + 1);
        CheckThrows("1 - 9E2147483647", () => 1 - Max);
        CheckThrows("9E2147483647 + 3E-2147483648", () => Max + Tiny);
        CheckThrows("1E700000000 + 1", () => JustTooBig + 1);
        CheckThrows("1E-700000000 + 1", () => new BigDecimal(1, -700000000) + 1);
        CheckThrows("++9E2147483647", () => ++max);
        CheckThrows("--1E2000000000", () => --big);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void ConversionsToBigIntegerThrow()
    {
        CheckThrows("(BigInteger)9E2147483647", () => (BigInteger)Max);
        CheckThrows("(BigInteger)-9E2147483647", () => (BigInteger)(-Max));
        CheckThrows("(BigInteger)1E700000000", () => (BigInteger)JustTooBig);
#if NET
        CheckThrows("BigInteger.CreateChecked", () => BigInteger.CreateChecked(Max));
        CheckThrows("BigInteger.CreateSaturating", () => BigInteger.CreateSaturating(Max));
        CheckThrows("BigInteger.CreateTruncating", () => BigInteger.CreateTruncating(Max));
#endif

        // Fixed-width integer conversions decide from the digit count alone and are unaffected.
        Assert.ThrowsExactly<OverflowException>(() => (long)Max);
        Assert.AreEqual(BigInteger.Zero, (BigInteger)Tiny);
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void DivisionThrows()
    {
        CheckThrows("DivideRounded(9E2147483647, 7, 0)", () => BigDecimal.DivideRounded(Max, 7, 0));
        CheckThrows("DivideRounded(1, 7, int.MaxValue)", () => BigDecimal.DivideRounded(1, 7, int.MaxValue));
        CheckThrows("DivideRounded(1, 7, 700000000)", () => BigDecimal.DivideRounded(1, 7, 700000000));
        CheckThrows("Divide(1, 3, int.MaxValue)", () => BigDecimal.Divide(1, 3, int.MaxValue));
        CheckThrows("Divide(1, 3, 700000000)", () => BigDecimal.Divide(1, 3, 700000000, RoundingMode.ToZero));

        // A tiny quotient is decided without scaling the divisor by the huge power of ten.
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.DivideRounded(1, Max, 0));
        Assert.AreEqual(BigDecimal.One, BigDecimal.DivideRounded(1, Max, 0, RoundingMode.AwayFromZero));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void PowThrows()
    {
        CheckThrows("Pow(2, int.MaxValue)", () => BigDecimal.Pow(2, int.MaxValue));
        CheckThrows("Pow(-2, int.MaxValue)", () => BigDecimal.Pow(-2, int.MaxValue));
        CheckThrows("Pow(1.23456789, 100000000)", () => BigDecimal.Pow(new BigDecimal(123456789, -8), 100000000));

        // Powers of ten and zero never build big mantissas.
        Assert.AreEqual(new BigDecimal(1, 2000000000), BigDecimal.Pow(new BigDecimal(1, 1000000000), 2));
        Assert.AreEqual(new BigDecimal(-1, 999999999), BigDecimal.Pow(new BigDecimal(-1, 111111111), 9));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Pow(BigDecimal.Zero, int.MaxValue));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void FixedPointFormattingThrows()
    {
        // The full decimal form of these values needs billions of characters, more than a string can hold. Formatting is limited by the length of the
        // output rather than the digit limit (it pads zeros instead of materializing them), see FormattingOutputLengthTests.
        foreach (var value in new[] { Tiny, -Tiny, Max, -Max, Big })
        {
            string r = value.ToString("R", Invariant);

            CheckThrows($"{r}.ToString()", () => value.ToString());
            CheckThrows($"{r}.ToString(null, Invariant)", () => value.ToString(null, Invariant));
            CheckThrows($"string.Format {r}", () => string.Format(Invariant, "{0}", value));
            CheckThrows($"interpolation {r}", () => $"{value}");
            CheckThrows($"TryFormat {r}", () => value.TryFormat(new char[100], out _, default, Invariant));

            // Tiny values are rounded to a few decimals by the fixed-point formats, so only "G" expands them.
            string[] formats = Oracle.Decompose(value).Exponent < 0 ? ["G"] : ["G", "F0", "N0", "C", "F2"];

            foreach (string format in formats)
            {
                CheckThrows($"{r}.ToString(\"{format}\")", () => value.ToString(format, Invariant));
                CheckThrows($"{r}.TryFormat(\"{format}\")", () => value.TryFormat(new char[100], out _, format.AsSpan(), Invariant));
            }
        }

        // Formats that don't expand the value, or round it to a few decimals first, still work.
        Assert.AreEqual("3E-2147483648", Tiny.ToString("R", Invariant));
        Assert.AreEqual("3E-2147483648", Tiny.ToString("G1", Invariant));
        Assert.AreEqual("3.00E-2147483648", Tiny.ToString("E2", Invariant));
        Assert.AreEqual("0.00", Tiny.ToString("F2", Invariant));
        Assert.AreEqual("9E+2147483647", Max.ToString("G5", Invariant));
        Assert.AreEqual("1E+2000000000", $"{Big:G3}");
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void OperationsThatAreAlreadyBoundedStillWork()
    {
        // Comparisons decide from the integer digit counts and the remainder uses modular exponentiation, so neither builds the huge powers of ten.
        Assert.IsTrue(Max > Big && Big > JustTooBig && JustTooBig > 1 && Tiny < 1 && -Max < Tiny);
        Assert.AreEqual(1, Max.CompareTo(Big));
        Oracle.AssertValue(-9, int.MaxValue, BigDecimal.MaxMagnitude(new BigDecimal(-9, int.MaxValue), Big), "MaxMagnitude(-9E2147483647, 1E2000000000)");

        var expectedRemainder = (9 * BigInteger.ModPow(10, int.MaxValue, 7)) % 7;
        Assert.AreEqual((BigDecimal)expectedRemainder, Max % 7);
        Assert.AreEqual(Tiny, Tiny % 7);

        Assert.AreEqual(Max, BigDecimal.Round(Max, 2));
        Assert.AreEqual(Max, BigDecimal.Floor(Max));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Truncate(Tiny));
        Assert.AreEqual(BigDecimal.One, BigDecimal.Ceiling(Tiny));
        Assert.AreEqual(double.PositiveInfinity, (double)Max);
        Assert.AreEqual(0d, (double)Tiny);
    }

    private static void CheckThrows(string name, Func<object> operation)
    {
        var stopwatch = Stopwatch.StartNew();
        Assert.ThrowsExactly<OverflowException>(() => operation(), name);
        stopwatch.Stop();

        Assert.IsTrue(stopwatch.ElapsedMilliseconds < MaxMillisecondsPerCase, $"{name} took {stopwatch.ElapsedMilliseconds} ms");
    }

    private static FieldInfo GetField(string name) => typeof(BigDecimal).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!;
}
