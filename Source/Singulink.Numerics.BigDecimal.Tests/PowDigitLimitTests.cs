using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the up-front decision of <see cref="BigDecimal.Pow(BigDecimal, int)"/> whether a power has more digits than the limit (646456974, see <see
/// cref="DigitLimitTests"/>) on powers whose digit counts are known exactly, without computing them: powers of ten by construction, and powers of 2, 3 and
/// numbers just above a power of ten from logarithms computed with <see cref="decimal"/> precision (28 digits).
/// </summary>
[PrefixTestClass]
public class PowDigitLimitTests
{
    private const long Limit = 646456974;

    private const int TestTimeout = 30000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // log10(2), log10(3) and ln(10) to 28 significant digits.
    private static readonly decimal Log10Of2 = 0.3010299956639811952137388947m;
    private static readonly decimal Log10Of3 = 0.4771212547196624372950279033m;
    private static readonly decimal Ln10 = 2.302585092994045684017991455m;

    private static readonly MethodInfo IsPowerTooLargeMethod = typeof(BigDecimal).GetMethod("IsPowerTooLarge", BindingFlags.NonPublic | BindingFlags.Static)!;

    [TestMethod]
    public void PowersOfTen()
    {
        // (10^k)^n has exactly k * n + 1 digits. 646456973 = 599 * 1079227.
        CheckDigits(BigInteger.Pow(10, 1), (int)Limit - 2, Limit - 1);
        CheckDigits(BigInteger.Pow(10, 1), (int)Limit - 1, Limit);
        CheckDigits(BigInteger.Pow(10, 1), (int)Limit, Limit + 1);
        CheckDigits(BigInteger.Pow(10, 2), 323228486, Limit - 1);
        CheckDigits(BigInteger.Pow(10, 2), 323228487, Limit + 1);
        CheckDigits(BigInteger.Pow(10, 599), 1079226, Limit - 599);
        CheckDigits(BigInteger.Pow(10, 599), 1079227, Limit);
        CheckDigits(BigInteger.Pow(10, 599), 1079228, Limit + 599);
        CheckDigits(-10, int.MaxValue, 1L + int.MaxValue);
    }

    [TestMethod]
    public void PowersOfTwoAndThree()
    {
        // The two reported cases: 2^2147483587 has one digit more than the limit and 3^1354911292 has two more.
        Assert.AreEqual(Limit + 1, DigitsOfPower(Log10Of2, 2147483587));
        Assert.AreEqual(Limit + 2, DigitsOfPower(Log10Of3, 1354911292));
        CheckDigits(2, 2147483587, Limit + 1);
        CheckDigits(-2, 2147483587, Limit + 1);
        CheckDigits(3, 1354911292, Limit + 2);
        CheckDigits(3, int.MaxValue, DigitsOfPower(Log10Of3, int.MaxValue));

        // The largest powers with one digit fewer than the limit, with exactly the limit and the smallest power with one digit more.
        foreach (var (mantissa, log10) in new (BigInteger, decimal)[] { (2, Log10Of2), (3, Log10Of3), (-3, Log10Of3) })
        {
            foreach (long digits in new[] { Limit - 1, Limit })
            {
                // The largest n with floor(n * log10(m)) + 1 == digits.
                int n = (int)Math.Floor(digits / log10);

                while (DigitsOfPower(log10, n) > digits)
                    n--;

                Assert.AreEqual(digits, DigitsOfPower(log10, n));
                Assert.AreEqual(digits + 1, DigitsOfPower(log10, n + 1));
                CheckDigits(mantissa, n, digits);
                CheckDigits(mantissa, n + 1, digits + 1);
            }
        }
    }

    [TestMethod]
    public void EstimatesNearTheLimit()
    {
        // m = 10^599 * (1 + t) has 600 digits, so the digit bounds of m^1079227 are 646456974 and 647536200 and only the estimate of
        // x = 1079227 * log10(m) = 646456973 + 1079227 * log10(1 + t) decides. These t put x about 0.0063 below and above the limit.
        foreach (var (scaled, scale, expectedDigits) in new (int, int, long)[] { (212, 8, Limit), (2147, 9, Limit + 1) })
        {
            decimal t = scaled / (decimal)Math.Pow(10, scale);
            decimal fraction = 1079227 * Log10OfOnePlus(t);

            // The cases are clear of the margin within which the estimate cannot decide (1E-4).
            Assert.IsTrue(expectedDigits == Limit ? fraction is > 0.99m and < 0.999m : fraction is > 1.001m and < 1.01m, fraction.ToString(Invariant));

            var mantissa = BigInteger.Pow(10, 599) + (scaled * BigInteger.Pow(10, 599 - scale));
            Assert.AreEqual(600, mantissa.ToString(Invariant).Length);
            CheckDigits(mantissa, 1079227, expectedDigits);
        }
    }

    [TestMethod]
    public void DigitBoundsDecideWithoutTheMantissa()
    {
        // n * p <= limit is never too large and n * (p - 1) + 1 > limit always is, whatever the mantissa (which is then not looked at).
        Assert.IsFalse(IsPowerTooLarge(BigInteger.One, 323228487, 2));
        Assert.IsTrue(IsPowerTooLarge(BigInteger.One, 323228488, 2));
        Assert.IsFalse(IsPowerTooLarge(BigInteger.One, (int)Limit, 1));
        Assert.IsTrue(IsPowerTooLarge(BigInteger.One, (int)Limit + 1, 1));
        Assert.IsTrue(IsPowerTooLarge(BigInteger.One, 2, (int)Limit));
        Assert.IsTrue(IsPowerTooLarge(BigInteger.One, int.MaxValue, int.MaxValue));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void PowThrowsJustAboveTheLimitWithoutComputing()
    {
        foreach (var (basis, exponent) in new (BigDecimal, int)[] { (2, 2147483587), (-3, 1354911292), (3, int.MaxValue), (new BigDecimal(5, -1), 2147483587) })
        {
            var stopwatch = Stopwatch.StartNew();
            Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Pow(basis, exponent), $"{basis.ToString("R", Invariant)}^{exponent}");
            Assert.IsTrue(stopwatch.ElapsedMilliseconds < 2000, $"took {stopwatch.ElapsedMilliseconds} ms");
        }

        // Powers of ten, one and zero never compute big mantissas.
        Assert.AreEqual(new BigDecimal(1, 2147483646), BigDecimal.Pow(new BigDecimal(1, 1), 2147483646));
        Assert.AreEqual(BigDecimal.MinusOne, BigDecimal.Pow(BigDecimal.MinusOne, int.MaxValue));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Pow(BigDecimal.Zero, int.MaxValue));
        Assert.AreEqual(new BigDecimal(1024, 0), BigDecimal.Pow(2, 10));
    }

    /// <summary>
    /// Checks the decision for |mantissa|^exponent, which has the given number of digits.
    /// </summary>
    private static void CheckDigits(BigInteger mantissa, int exponent, long digits)
    {
        int precision = BigInteger.Abs(mantissa).ToString(Invariant).Length;
        Assert.AreEqual(digits > Limit, IsPowerTooLarge(mantissa, precision, exponent), $"{mantissa}^{exponent} with {digits} digits");
    }

    private static bool IsPowerTooLarge(BigInteger mantissa, int precision, int exponent)
    {
        return (bool)IsPowerTooLargeMethod.Invoke(null, [mantissa, precision, exponent])!;
    }

    /// <summary>
    /// Gets the number of digits of m^n, floor(n * log10(m)) + 1, from log10(m) to 28 significant digits. The product has more than 18 correct digits
    /// after the decimal point, so its floor is exact unless the fraction is within 1E-17 of an integer (which is checked).
    /// </summary>
    private static long DigitsOfPower(decimal log10, long n)
    {
        decimal x = n * log10;
        decimal fraction = x - decimal.Floor(x);
        Assert.IsTrue(fraction is > 1E-17m and < 1 - 1E-17m, $"{x} is too close to an integer");

        return (long)decimal.Floor(x) + 1;
    }

    /// <summary>
    /// Gets log10(1 + t) for a small t from the series of ln(1 + t).
    /// </summary>
    private static decimal Log10OfOnePlus(decimal t)
    {
        decimal sum = 0;
        decimal power = t;

        for (int i = 1; i <= 8; i++)
        {
            sum += (i % 2 is 1 ? power : -power) / i;
            power *= t;
        }

        return sum / Ln10;
    }
}
