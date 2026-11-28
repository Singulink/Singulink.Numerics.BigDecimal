using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests <see cref="BigDecimal.Divide(BigDecimal, BigDecimal, int, RoundingMode)"/>, <see cref="BigDecimal.DivideExact(BigDecimal, BigDecimal)"/>, <see
/// cref="BigDecimal.TryDivideExact(BigDecimal, BigDecimal, out BigDecimal)"/> and the division operator against the exact rational quotient.
/// </summary>
[PrefixTestClass]
public class DivisionOracleTests
{
    private const int ExtremeValuesTimeout = 5000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void DivideRoundsCorrectly()
    {
        var generator = new Oracle.ValueGenerator(10);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 3000; i++)
        {
            var (m1, e1) = generator.NextParts(60, 30);
            var (m2, e2) = generator.NextParts(30, 30);

            if (m2.IsZero)
                m2 = generator.NextDigits(generator.Random.Next(1, 4));

            // Exact quotients, including ones that need more digits than the maximum extended precision.
            if (generator.Random.Next(4) is 0)
                m1 = m2 * generator.NextMantissa(30);

            int maxExtendedPrecision = generator.Random.Next(4) is 0 ? generator.Random.Next(1, 4) : generator.Random.Next(1, 60);
            var mode = Oracle.AllModes[generator.Random.Next(Oracle.AllModes.Length)];
            CheckDivide(failures, m1, e1, m2, e2, maxExtendedPrecision, mode, BigDecimal.Divide(new BigDecimal(m1, e1), new BigDecimal(m2, e2), maxExtendedPrecision, mode));
        }

