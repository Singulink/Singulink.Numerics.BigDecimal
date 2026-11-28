using System;
using System.Globalization;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that <see cref="BigDecimal.DivideToPrecision(BigDecimal, BigDecimal, int, RoundingMode)"/> rounds the exact quotient once, from the true remainder,
/// to the requested number of significant digits, independently of the precisions of the operands.
/// </summary>
[PrefixTestClass]
public class DivideToPrecisionTests
{
    private const int Limit = 646456974;

    private const int ExtremeValuesTimeout = 10000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void RoundsCorrectly()
    {
        var generator = new Oracle.ValueGenerator(41);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 1200; i++)
        {
            var (m1, e1) = generator.NextParts(300, 60);
            var (m2, e2) = generator.NextParts(200, 60);

            if (m2.IsZero)
                m2 = generator.NextDigits(generator.Random.Next(1, 4)) * (generator.Random.Next(2) is 0 ? 1 : -1);

            // Exact quotients, including ones with more digits than the precision.
            if (generator.Random.Next(5) is 0)
                m1 = m2 * generator.NextMantissa(30);

            int digits = Math.Max(Oracle.DigitCount(m1), Oracle.DigitCount(m2));
            int precision = generator.Random.Next(4) switch {
                0 => generator.Random.Next(1, 4),
                1 => generator.Random.Next(1, digits + 1),
                2 => generator.Random.Next(digits, digits + 30),
                _ => generator.Random.Next(1, 400),
            };

            var dividend = new BigDecimal(m1, e1);
            var divisor = new BigDecimal(m2, e2);

            foreach (var mode in Oracle.AllModes)
                Check(failures, m1, e1, m2, e2, precision, mode, BigDecimal.DivideToPrecision(dividend, divisor, precision, mode));
        }

        failures.AssertNone(1200 * Oracle.AllModes.Length);
    }

    [TestMethod]
    public void RoundsSmallOperandsCorrectly()
    {
        // Every small fraction at low precisions, where the quotient of the mantissas has either as many digits as the precision or one more before the
        // shift is chosen, and where exact ties and carries are frequent.
        var failures = new Oracle.Failures();

        for (int a = -40; a <= 40; a++)
        {
            for (int b = -40; b <= 40; b++)
            {
                if (b is 0)
                    continue;

                for (int precision = 1; precision <= 4; precision++)
                {
                    foreach (var mode in Oracle.AllModes)
                        Check(failures, a, 0, b, 0, precision, mode, BigDecimal.DivideToPrecision(a, b, precision, mode));
                }
            }
        }

        failures.AssertNone(81 * 80 * 4 * Oracle.AllModes.Length);
    }

    /// <summary>
    /// Checks exact ties, given as the quotient and the two candidates it lies halfway between, for every mode and every combination of signs. The expected
    /// results are chosen from the candidates by the definition of each mode, without the oracle.
    /// </summary>
    [TestMethod]
    [DataRow("1", "8", 2, "0.12", "0.13", DisplayName = "1 / 8 at 2: even kept digit, quotient of the mantissas below 1")]
    [DataRow("3", "8", 2, "0.37", "0.38", DisplayName = "3 / 8 at 2: odd kept digit, quotient of the mantissas below 1")]
    [DataRow("5", "2", 1, "2", "3", DisplayName = "5 / 2 at 1: even kept digit, leading digits of the dividend not below the divisor")]
    [DataRow("15", "2", 1, "7", "8", DisplayName = "15 / 2 at 1: odd kept digit, two digit dividend")]
    [DataRow("25", "2", 2, "12", "13", DisplayName = "25 / 2 at 2")]
    [DataRow("35", "2", 2, "17", "18", DisplayName = "35 / 2 at 2")]
    [DataRow("1", "16", 2, "0.062", "0.063", DisplayName = "1 / 16 at 2")]
    [DataRow("1", "0.8", 2, "1.2", "1.3", DisplayName = "1 / 0.8 at 2")]
    [DataRow("7", "0.16", 3, "43.7", "43.8", DisplayName = "7 / 0.16 at 3")]
    [DataRow("99995", "10", 4, "9999", "10000", DisplayName = "99995 / 10 at 4: odd kept digit with a carry")]
    [DataRow("0.99985", "1", 4, "0.9998", "0.9999", DisplayName = "0.99985 / 1 at 4: divisor of one")]
    [DataRow("12345", "1000", 4, "12.34", "12.35", DisplayName = "12345 / 1000 at 4: power of ten divisor")]
    [DataRow("1", "4E-30", 1, "2E29", "3E29", DisplayName = "1 / 4E-30 at 1")]
    [DataRow("10000000000000000000000000000000000000005", "10", 40, "1000000000000000000000000000000000000000", "1000000000000000000000000000000000000001", DisplayName = "(10^40 + 5) / 10 at 40")]
    [DataRow("123456789", "2", 8, "61728394", "61728395", DisplayName = "123456789 / 2 at 8: precision below the digits of the dividend")]
    [DataRow("123456789", "8", 10, "15432098.62", "15432098.63", DisplayName = "123456789 / 8 at 10: precision above the digits of the operands")]
    [DataRow("123456789", "8E-5", 10, "1543209862E3", "1543209863E3", DisplayName = "123456789 / 8E-5 at 10")]
    [DataRow("1", "32", 3, "0.0312", "0.0313", DisplayName = "1 / 32 at 3")]
    public void ExactTies(string dividend, string divisor, int precision, string lower, string upper)
    {
        var x = ExactDecimal.Parse(dividend).ToBigDecimal();
        var y = ExactDecimal.Parse(divisor).ToBigDecimal();
        var low = ExactDecimal.Parse(lower).ToBigDecimal();
        var high = ExactDecimal.Parse(upper).ToBigDecimal();

        // The quotient really is the midpoint of the candidates.
        Assert.AreEqual(ExactDecimal.Midpoint(ExactDecimal.Of(low), ExactDecimal.Of(high)) * ExactDecimal.Of(y), ExactDecimal.Of(x));

        foreach (var mode in Oracle.AllModes)
        {
            var positive = mode switch {
                RoundingMode.ToZero or RoundingMode.ToNegativeInfinity or RoundingMode.MidpointToZero or RoundingMode.MidpointToNegativeInfinity => low,
                RoundingMode.AwayFromZero or RoundingMode.ToPositiveInfinity or RoundingMode.MidpointAwayFromZero or RoundingMode.MidpointToPositiveInfinity => high,
                _ => KeptDigitIsEven(low, precision) ? low : high,
            };

            var negative = mode switch {
                RoundingMode.ToZero or RoundingMode.ToPositiveInfinity or RoundingMode.MidpointToZero or RoundingMode.MidpointToPositiveInfinity => -low,
                RoundingMode.AwayFromZero or RoundingMode.ToNegativeInfinity or RoundingMode.MidpointAwayFromZero or RoundingMode.MidpointToNegativeInfinity => -high,
                _ => KeptDigitIsEven(low, precision) ? -low : -high,
            };

            string context = $"{dividend} / {divisor} at {precision}, {mode}";
            Oracle.AssertValue(positive, BigDecimal.DivideToPrecision(x, y, precision, mode), context);
            Oracle.AssertValue(negative, BigDecimal.DivideToPrecision(-x, y, precision, mode), "-" + context);
            Oracle.AssertValue(negative, BigDecimal.DivideToPrecision(x, -y, precision, mode), context + " (negative divisor)");
            Oracle.AssertValue(positive, BigDecimal.DivideToPrecision(-x, -y, precision, mode), "-" + context + " (negative divisor)");
        }
    }

    [TestMethod]
    public void Carries()
    {
        // 9999.9 rounds up to 10000 (one significant digit after normalization) and 9.9996 to 10.
        Assert.AreEqual("10000", BigDecimal.DivideToPrecision(99999, 10, 4).ToString(null, Invariant));
        Assert.AreEqual("9999", BigDecimal.DivideToPrecision(99999, 10, 4, RoundingMode.ToZero).ToString(null, Invariant));
        Assert.AreEqual("-10000", BigDecimal.DivideToPrecision(-99999, 10, 4).ToString(null, Invariant));
        Assert.AreEqual("-9999", BigDecimal.DivideToPrecision(-99999, 10, 4, RoundingMode.ToPositiveInfinity).ToString(null, Invariant));
        Assert.AreEqual("10", BigDecimal.DivideToPrecision(Value("9.9996"), 1, 4).ToString(null, Invariant));
        Assert.AreEqual("9.999", BigDecimal.DivideToPrecision(Value("9.9996"), 1, 4, RoundingMode.ToZero).ToString(null, Invariant));
        Assert.AreEqual("10", BigDecimal.DivideToPrecision(Value("9.9996"), 1, 4, RoundingMode.MidpointToEven).ToString(null, Invariant));
        Oracle.AssertValue(1, 0, BigDecimal.DivideToPrecision(Value("9.9996"), 10, 4), "9.9996 / 10 at 4");
        Oracle.AssertValue(1, 4, BigDecimal.DivideToPrecision(9999, 1, 3, RoundingMode.AwayFromZero), "9999 / 1 at 3");
        Oracle.AssertValue(999, 1, BigDecimal.DivideToPrecision(9999, 1, 3, RoundingMode.ToZero), "9999 / 1 at 3 ToZero");

        // 2 / 3 * 10^k just below a power of ten after rounding up, i.e. 0.999999... rounds to 1 at any precision below its length.
        var nines = (Oracle.Pow10(30) - 1) * 3;
        Oracle.AssertValue(1, 30, BigDecimal.DivideToPrecision(new BigDecimal(nines + 1, 0), 3, 29), "(3 * 10^30 - 2) / 3 at 29");
        Oracle.AssertValue(1, 1, BigDecimal.DivideToPrecision(Value("29.9999"), 3, 4), "29.9999 / 3 at 4");
        Oracle.AssertValue(9999, -3, BigDecimal.DivideToPrecision(Value("29.9999"), 3, 4, RoundingMode.ToZero), "29.9999 / 3 at 4 ToZero");
        Oracle.AssertValue(1, -2, BigDecimal.DivideToPrecision(1, Value("100.01"), 3), "1 / 100.01 at 3");
        Oracle.AssertValue(-1, -2, BigDecimal.DivideToPrecision(-1, Value("100.01"), 3, RoundingMode.ToNegativeInfinity), "-1 / 100.01 at 3");
        Oracle.AssertValue(-1, -2, BigDecimal.DivideToPrecision(-1, Value("100.01"), 4, RoundingMode.ToNegativeInfinity), "-1 / 100.01 at 4");
        Oracle.AssertValue(-9999, -6, BigDecimal.DivideToPrecision(-1, Value("100.01"), 4, RoundingMode.ToPositiveInfinity), "-1 / 100.01 at 4 ToPositiveInfinity");
    }

    [TestMethod]
    public void PrecisionIndependentOfOperands()
    {
        // Fewer digits than the dividend: 123456789 / 7 is 17636684.14..., so the divisor is scaled up instead of the dividend.
        Oracle.AssertValue(176, 5, BigDecimal.DivideToPrecision(123456789, 7, 3), "123456789 / 7 at 3");
        Oracle.AssertValue(2, 7, BigDecimal.DivideToPrecision(123456789, 7, 1), "123456789 / 7 at 1");
        Oracle.AssertValue(17636684, 0, BigDecimal.DivideToPrecision(123456789, 7, 8), "123456789 / 7 at 8");
        Oracle.AssertValue(1763668414, -2, BigDecimal.DivideToPrecision(123456789, 7, 10), "123456789 / 7 at 10");

        // A dividend with thousands of digits and a tiny precision.
        var big = Oracle.Pow10(3000) / 7;
        Oracle.AssertValue(14, 2998, BigDecimal.DivideToPrecision(new BigDecimal(big, 0), 1, 2), "10^3000 / 7 / 1 at 2");
        Oracle.AssertValue(5, 2999, BigDecimal.DivideToPrecision(new BigDecimal(big, 0), Value("0.3"), 1), "10^3000 / 7 / 0.3 at 1");

        // More digits than the exact result has.
        Oracle.AssertValue(25, -2, BigDecimal.DivideToPrecision(1, 4, 10), "1 / 4 at 10");
        Oracle.AssertValue(5, -1, BigDecimal.DivideToPrecision(1, 2, 1000), "1 / 2 at 1000");
        Oracle.AssertValue((Oracle.Pow10(300) - 1) / 3, -300, BigDecimal.DivideToPrecision(1, 3, 300), "1 / 3 at 300");
        Oracle.AssertValue(((Oracle.Pow10(300) - 1) / 3 * 2) + 1, -300, BigDecimal.DivideToPrecision(2, 3, 300), "2 / 3 at 300");
        Oracle.AssertValue(7, -1, BigDecimal.DivideToPrecision(2, 3, 1), "2 / 3 at 1");
        Oracle.AssertValue(66667, -5, BigDecimal.DivideToPrecision(2, 3, 5), "2 / 3 at 5");
        Oracle.AssertValue(16667, -4, BigDecimal.DivideToPrecision(5, 3, 5), "5 / 3 at 5");

        // Unlike Divide, operands with many digits do not raise the precision of the result.
        var x = new BigDecimal(BigInteger.Parse("12345678901234567890123456789", Invariant), -10);
        var y = new BigDecimal(BigInteger.Parse("98765432109876543210987654321", Invariant), -20);
        Assert.AreEqual(29, BigDecimal.Divide(x, y, 5).Precision);
        Oracle.AssertValue(125, 7, BigDecimal.DivideToPrecision(x, y, 3), "x / y at 3");
    }

    [TestMethod]
    public void SpecialOperands()
    {
        var failures = new Oracle.Failures();
        var generator = new Oracle.ValueGenerator(42);

        for (int i = 0; i < 300; i++)
        {
            var (m, e) = generator.NextParts(120, 40);

            if (m.IsZero)
                m = BigInteger.One;

            var value = new BigDecimal(m, e);
            int precision = generator.Random.Next(1, 140);

            foreach (var mode in Oracle.AllModes)
            {
                // Divisors of ±1 and powers of ten round the dividend to the precision, and a dividend equal to the divisor gives one.
                foreach (var (divisorMantissa, divisorExponent) in new (BigInteger, int)[] { (1, 0), (-1, 0), (1, 3), (-1, -7), (1, -40) })
                {
                    var result = BigDecimal.DivideToPrecision(value, new BigDecimal(divisorMantissa, divisorExponent), precision, mode);
                    Check(failures, m, e, divisorMantissa, divisorExponent, precision, mode, result);
                    var (rm, re) = Oracle.RoundToPrecision(m * divisorMantissa, e - divisorExponent, precision, mode);
                    failures.Check(Oracle.Decompose(result) == (rm, re), () => $"{value.ToString("R", Invariant)} / {divisorMantissa}E{divisorExponent} at {precision}, {mode}: {result.ToString("R", Invariant)}");
                }

                Oracle.AssertValue(1, 0, BigDecimal.DivideToPrecision(value, value, precision, mode), "x / x");
                Oracle.AssertValue(-1, 0, BigDecimal.DivideToPrecision(-value, value, precision, mode), "-x / x");

                // A power of ten dividend.
                Check(failures, 1, e, m, 0, precision, mode, BigDecimal.DivideToPrecision(new BigDecimal(1, e), new BigDecimal(m, 0), precision, mode));
            }
        }

        failures.AssertNone(300 * Oracle.AllModes.Length * 7);
    }

    [TestMethod]
    public void AvoidsDoubleRounding()
    {
        // 5 / 11 is 0.4545...: Divide at precision 2 gives 0.455 (one digit more since 5 is not below 1.1) and rounding that to 2 digits gives the wrong 0.46.
        Assert.AreEqual("0.455", BigDecimal.Divide(5, 11, 2).ToString(null, Invariant));
        Assert.AreEqual("0.46", BigDecimal.RoundToPrecision(BigDecimal.Divide(5, 11, 2), 2).ToString(null, Invariant));
        Assert.AreEqual("0.45", BigDecimal.DivideToPrecision(5, 11, 2).ToString(null, Invariant));

        // 1 / 22 is 0.04545...: Divide gives 0.045 (the divisor has two digits) and rounding that to 1 digit gives the wrong 0.04.
        Assert.AreEqual("0.045", BigDecimal.Divide(1, 22, 1).ToString(null, Invariant));
        Assert.AreEqual("0.04", BigDecimal.RoundToPrecision(BigDecimal.Divide(1, 22, 1), 1).ToString(null, Invariant));
        Assert.AreEqual("0.05", BigDecimal.DivideToPrecision(1, 22, 1).ToString(null, Invariant));

        // 3 / 55 is 0.05454...: the false midpoint 0.055 rounds away to 0.06 instead of 0.05.
        Assert.AreEqual("0.06", BigDecimal.RoundToPrecision(BigDecimal.Divide(3, 55, 1, RoundingMode.MidpointAwayFromZero), 1, RoundingMode.MidpointAwayFromZero).ToString(null, Invariant));
        Assert.AreEqual("0.05", BigDecimal.DivideToPrecision(3, 55, 1, RoundingMode.MidpointAwayFromZero).ToString(null, Invariant));
        Assert.AreEqual("-0.05", BigDecimal.DivideToPrecision(-3, 55, 1, RoundingMode.MidpointAwayFromZero).ToString(null, Invariant));
    }

    [TestMethod]
    public void MatchesDivideRounded()
    {
        // Rounding to precision significant digits is rounding to precision - 1 - e decimal places, with 10^e <= |quotient| < 10^(e + 1).
        var generator = new Oracle.ValueGenerator(43);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 800; i++)
        {
            var (m1, e1) = generator.NextParts(150, 40);
            var (m2, e2) = generator.NextParts(100, 40);

            if (m1.IsZero)
                m1 = BigInteger.MinusOne;

            if (m2.IsZero)
                m2 = 7;

            int precision = generator.Random.Next(1, 200);
            var mode = Oracle.AllModes[i % Oracle.AllModes.Length];
            var dividend = new BigDecimal(m1, e1);
            var divisor = new BigDecimal(m2, e2);

            int magnitude = Oracle.DigitCount(m1) - Oracle.DigitCount(m2) + e1 - e2;

            if (Oracle.Compare(BigInteger.Abs(m1), e1, BigInteger.Abs(m2), e2 + magnitude) < 0)
                magnitude--;

            var expected = BigDecimal.DivideRounded(dividend, divisor, precision - 1 - magnitude, mode);
            var actual = BigDecimal.DivideToPrecision(dividend, divisor, precision, mode);
            failures.Check(expected == actual, () => $"{dividend.ToString("R", Invariant)} / {divisor.ToString("R", Invariant)} at {precision}, {mode}: DivideRounded {expected.ToString("R", Invariant)}, DivideToPrecision {actual.ToString("R", Invariant)}");
        }

        failures.AssertNone(800);
    }

    [TestMethod]
    public void IgnoresStoredPrecisionErrors()
    {
        // The result must not depend on the stored digit counts of the operands being exact (see DigitCountMarginTests), including at the precisions where
        // the power of ten divisor shortcut does or does not apply.
        var generator = new Oracle.ValueGenerator(44);
        var failures = new Oracle.Failures();
        (int Dividend, int Divisor)[] countErrors = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1)];

        for (int i = 0; i < 300; i++)
        {
            var (m1, e1) = generator.NextParts(60, 20);
            var (m2, e2) = generator.NextParts(40, 20);

            if (m1.IsZero)
                m1 = 9;

            if (m2.IsZero || i % 5 is 0)
                m2 = i % 2 is 0 ? Oracle.Pow10(i % 4) : -BigInteger.One;

            var (nm1, ne1) = Oracle.Normalize(m1, e1);
            var (nm2, ne2) = Oracle.Normalize(m2, e2);
            int digits1 = Oracle.DigitCount(nm1);
            int precision = generator.Random.Next(3) is 0 ? digits1 + generator.Random.Next(-1, 2) : generator.Random.Next(1, 80);
            precision = Math.Max(precision, 1);
            var mode = Oracle.AllModes[i % Oracle.AllModes.Length];
            var expected = DivisionOracleTests.RoundQuotientToPrecision(nm1, ne1, nm2, ne2, precision, mode);

            foreach (var (dividendError, divisorError) in countErrors)
            {
                var dividend = Oracle.WithStoredPrecision(new BigDecimal(m1, e1), Math.Max(1, digits1 + dividendError));
                var divisor = Oracle.WithStoredPrecision(new BigDecimal(m2, e2), Math.Max(1, Oracle.DigitCount(nm2) + divisorError));
                var actual = Oracle.DecomposeIgnoringPrecision(BigDecimal.DivideToPrecision(dividend, divisor, precision, mode));
                failures.Check(actual == expected, () => $"{nm1}E{ne1} / {nm2}E{ne2} at {precision}, {mode} with count errors {dividendError}, {divisorError}: expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {Oracle.ToRoundTripString(actual.Mantissa, actual.Exponent)}");
            }
        }

        // Quotients that are a power of ten or next to one, with mantissas that do not fit in a ulong: the estimate is within its margin of an integer for
        // these (its error is far smaller than the distance of the quotient from the power of ten), so the exact search decides them, starting from the stored
        // counts. With the dividend count one too high and a quotient just below a power of ten, the search steps down twice.
        int nearPowerCases = 0;

        foreach (var b in new[] { Oracle.Pow10(25) + 7, Oracle.Pow10(40) - 3, (Oracle.Pow10(400) / 7) + 1, new BigInteger(13) })
        {
            foreach (int k in new[] { 0, 1, 3, 30 })
            {
                foreach (int j in new[] { -1, 0, 1 })
                {
                    var a = (b * Oracle.Pow10(k)) + j;

                    if (a.IsZero || (a % 10).IsZero || BigInteger.Max(a, b) <= ulong.MaxValue)
                        continue;

                    foreach (var (dividendError, divisorError) in countErrors)
                    {
                        foreach (var (m1, m2) in new[] { (a, b), (b, a) })
                        {
                            var expected = DivisionOracleTests.RoundQuotientToPrecision(m1, 0, m2, 0, 3, RoundingMode.ToZero);
                            var dividend = Oracle.WithStoredPrecision(new BigDecimal(m1, 0), Math.Max(1, Oracle.DigitCount(m1) + dividendError));
                            var divisor = Oracle.WithStoredPrecision(new BigDecimal(m2, 0), Math.Max(1, Oracle.DigitCount(m2) + divisorError));
                            var actual = Oracle.DecomposeIgnoringPrecision(BigDecimal.DivideToPrecision(dividend, divisor, 3, RoundingMode.ToZero));
                            failures.Check(actual == expected, () => $"{m1} / {m2} at 3 with count errors {dividendError}, {divisorError}: expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {Oracle.ToRoundTripString(actual.Mantissa, actual.Exponent)}");
                            Assert.AreEqual(ExactQuotientExponent(m1, m2), Invoke<long>("GetMantissaQuotientExponent", dividend, divisor), $"exponent of {m1} / {m2} with count errors {dividendError}, {divisorError}");
                            nearPowerCases++;
                        }
                    }
                }
            }
        }

        Assert.IsTrue(nearPowerCases >= 200, $"only {nearPowerCases} near power of ten cases");

        // Values just below a power of ten, which BigIntegerExtensions 2.4.1 counts one digit too many on .NET Framework.
        var nearPower = Oracle.Pow10(964) - 101;

        foreach (var mode in Oracle.AllModes)
        {
            foreach (int precision in new[] { 1, 3, 963, 964, 965 })
            {
                foreach (var (m1, m2) in new (BigInteger, BigInteger)[] { (nearPower, 1), (nearPower, 10), (nearPower, 3), (1, nearPower), (nearPower, nearPower - 1), (nearPower - 1, nearPower) })
                {
                    var expected = DivisionOracleTests.RoundQuotientToPrecision(m1, 0, m2, 0, precision, mode);
                    var actual = Oracle.DecomposeIgnoringPrecision(BigDecimal.DivideToPrecision(new BigDecimal(m1, 0), new BigDecimal(m2, 0), precision, mode));
                    failures.Check(actual == expected, () => $"10^964 - 101 case at {precision}, {mode}: expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {Oracle.ToRoundTripString(actual.Mantissa, actual.Exponent)}");
                }
            }
        }

        failures.AssertNone((300 * countErrors.Length) + 200 + (Oracle.AllModes.Length * 5 * 6));
    }

    [TestMethod]
    public void RoundsLargeOperandsCorrectly()
    {
        // Operands with more than 300 digits, whose decimal exponent of the quotient is estimated from the logs of both values instead of from their quotient.
        var generator = new Oracle.ValueGenerator(45);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 150; i++)
        {
            var m1 = generator.NextDigits(generator.Random.Next(i % 3 is 2 ? 1 : 301, 1500)) * (i % 2 is 0 ? 1 : -1);
            var m2 = generator.NextDigits(generator.Random.Next(i % 3 is 1 ? 1 : 301, 900));

            if (i % 5 is 0)
                m1 = (m2 * Oracle.Pow10(generator.Random.Next(0, 20))) + generator.Random.Next(-1, 2);

            int e1 = generator.Random.Next(-50, 51);
            int e2 = generator.Random.Next(-50, 51);
            int precision = generator.Random.Next(3) is 0 ? generator.Random.Next(1, 10) : generator.Random.Next(1, 1600);

            for (int j = 0; j < 3; j++)
            {
                var mode = Oracle.AllModes[(i + (j * 4)) % Oracle.AllModes.Length];
                Check(failures, m1, e1, m2, e2, precision, mode, BigDecimal.DivideToPrecision(new BigDecimal(m1, e1), new BigDecimal(m2, e2), precision, mode));
            }
        }

        failures.AssertNone(450);
    }

    /// <summary>
    /// Checks the decimal exponent of the quotient of the mantissas for quotients just above and just below powers of ten, where the floating-point estimate
    /// is too close to an integer to decide and the exact search decides, for both ways of estimating it (from the quotient of the values below 10^300 and from
    /// the logs of both values otherwise). Some of these estimates are on the wrong side of the integer, so a margin that is too small (or no exact search)
    /// gives a wrong exponent for them, which is checked to actually happen on the current runtime so that the test cannot silently become vacuous.
    /// </summary>
    [TestMethod]
    public void QuotientExponentNearPowersOfTen()
    {
        var failures = new Oracle.Failures();
        var estimator = GetMethod("Log10Estimate");
        int smallWrongEstimates = 0;
        int largeWrongEstimates = 0;
        int largeWrongNonIntegerEstimates = 0;

        foreach (int k in new[] { 20, 21, 25, 40, 100, 250, 300, 301, 302, 303, 350, 1000 })
        {
            for (int c = 1; c <= 60; c++)
            {
                if (c % 10 is 0)
                    continue;

                foreach (int j in new[] { -1, 1 })
                {
                    // c * 10^k + j is just above (j = 1) or just below (j = -1) c * 10^k, in both directions of the division.
                    var big = (c * Oracle.Pow10(k)) + j;
                    var small = new BigInteger(c);

                    foreach (var (a, b) in new[] { (big, small), (small, big) })
                    {
                        long exact = ExactQuotientExponent(a, b);
                        var actual = Invoke<long>("GetMantissaQuotientExponent", new BigDecimal(a, 0), new BigDecimal(b, 0));
                        failures.Check(actual == exact, () => $"exponent of {a} / {b}: expected {exact}, actual {actual}");

                        double estimate;

                        if (Oracle.DigitCount(a) <= 300 && Oracle.DigitCount(b) <= 300)
                        {
                            estimate = Math.Log10((double)a / (double)b);

                            if ((long)Math.Floor(estimate) != exact)
                                smallWrongEstimates++;
                        }
                        else
                        {
                            estimate = (double)estimator.Invoke(null, [a])! - (double)estimator.Invoke(null, [b])!;

                            if ((long)Math.Floor(estimate) != exact)
                            {
                                largeWrongEstimates++;

                                if (estimate != Math.Floor(estimate))
                                    largeWrongNonIntegerEstimates++;
                            }
                        }

                        if (k <= 302 && c % 7 is 1)
                        {
                            foreach (var mode in Oracle.AllModes)
                                Check(failures, a, 0, b, 0, 1 + (c % 5), mode, BigDecimal.DivideToPrecision(new BigDecimal(a, 0), new BigDecimal(b, 0), 1 + (c % 5), mode));
                        }
                    }
                }
            }
        }

        failures.AssertNone(1000);

        // The estimates that land on the wrong side of an integer exist for both ways of estimating, and for the logs of both values some are not exactly an
        // integer, so even a margin of zero would decide them wrongly.
        Assert.IsTrue(smallWrongEstimates > 0, "no estimate from the quotient of the values was on the wrong side of an integer");
        Assert.IsTrue(largeWrongEstimates > 0, "no estimate from the logs of the values was on the wrong side of an integer");
        Assert.IsTrue(largeWrongNonIntegerEstimates > 0, "no estimate from the logs of the values was on the wrong side of an integer without being one");

        // Quotients about 1E-3 away from a power of ten (about 4E-4 in log10), on both sides of it and for both ways of estimating, are decided by the estimate:
        // the margin is at most about 1E-7 here (the larger operand has at most 1010 digits), and each case is checked to be more than 1000 margins from an
        // integer on the current runtime, on both sides of the 300 digit boundary between the two ways of estimating.
        double marginFactor = (double)typeof(BigDecimal).GetField("QuotientExponentEstimateMargin", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        int estimatedCases = 0;

        foreach (int k in new[] { 20, 30, 150, 290, 291, 300, 320, 700, 1000 })
        {
            foreach (var factor in new[] { Oracle.Pow10(8) + Oracle.Pow10(5), Oracle.Pow10(8) - Oracle.Pow10(5), (Oracle.Pow10(9) * 3) + 7, (Oracle.Pow10(9) * 3) - 7 })
            {
                var a = (factor * Oracle.Pow10(k)) + 7;
                var b = Oracle.Pow10(8) + 9;

                foreach (var (x, y) in new[] { (a, b), (b, a) })
                {
                    Assert.AreEqual(ExactQuotientExponent(x, y), Invoke<long>("GetMantissaQuotientExponent", new BigDecimal(x, 0), new BigDecimal(y, 0)), $"exponent of {x} / {y}");

                    double estimate, m;

                    if (Oracle.DigitCount(x) <= 300 && Oracle.DigitCount(y) <= 300)
                    {
                        estimate = Math.Log10((double)x / (double)y);
                        m = Math.Abs(estimate);
                    }
                    else
                    {
                        double logX = (double)estimator.Invoke(null, [x])!;
                        double logY = (double)estimator.Invoke(null, [y])!;
                        estimate = logX - logY;
                        m = logX + logY;
                    }

                    double distance = Math.Min(estimate - Math.Floor(estimate), Math.Ceiling(estimate) - estimate);
                    Assert.IsTrue(distance > 1000 * marginFactor * (1 + m), $"estimate for {Oracle.DigitCount(x)} / {Oracle.DigitCount(y)} digits is only {distance:R} from an integer");
                    estimatedCases++;
                }
            }
        }

        Assert.AreEqual(9 * 4 * 2, estimatedCases);
    }

    [TestMethod]
    public void QuotientExponentOfSmallMantissas()
    {
        // Mantissas that fit in a ulong are decided by exact integer arithmetic.
        var generator = new Oracle.ValueGenerator(46);
        var failures = new Oracle.Failures();
        var values = new System.Collections.Generic.List<ulong> { 1, 2, 9, 11, 99, 101, ulong.MaxValue, ulong.MaxValue - 1, 18446744073709551557 };

        for (int k = 1; k <= 19; k++)
        {
            ulong power = (ulong)Oracle.Pow10(k);
            values.Add(power - 1);
            values.Add(power + 1);
            values.Add((power * 3) + 1);
            values.Add((power / 10 * 7) - 1);
        }

        for (int i = 0; i < 60; i++)
            values.Add((ulong)generator.NextDigits(generator.Random.Next(1, 20)));

        foreach (ulong a in values)
        {
            foreach (ulong b in values)
            {
                if (a % 10 is 0 || b % 10 is 0)
                    continue;

                long exact = ExactQuotientExponent(a, b);
                long actual = Invoke<long>("GetQuotientExponent", a, b);
                failures.Check(actual == exact, () => $"exponent of {a} / {b}: expected {exact}, actual {actual}");
            }
        }

        // Quotients that are exactly a power of ten and their neighbours.
        for (int d = 0; d <= 18; d++)
        {
            ulong power = (ulong)Oracle.Pow10(d);

            foreach (ulong b in new ulong[] { 1, 3, 7, 13, 99 })
            {
                if (b > ulong.MaxValue / power)
                    continue;

                foreach (int delta in new[] { -1, 0, 1 })
                {
                    ulong a = delta switch {
                        < 0 => (b * power) - 1,
                        0 => b * power,
                        _ => (b * power) + 1,
                    };

                    if (a is 0)
                        continue;

                    failures.Check(Invoke<long>("GetQuotientExponent", a, b) == ExactQuotientExponent(a, b), () => $"exponent of {a} / {b}");
                    failures.Check(Invoke<long>("GetQuotientExponent", b, a) == ExactQuotientExponent(b, a), () => $"exponent of {b} / {a}");
                }
            }
        }

        failures.AssertNone(10000);
    }

    [TestMethod]
    public void Log10EstimateIsAccurate()
    {
        // The documented bound of the estimate, against a reference from the leading 30 digits. The values include byte boundaries of the two's complement
        // representation (where the top byte is a sign byte), values just above a ulong, and powers of ten and their neighbours.
        var estimator = GetMethod("Log10Estimate");
        var generator = new Oracle.ValueGenerator(47);
        var failures = new Oracle.Failures();
        var values = new System.Collections.Generic.List<BigInteger> { 1, 2, 7, ulong.MaxValue, (BigInteger)ulong.MaxValue + 1, (BigInteger)ulong.MaxValue + 2 };

        for (int bits = 60; bits <= 4200; bits += bits < 200 ? 1 : 97)
        {
            values.Add(BigInteger.One << bits);
            values.Add((BigInteger.One << bits) - 1);
            values.Add((BigInteger.One << bits) + 1);
            values.Add((BigInteger.One << bits) * 3 / 2);
        }

        foreach (int digits in new[] { 18, 19, 20, 21, 30, 100, 299, 300, 301, 308, 309, 310, 1000, 5000, 30000 })
        {
            values.Add(Oracle.Pow10(digits));
            values.Add(Oracle.Pow10(digits) - 1);
            values.Add(Oracle.Pow10(digits) + 1);

            for (int i = 0; i < 10; i++)
                values.Add(generator.NextDigits(digits));
        }

        foreach (var value in values)
        {
            double expected = ReferenceLog10(value);
            double actual = (double)estimator.Invoke(null, [value])!;
            failures.Check(Math.Abs(actual - expected) <= 1E-14 * (1 + expected), () => $"log10 of a {Oracle.DigitCount(value)}-digit value: expected {expected:R}, actual {actual:R}");
        }

        failures.AssertNone(500);

        static double ReferenceLog10(BigInteger value)
        {
            int digits = Oracle.DigitCount(value);
            return digits <= 30 ? Math.Log10((double)value) : digits - 30 + Math.Log10((double)(value / Oracle.Pow10(digits - 30)));
        }
    }

    [TestMethod]
    public void ZeroOperandsAndInvalidArguments()
    {
        foreach (var mode in Oracle.AllModes)
        {
            Oracle.AssertValue(0, 0, BigDecimal.DivideToPrecision(0, 3, 5, mode), "0 / 3");
            Oracle.AssertValue(0, 0, BigDecimal.DivideToPrecision(BigDecimal.Zero, new BigDecimal(-7, int.MinValue), 1, mode), "0 / -7E-2147483648");
            Oracle.AssertValue(0, 0, BigDecimal.DivideToPrecision(default, new BigDecimal(1, int.MaxValue), int.MaxValue, mode), "0 / 1E2147483647 at int.MaxValue");
        }

        foreach (var dividend in new BigDecimal[] { 0, 1, -1, Value("1.5"), new BigDecimal(1, int.MaxValue), new BigDecimal(1, int.MinValue) })
        {
            foreach (var zero in new[] { BigDecimal.Zero, default, (BigDecimal)0.0, Value("-0.00") })
            {
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideToPrecision(dividend, zero, 10));
                Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.DivideToPrecision(dividend, zero, int.MaxValue, RoundingMode.AwayFromZero));
            }
        }

        foreach (int precision in new[] { 0, -1, int.MinValue })
        {
            Assert.AreEqual("precision", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(1, 3, precision)).ParamName);

            // The precision is checked first, like the maximum extended precision of Divide.
            Assert.AreEqual("precision", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(1, 0, precision)).ParamName);
            Assert.AreEqual("precision", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(0, 3, precision)).ParamName);
            Assert.AreEqual("precision", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(1, 3, precision, (RoundingMode)(-1))).ParamName);
        }

        // An undefined mode is rejected like by Divide and DivideRounded, before the divisor and dividend are looked at.
        foreach (var mode in new[] { (RoundingMode)(-1), (RoundingMode)Oracle.AllModes.Length, (RoundingMode)int.MaxValue })
        {
            Assert.AreEqual("mode", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(1, 3, 5, mode)).ParamName);
            Assert.AreEqual("mode", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(1, 0, 5, mode)).ParamName);
            Assert.AreEqual("mode", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.DivideToPrecision(0, 3, 5, mode)).ParamName);
            Assert.AreEqual("mode", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Divide(1, 0, 5, mode)).ParamName);
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void ExtremeExponents()
    {
        const long MinE = int.MinValue;
        const long MaxE = int.MaxValue;
        var max = new BigDecimal(9, int.MaxValue);
        var min = new BigDecimal(1, int.MinValue);

        var cases = new (string Name, Func<BigDecimal> Operation, (BigInteger Mantissa, long Exponent)? Expected)[] {
            // 9 / 7 is 1.285714...
            ("9E2147483647 / 7 at 5", () => BigDecimal.DivideToPrecision(max, 7, 5), (12857, MaxE - 4)),
            ("9E2147483647 / 3 at 5", () => BigDecimal.DivideToPrecision(max, 3, 5), (3, MaxE)),
            ("9E2147483647 / 10 at 5", () => BigDecimal.DivideToPrecision(max, 10, 5), (9, MaxE - 1)),
            ("9E2147483647 / 7 at 60", () => BigDecimal.DivideToPrecision(max, 7, 60), (DivisionOracleTests.RoundQuotientToPrecision(9, 0, 7, 0, 60, RoundingMode.MidpointToEven).Mantissa, MaxE - 59)),
            ("9E2147483647 / 0.3 at 10", () => BigDecimal.DivideToPrecision(max, Value("0.3"), 10), null),
            ("9E2147483647 / 0.1 at 1", () => BigDecimal.DivideToPrecision(max, Value("0.1"), 1), null),
            ("9E2147483647 / 0.1 at 5", () => BigDecimal.DivideToPrecision(max, Value("0.1"), 5), null),
            ("9.5E2147483647 / 1 at 1 ToZero", () => BigDecimal.DivideToPrecision(new BigDecimal(95, int.MaxValue - 1), 1, 1, RoundingMode.ToZero), (9, MaxE)),
            ("9.5E2147483647 / 1 at 1", () => BigDecimal.DivideToPrecision(new BigDecimal(95, int.MaxValue - 1), 1, 1), null),
            ("9E2147483647 / 1E-2147483648 at 3", () => BigDecimal.DivideToPrecision(max, min, 3), null),
            ("1E-2147483648 / 9E2147483647 at 3", () => BigDecimal.DivideToPrecision(min, max, 3), null),
            ("1 / 1E-2147483648 at 1", () => BigDecimal.DivideToPrecision(1, min, 1), null),
            ("1 / 1E-2147483648 at 5", () => BigDecimal.DivideToPrecision(1, min, 5), null),
            ("1E-5 / 1E-2147483648 at 1", () => BigDecimal.DivideToPrecision(Value("1E-5"), min, 1), (1, MaxE - 4)),
            ("1E-5 / -1E-2147483648 at 3", () => BigDecimal.DivideToPrecision(Value("1E-5"), new BigDecimal(-1, int.MinValue), 3), (-1, MaxE - 4)),
            ("1.5E-5 / 1E-2147483648 at 1", () => BigDecimal.DivideToPrecision(Value("1.5E-5"), min, 1), (2, MaxE - 4)),

            // The scaled quotient has an exponent below the range, which its trailing zeros bring back into range.
            ("1E-2147483648 / 0.5 at 5", () => BigDecimal.DivideToPrecision(min, Value("0.5"), 5), (2, MinE)),
            ("4E-2147483648 / 2 at 3", () => BigDecimal.DivideToPrecision(new BigDecimal(4, int.MinValue), 2, 3), (2, MinE)),
            ("-1E-2147483646 / -8E-1 at 3", () => BigDecimal.DivideToPrecision(new BigDecimal(-1, -2147483646), Value("-8E-1"), 3), (125, MinE)),
            ("1005E-2147483648 / 1 at 3 ToZero", () => BigDecimal.DivideToPrecision(new BigDecimal(1005, int.MinValue), 1, 3, RoundingMode.ToZero), (1, MinE + 3)),
            ("-1E-2147483646 / -8E-1 at 2", () => BigDecimal.DivideToPrecision(new BigDecimal(-1, -2147483646), Value("-8E-1"), 2), (12, MinE + 1)),
            ("1E-2147483648 / 3 at 10", () => BigDecimal.DivideToPrecision(min, 3, 10), null),
            ("1E-2147483648 / 8 at 1", () => BigDecimal.DivideToPrecision(min, 8, 1), null),
            ("1E-2147483648 / 10 at 5", () => BigDecimal.DivideToPrecision(min, 10, 5), null),
            ("1E-2147483648 / 1E2147483647 at 1", () => BigDecimal.DivideToPrecision(min, new BigDecimal(1, int.MaxValue), 1), null),
            ("1E2147483647 / 1E2147483647 at 1", () => BigDecimal.DivideToPrecision(new BigDecimal(1, int.MaxValue), new BigDecimal(1, int.MaxValue), 1), (1, 0)),
            ("1E-2147483648 / 1E-2147483648 at 7", () => BigDecimal.DivideToPrecision(min, min, 7), (1, 0)),
            ("3E-2147483648 / 7E2147483647 at 2", () => BigDecimal.DivideToPrecision(new BigDecimal(3, int.MinValue), new BigDecimal(7, int.MaxValue), 2), null),
        };

        foreach (var (name, operation, expected) in cases)
        {
            if (expected is { } value)
                Oracle.AssertValue(value.Mantissa, value.Exponent, operation(), name);
            else
                Assert.ThrowsExactly<OverflowException>(() => operation(), name);
        }

        // The same as Divide and DivideRounded where those are defined to give the same value.
        Assert.AreEqual(BigDecimal.Divide(max, 3, 10), BigDecimal.DivideToPrecision(max, 3, 10));
        Assert.AreEqual(BigDecimal.Divide(new BigDecimal(4, int.MinValue), 2, 10), BigDecimal.DivideToPrecision(new BigDecimal(4, int.MinValue), 2, 10));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Divide(min, 3, 10));
        Assert.AreEqual(BigDecimal.DivideRounded(new BigDecimal(4, -int.MaxValue), 2, int.MaxValue), BigDecimal.DivideToPrecision(new BigDecimal(4, -int.MaxValue), 2, 1));
        Assert.AreEqual(BigDecimal.DivideRounded(max, 3, -int.MaxValue), BigDecimal.DivideToPrecision(max, 3, 1));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void DigitLimit()
    {
        // The scaled dividend mantissa has the dividend digits plus the shift, which is precision - 1 - e for 10^e <= |a / b| < 10^(e + 1) with the
        // mantissas a and b. The helper is called directly at the limit so that nothing is materialized.
        Assert.AreEqual(Limit - 1L, Shift(1, 3, Limit - 1));
        Assert.AreEqual(Limit - 1L, Shift(3, 1, Limit));
        Assert.AreEqual(Limit - 3L, Shift(new BigDecimal(123, 1), 7, Limit - 1));
        Assert.AreEqual(Limit - 2L, Shift(new BigDecimal(-12, -5), Value("0.3"), Limit - 1));

        // A quotient of the mantissas that is exactly a power of ten has that power's exponent, also when the stored count of the dividend is one digit too
        // low (the search then starts one below it).
        Assert.AreEqual(Limit - 2L, Shift(7, 7, Limit - 1));
        Assert.AreEqual(Limit - 6L, Shift(new BigDecimal(-123456, 5), new BigDecimal(123456, -5), Limit - 5));
        Assert.AreEqual(9L, Shift(Oracle.WithStoredPrecision(12, 1), 12, 10));
        Assert.AreEqual(9L, Shift(12, Oracle.WithStoredPrecision(12, 3), 10));

        // The same with mantissas that do not fit in a ulong, which the exact search decides.
        var wide = new BigDecimal(Oracle.Pow10(30) + 7, 0);
        Assert.AreEqual(9L, Shift(wide, wide, 10));
        Assert.AreEqual(9L, Shift(Oracle.WithStoredPrecision(wide, 30), wide, 10));
        Assert.AreEqual(9L, Shift(wide, Oracle.WithStoredPrecision(wide, 32), 10));
        Assert.AreEqual(9L, Shift(Oracle.WithStoredPrecision(wide, 32), wide, 10));
        Assert.AreEqual(9L, Shift(wide, Oracle.WithStoredPrecision(wide, 30), 10));
        Assert.AreEqual(Limit - 31L, Shift(wide, wide, Limit - 30));
        AssertTooManyDigits(wide, wide, Limit - 29);

        // The check before the search only rejects what the exact check would: with the dividend count one too low and the divisor count one too high, the
        // exact check sees exactly the limit here (41 / 2 has the exponent 1, so the shift is the precision minus 2, plus the stored dividend digit).
        Assert.AreEqual(Limit - 1L, Shift(Oracle.WithStoredPrecision(41, 1), Oracle.WithStoredPrecision(2, 2), Limit + 1));
        AssertTooManyDigits(Oracle.WithStoredPrecision(41, 1), Oracle.WithStoredPrecision(2, 2), Limit + 2);
        AssertTooManyDigits(1, 3, Limit);
        AssertTooManyDigits(3, 1, Limit + 1);
        AssertTooManyDigits(new BigDecimal(123, 1), 7, Limit);
        AssertTooManyDigits(1, 3, int.MaxValue);
        AssertTooManyDigits(new BigDecimal(1, int.MinValue), new BigDecimal(3, int.MaxValue), int.MaxValue);

        // A divisor with many digits makes the quotient of the mantissas small, so the shift is larger than the precision.
        var divisor = new BigDecimal(Oracle.Pow10(999) + 1, 0);
        Assert.AreEqual(Limit - 1L, Shift(1, divisor, Limit - 1000));
        AssertTooManyDigits(1, divisor, Limit - 999);

        // A precision far below the digits of the dividend scales the divisor up instead (a negative shift), which is not limited by the precision.
        var dividend = new BigDecimal(Oracle.Pow10(2000) / 7, 0);
        Assert.AreEqual(-1997L, Shift(dividend, 3, 2));
        Assert.AreEqual(-1999L, Shift(dividend, 1, 1));

        // The public method rejects the same operations up front. A power of ten divisor does not need any digits beyond the dividend, so the precision
        // does not matter for it.
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(1, 3, int.MaxValue));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(1, 3, Limit));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(-1, 4, int.MaxValue, RoundingMode.AwayFromZero));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(new BigDecimal(123, 1), 7, Limit));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(1, divisor, Limit - 999));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(new BigDecimal(1, int.MinValue), new BigDecimal(3, int.MaxValue), int.MaxValue));

        // Operands with many digits are rejected before the exponent of the quotient is determined.
        var many = new BigDecimal((Oracle.Pow10(100000) / 7) + 1, 0);
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(7, many, int.MaxValue));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(many, 7, int.MaxValue));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideToPrecision(many, many, int.MaxValue));
        Oracle.AssertValue(1, -1, BigDecimal.DivideToPrecision(1, 10, int.MaxValue), "1 / 10 at int.MaxValue");
        Oracle.AssertValue(-123, -3, BigDecimal.DivideToPrecision(Value("12.3"), new BigDecimal(-1, 2), Limit), "12.3 / -100 at the limit");
    }

    /// <summary>
    /// Checks a result against the exact quotient correctly rounded to the given number of significant digits.
    /// </summary>
    private static void Check(Oracle.Failures failures, BigInteger m1, int e1, BigInteger m2, int e2, int precision, RoundingMode mode, BigDecimal actual)
    {
        var (am, ae) = Oracle.Decompose(actual);

        if (m1.IsZero)
        {
            failures.Check(am.IsZero, () => $"0 / {m2}E{e2}: expected 0, actual {actual}");
            return;
        }

        var (nm1, ne1) = Oracle.Normalize(m1, e1);
        var (nm2, ne2) = Oracle.Normalize(m2, e2);
        var expected = DivisionOracleTests.RoundQuotientToPrecision(nm1, ne1, nm2, ne2, precision, mode);

        failures.Check(
            expected.Mantissa == am && expected.Exponent == ae && Oracle.DigitCount(am) <= precision,
            () => $"DivideToPrecision({Oracle.ToRoundTripString(m1, e1)}, {Oracle.ToRoundTripString(m2, e2)}, {precision}, {mode}): expected {Oracle.ToRoundTripString(expected.Mantissa, expected.Exponent)}, actual {actual.ToString("R", Invariant)}");
    }

    private static bool KeptDigitIsEven(BigDecimal lower, int precision)
    {
        // The kept digit of the lower candidate is its digit at the precision, counted from its first significant digit, which is the last digit of its
        // mantissa padded to the precision with trailing zeros.
        var (mantissa, _) = Oracle.Decompose(lower);
        int digits = Oracle.DigitCount(mantissa);
        return digits < precision || mantissa.IsEven;
    }

    /// <summary>
    /// Gets the integer e with 10^e &lt;= |a / b| &lt; 10^(e + 1) from exact digit counts and an exact comparison.
    /// </summary>
    private static long ExactQuotientExponent(BigInteger a, BigInteger b)
    {
        a = BigInteger.Abs(a);
        b = BigInteger.Abs(b);
        int d = Oracle.DigitCount(a) - Oracle.DigitCount(b);
        return Oracle.Compare(a, 0, b, d) >= 0 ? d : d - 1;
    }

    private static long Shift(BigDecimal dividend, BigDecimal divisor, int precision) => Invoke<long>("GetPrecisionDivisionShift", dividend, divisor, precision);

    private static void AssertTooManyDigits(BigDecimal dividend, BigDecimal divisor, int precision)
    {
        // The operands can have a forced stored precision, which the formatting of the library must not see, so the context is built from the fields.
        var (m1, e1) = Oracle.DecomposeIgnoringPrecision(dividend);
        var (m2, e2) = Oracle.DecomposeIgnoringPrecision(divisor);
        string context = $"GetPrecisionDivisionShift({Oracle.ToRoundTripString(m1, e1)}, {Oracle.ToRoundTripString(m2, e2)}, {precision})";
        Assert.ThrowsExactly<OverflowException>(() => Invoke<object>("GetPrecisionDivisionShift", dividend, divisor, precision), context);
    }

    private static MethodInfo GetMethod(string name)
    {
        return typeof(BigDecimal).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static) ?? throw new MissingMethodException(nameof(BigDecimal), name);
    }

    private static T Invoke<T>(string name, params object[] args)
    {
        var method = GetMethod(name);

        try
        {
            return (T)method.Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    /// <summary>
    /// Creates an operand from an invariant culture string without the library's parser.
    /// </summary>
    private static BigDecimal Value(string s) => ExactDecimal.Parse(s).ToBigDecimal();
}