        failures.AssertNone(3000);
    }

    [TestMethod]
    public void RepeatingDecimalsInAllModes()
    {
        var failures = new Oracle.Failures();
        (int Dividend, int Divisor)[] fractions = [(1, 3), (2, 3), (1, 7), (22, 7), (-1, 3), (-2, 3), (1, -6), (5, 6), (1, 9), (8, 9), (1, 11), (1, 12), (100, 7), (1, 3000), (2, 30000000)];

        foreach (var (dividend, divisor) in fractions)
        {
            foreach (var mode in Oracle.AllModes)
            {
                foreach (int precision in new[] { 1, 2, 5, 28, 50, 100 })
                {
                    var actual = BigDecimal.Divide(dividend, divisor, precision, mode);
                    var (m1, e1) = Oracle.Normalize(dividend, 0);
                    var (m2, e2) = Oracle.Normalize(divisor, 0);
                    CheckDivide(failures, m1, e1, m2, e2, precision, mode, actual);
                }
            }
        }

        failures.AssertNone(fractions.Length * Oracle.AllModes.Length * 6);

        // A few explicitly worked out values.
        Oracle.AssertValue(3333333333, -10, BigDecimal.Divide(1, 3, 10), "1 / 3");
        Oracle.AssertValue(6666666667, -10, BigDecimal.Divide(2, 3, 10), "2 / 3");
        Oracle.AssertValue(6666666666, -10, BigDecimal.Divide(2, 3, 10, RoundingMode.ToZero), "2 / 3 ToZero");
        Oracle.AssertValue(-6666666667, -10, BigDecimal.Divide(-2, 3, 10, RoundingMode.ToNegativeInfinity), "-2 / 3 ToNegativeInfinity");
        Oracle.AssertValue(-6666666666, -10, BigDecimal.Divide(-2, 3, 10, RoundingMode.ToPositiveInfinity), "-2 / 3 ToPositiveInfinity");
        Oracle.AssertValue(3333333333, -13, BigDecimal.Divide(1, 3000, 10), "1 / 3000");

        // One more significant digit than the precision if the significant digits of the dividend are at least those of the divisor.
        Assert.AreEqual("0.33333", BigDecimal.Divide(1, 3, 5).ToString(null, Invariant));
        Assert.AreEqual("0.66667", BigDecimal.Divide(2, 3, 5).ToString(null, Invariant));
        Assert.AreEqual("1.66667", BigDecimal.Divide(5, 3, 5).ToString(null, Invariant));
        Assert.AreEqual("3.3333", BigDecimal.Divide(10, 3, 5).ToString(null, Invariant));
        Assert.AreEqual("0.42857", BigDecimal.Divide(3, 7, 5).ToString(null, Invariant));
        Assert.AreEqual("1.28571", BigDecimal.Divide(9, 7, 5).ToString(null, Invariant));
    }

    [TestMethod]
    public void ExactDivision()
    {
        var generator = new Oracle.ValueGenerator(11);
        var failures = new Oracle.Failures();
        int exactCases = 0;

        for (int i = 0; i < 2000; i++)
        {
            var (m1, e1) = generator.NextParts(100, 30);
            var (m2, e2) = generator.NextParts(60, 30);

            if (m2.IsZero)
                m2 = BigInteger.MinusOne;

            switch (generator.Random.Next(3))
            {
                case 0:
                    // Divisor made of powers of 2 and 5 (exact) or times a factor that the dividend does not have.
                    m2 = BigInteger.Pow(2, generator.Random.Next(0, 120)) * BigInteger.Pow(5, generator.Random.Next(0, 60)) * (generator.Random.Next(2) is 0 ? 1 : -1);
                    break;
                case 1:
                    m1 = m2 * generator.NextMantissa(40) * BigInteger.Pow(2, generator.Random.Next(0, 10));
                    m2 *= BigInteger.Pow(5, generator.Random.Next(0, 10));
                    break;
            }

            var dividend = new BigDecimal(m1, e1);
            var divisor = new BigDecimal(m2, e2);
            string context = $"{dividend.ToString("R", Invariant)} / {divisor.ToString("R", Invariant)}";
            var exact = ExactQuotient(m1, e1, m2, e2);

            Assert.AreEqual(exact.HasValue, BigDecimal.TryDivideExact(dividend, divisor, out var result), context);

            if (exact is { } value)
            {
                exactCases++;
                Oracle.AssertValue(value.Mantissa, value.Exponent, result, context);
                Oracle.AssertValue(value.Mantissa, value.Exponent, BigDecimal.DivideExact(dividend, divisor), context);
                Oracle.AssertValue(value.Mantissa, value.Exponent, dividend / divisor, context);
                Assert.AreEqual(dividend, result * divisor, context);
            }
            else
            {
                Assert.AreEqual(BigDecimal.Zero, result, context);
                Assert.ThrowsExactly<ArithmeticException>(() => BigDecimal.DivideExact(dividend, divisor), context);

                // The operator falls back to Divide with the maximum extended division precision, which is checked against the oracle separately.
                var quotient = dividend / divisor;
                CheckDivide(failures, m1, e1, m2, e2, BigDecimal.MaxExtendedDivisionPrecision, RoundingMode.MidpointToEven, quotient);
                Assert.AreEqual(BigDecimal.Divide(dividend, divisor, BigDecimal.MaxExtendedDivisionPrecision), quotient, context);
            }
        }

        // Both outcomes must actually occur.
        failures.AssertNone(200);
        Assert.IsTrue(exactCases >= 200, $"only {exactCases} exact quotients");
    }

    [TestMethod]
    public void OperatorUsesMaxExtendedPrecisionForRepeatingDecimals()
    {
        var failures = new Oracle.Failures();
        var generator = new Oracle.ValueGenerator(12);

        for (int i = 0; i < 500; i++)
        {
            var (m1, e1) = generator.NextParts(80, 20);
            var m2 = generator.NextDigits(generator.Random.Next(1, 70)) * 3;
            int e2 = generator.Random.Next(-20, 21);

            if (ExactQuotient(m1, e1, m2, e2) is not null)
                continue;

            CheckDivide(failures, m1, e1, m2, e2, BigDecimal.MaxExtendedDivisionPrecision, RoundingMode.MidpointToEven, new BigDecimal(m1, e1) / new BigDecimal(m2, e2));
        }

        failures.AssertNone(200);
        Oracle.AssertValue((Oracle.Pow10(50) - 1) / 3, -50, (BigDecimal)1 / 3, "1 / 3");
    }

    [TestMethod]
    public void DivisionByZero()
    {
        foreach (var dividend in new BigDecimal[] { 0, 1, -1, BigDecimal.Parse("1.5", Invariant), new BigDecimal(1, int.MaxValue), new BigDecimal(1, int.MinValue) })
        {
            foreach (var zero in new[] { BigDecimal.Zero, default, (BigDecimal)0.0, BigDecimal.Parse("-0.00", Invariant) })
            {
                Assert.ThrowsExactly<DivideByZeroException>(() => dividend / zero);
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.Divide(dividend, zero, 10));
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.Divide(dividend, zero, 10, RoundingMode.AwayFromZero));
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideExact(dividend, zero));
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.TryDivideExact(dividend, zero, out _));
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideRounded(dividend, zero, 2));
            }
        }
    }

    [TestMethod]
    public void InvalidArguments()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 3, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 3, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 3, int.MinValue));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 3, 5, (RoundingMode)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 3, 5, (RoundingMode)Oracle.AllModes.Length));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void TinyAndHugeOperands()
    {
        var tiny = new BigDecimal(1, -1000000000);
        var huge = new BigDecimal(1, 1000000000);

        Oracle.AssertValue(33333, -1000000005, BigDecimal.Divide(tiny, 3, 5), "Divide(1E-1000000000, 3, 5)");
        Oracle.AssertValue(33333, 999999995, BigDecimal.Divide(huge, 3, 5), "Divide(1E1000000000, 3, 5)");
        Oracle.AssertValue(33333, -2000000005, BigDecimal.Divide(tiny, new BigDecimal(3, 1000000000), 5), "Divide(1E-1000000000, 3E1000000000, 5)");
        Oracle.AssertValue(5, -1000000001, BigDecimal.DivideExact(tiny, 2), "DivideExact(1E-1000000000, 2)");
        Oracle.AssertValue(5, 1999999999, BigDecimal.DivideExact(huge, new BigDecimal(2, -1000000000)), "DivideExact(1E1000000000, 2E-1000000000)");
        Oracle.AssertValue(1, -2000000000, tiny / huge, "1E-1000000000 / 1E1000000000");
        Oracle.AssertValue(1, 2000000000, huge / tiny, "1E1000000000 / 1E-1000000000");
        Assert.IsFalse(BigDecimal.TryDivideExact(tiny, 3, out _));

        // Results that cannot be represented.
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Divide(new BigDecimal(1, int.MinValue), huge, 5));
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(1, int.MaxValue) / tiny);
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideExact(new BigDecimal(1, int.MinValue), 2));
    }

    /// <summary>
    /// Checks a Divide result. With P being the largest of the dividend precision, the divisor precision and the maximum extended precision, the result
    /// must be the exact quotient correctly rounded (with the given mode) to P + 1 significant digits if the significant digits of the dividend are at
    /// least those of the divisor, and to P significant digits otherwise, as documented. No other result is accepted: in particular no double rounding and
    /// no truncation where rounding is requested.
    /// </summary>
    private static void CheckDivide(Oracle.Failures failures, BigInteger m1, int e1, BigInteger m2, int e2, int maxExtendedPrecision, RoundingMode mode, BigDecimal actual)
    {
        var (am, ae) = Oracle.Decompose(actual);

        if (m1.IsZero)
        {
            failures.Check(am.IsZero, () => $"0 / {m2}E{e2}: expected 0, actual {actual}");
            return;
        }

        var (nm1, ne1) = Oracle.Normalize(m1, e1);
        var (nm2, ne2) = Oracle.Normalize(m2, e2);
        int digits1 = Oracle.DigitCount(nm1);
        int digits2 = Oracle.DigitCount(nm2);
        int precision = Math.Max(maxExtendedPrecision, Math.Max(digits1, digits2));

        // The significant digits are compared with the decimal point after the first digit of both values, i.e. |nm1| / 10^digits1 >= |nm2| / 10^digits2.
        if (BigInteger.Abs(nm1) * BigInteger.Pow(10, digits2) >= BigInteger.Abs(nm2) * BigInteger.Pow(10, digits1))
            precision++;

        var expected = RoundQuotientToPrecision(nm1, ne1, nm2, ne2, precision, mode);

        failures.Check(
            expected.Mantissa == am && expected.Exponent == ae,
            () => $"Divide({Oracle.ToRoundTripString(m1, e1)}, {Oracle.ToRoundTripString(m2, e2)}, {maxExtendedPrecision}, {mode}): expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {actual.ToString("R", Invariant)}");
    }

    /// <summary>
    /// Rounds the exact quotient (m1 * 10^e1) / (m2 * 10^e2) to the given number of significant digits.
    /// </summary>
    internal static (BigInteger Mantissa, int Exponent) RoundQuotientToPrecision(BigInteger m1, int e1, BigInteger m2, int e2, int precision, RoundingMode mode)
    {
        // The quotient of the mantissas is in (10^(d1 - d2 - 1), 10^(d1 - d2 + 1)), so find its leading digit position exactly.
        int d1 = Oracle.DigitCount(m1);
        int d2 = Oracle.DigitCount(m2);
        int magnitude = d1 - d2; // 10^(magnitude - 1) <= |m1 / m2| < 10^(magnitude + 1)

        if (Oracle.Compare(BigInteger.Abs(m1), 0, BigInteger.Abs(m2), magnitude) >= 0)
            magnitude++;

        // Now 10^(magnitude - 1) <= |m1 / m2| < 10^magnitude, so scale to precision digits before the decimal point.
        int shift = precision - magnitude;
        var numerator = shift >= 0 ? m1 * Oracle.Pow10(shift) : m1;
        var denominator = shift < 0 ? m2 * Oracle.Pow10(-shift) : m2;
        var rounded = Oracle.RoundQuotient(numerator, denominator, mode);

        return Oracle.Normalize(rounded, (long)e1 - e2 - shift);
    }

    /// <summary>
    /// Gets the exact quotient if it has a finite decimal expansion, i.e. the reduced denominator only has the prime factors 2 and 5.
    /// </summary>
    private static (BigInteger Mantissa, int Exponent)? ExactQuotient(BigInteger m1, int e1, BigInteger m2, int e2)
    {
        if (m1.IsZero)
            return (BigInteger.Zero, 0);

        var gcd = BigInteger.GreatestCommonDivisor(m1, m2);
        var numerator = m1 / gcd;
        var denominator = m2 / gcd;

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        int twos = 0;
        int fives = 0;

        while (denominator.IsEven)
        {
            denominator /= 2;
            twos++;
        }

        while ((denominator % 5).IsZero)
        {
            denominator /= 5;
            fives++;
        }

        if (!denominator.IsOne)
            return null;

        // numerator / (2^twos * 5^fives) = numerator * 2^(n - twos) * 5^(n - fives) / 10^n
        int n = Math.Max(twos, fives);
        var mantissa = numerator * BigInteger.Pow(2, n - twos) * BigInteger.Pow(5, n - fives);

        return Oracle.Normalize(mantissa, (long)e1 - e2 - n);
    }
}
