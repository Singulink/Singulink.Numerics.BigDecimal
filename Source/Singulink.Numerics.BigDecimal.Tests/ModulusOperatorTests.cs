using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests for the remainder operator, which must be exact and use truncated semantics (the sign of the dividend) like <see cref="decimal"/>, <see
/// cref="int"/> and <see cref="BigInteger"/>.
/// </summary>
[PrefixTestClass]
public class ModulusOperatorTests
{
    // These tests complete in milliseconds when no huge power of ten is built, so this only fails fast if that regresses.
    private const int ExtremeValuesTimeout = 5000;

    private const int RemainderCampaignSeed = 7890;

    private const int RemainderCampaignMaxDigits = 60;

    private const int RemainderCampaignPairs = 80000;

    private const int RemainderCampaignMinPerCategory = 1500;

    private static readonly int[] PowersOfTwo = [31, 32, 63, 64, 96];

    [TestMethod]
    public void TruncatedSignConvention()
    {
        AssertRemainder("7", "3", "1");
        AssertRemainder("-7", "3", "-1");
        AssertRemainder("7", "-3", "1");
        AssertRemainder("-7", "-3", "-1");

        AssertRemainder("7.5", "2", "1.5");
        AssertRemainder("-7.5", "2", "-1.5");
        AssertRemainder("7.5", "-2", "1.5");
        AssertRemainder("-7.5", "-2", "-1.5");

        AssertRemainder("5.25", "0.5", "0.25");
        AssertRemainder("-5.25", "0.5", "-0.25");
        AssertRemainder("1E10", "3E-5", "1E-5");
        AssertRemainder("-1E10", "3E-5", "-1E-5");
        AssertRemainder("0.0001", "0.00003", "0.00001");
        AssertRemainder("123.456", "0.1", "0.056");
        AssertRemainder("-123.456", "-0.1", "-0.056");
        AssertRemainder("1000", "0.3", "0.1");
    }

    [TestMethod]
    public void SpecialOperands()
    {
        // Zero dividend.
        AssertRemainder("0", "7", "0");
        AssertRemainder("0", "-0.001", "0");

        // Equal magnitudes and exact multiples.
        AssertRemainder("7", "7", "0");
        AssertRemainder("-7", "7", "0");
        AssertRemainder("1.5", "-1.5", "0");
        AssertRemainder("21", "7", "0");
        AssertRemainder("-2.1", "0.7", "0");
        AssertRemainder("1E50", "1E10", "0");
        AssertRemainder("1E50", "2.5E-30", "0");
        AssertRemainder("3", "1E-1000", "0");

        // Smaller magnitude dividends are returned unchanged.
        AssertRemainder("3", "7", "3");
        AssertRemainder("-3", "7", "-3");
        AssertRemainder("3", "-7", "3");
        AssertRemainder("0.999", "1", "0.999");
        AssertRemainder("-6.99999", "7", "-6.99999");
        AssertRemainder("123", "124", "123");
        AssertRemainder("1E-50", "3", "1E-50");

        // Divisors of one and powers of ten.
        AssertRemainder("123.456", "1", "0.456");
        AssertRemainder("-123.456", "1", "-0.456");
        AssertRemainder("123.456", "10", "3.456");
        AssertRemainder("123.456", "0.01", "0.006");
    }

    [TestMethod]
    public void PreviouslyWrongForLargeQuotients()
    {
        // The old implementation used a precision-limited division and produced 20, 2E10 and 1E50 for these.
        Oracle.AssertValue(6, 0, new BigDecimal(1, 51) % 7, "1E51 % 7");
        Oracle.AssertValue(1, 0, new BigDecimal(1, 60) % 7, "1E60 % 7");
        Oracle.AssertValue(1, 0, new BigDecimal(1, 100) % 3, "1E100 % 3");
        Oracle.AssertValue(-1, 0, new BigDecimal(-1, 100) % 3, "-1E100 % 3");

        // A quotient with far more digits than the extended division precision of the division operator.
        var digits = BigInteger.Parse("123456789012345678901234567890123456789012345678901234567890123456789123", CultureInfo.InvariantCulture);
        var left = new BigDecimal(digits, -3);
        var right = new BigDecimal(987, -2);
        Oracle.AssertValue(BigInteger.Remainder(digits, 9870), -3, left % right, "long quotient");
        AssertIdentity(left, right);
    }

    [TestMethod]
    public void DivisionByZeroThrows()
    {
        Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.One % BigDecimal.Zero);
        Assert.ThrowsExactly<DivideByZeroException>(() => BigDecimal.Zero % BigDecimal.Zero);
        Assert.ThrowsExactly<DivideByZeroException>(() => new BigDecimal(-1, 1000000000) % BigDecimal.Zero);
        Assert.ThrowsExactly<DivideByZeroException>(() => new BigDecimal(1, -1000000000) % BigDecimal.Zero);
    }

    [TestMethod]
    public void MatchesBigIntegerForIntegers()
    {
        var random = new Random(1234);
        int cases = 0;

        for (int i = 0; i < 6000; i++)
        {
            var a = RandomInteger(random, random.Next(1, 300));
            var b = RandomInteger(random, random.Next(1, i % 3 is 0 ? 300 : 40));

            // Trailing zeros (i.e. positive exponents) on either side.
            if (random.Next(4) is 0)
                a *= BigInteger.Pow(10, random.Next(1, 60));

            if (random.Next(4) is 0)
                b *= BigInteger.Pow(10, random.Next(1, 60));

            // Exact multiples, divisors of Â±1 and powers of ten, and values around 2^31, 2^63, 2^64 and 2^96.
            switch (random.Next(10))
            {
                case 0:
                    a = b * RandomInteger(random, random.Next(1, 50));
                    break;
                case 1:
                    b = BigInteger.Pow(10, random.Next(0, 40)) * (random.Next(2) is 0 ? 1 : -1);
                    break;
                case 2:
                    a = (BigInteger.One << PowersOfTwo[random.Next(PowersOfTwo.Length)]) + random.Next(-2, 3);
                    b = (BigInteger.One << PowersOfTwo[random.Next(PowersOfTwo.Length)]) + random.Next(-2, 3);
                    break;
            }

            var actual = new BigDecimal(a, 0) % new BigDecimal(b, 0);
            Oracle.AssertValue(BigInteger.Remainder(a, b), 0, actual, $"{a} % {b}");
            cases++;
        }

        Assert.AreEqual(6000, cases);
    }

#if NET
    // The .NET Framework decimal remainder is not exact (it rounds results with many digits), so it can't be used as an oracle there.
    [TestMethod]
    public void MatchesDecimal()
    {
        var random = new Random(5678);
        int cases = 0;

        for (int i = 0; i < 10000; i++)
        {
            decimal x = RandomDecimal(random);
            decimal y = RandomDecimal(random);

            if (y is 0)
                continue;

            if (random.Next(10) is 0)
                x = decimal.Negate(x);

            decimal expected;

            try
            {
                expected = x % y;
            }
            catch (OverflowException)
            {
                continue;
            }

            var (xMantissa, xExponent) = Oracle.DecomposeDecimal(x);
            var (yMantissa, yExponent) = Oracle.DecomposeDecimal(y);
            Oracle.AssertValue(expected, new BigDecimal(xMantissa, xExponent) % new BigDecimal(yMantissa, yExponent), $"{x} % {y}");
            cases++;
        }

        Assert.IsTrue(cases > 9000, $"only {cases} cases were compared");
    }
#endif

    [TestMethod]
    public void SatisfiesDefiningIdentity()
    {
        var random = new Random(9012);
        int cases = 0;

        for (int i = 0; i < 6000; i++)
        {
            int leftDigits = random.Next(1, 400);
            int rightDigits = random.Next(1, i % 4 is 0 ? 400 : 30);

            var left = new BigDecimal(RandomInteger(random, leftDigits), random.Next(-300, 300));
            var right = new BigDecimal(RandomInteger(random, rightDigits), random.Next(-300, 300));

            AssertIdentity(left, right);
            cases++;
        }

        Assert.AreEqual(6000, cases);
    }

    [TestMethod]
    public void SatisfiesDefiningIdentityWithFarApartExponents()
    {
        var random = new Random(3456);
        int cases = 0;

        for (int i = 0; i < 2000; i++)
        {
            var left = new BigDecimal(RandomInteger(random, random.Next(1, 100)), random.Next(-3000, 3000));
            var right = new BigDecimal(RandomInteger(random, random.Next(1, 20)), random.Next(-3000, 3000));

            AssertIdentity(left, right);
            cases++;
        }

        Assert.AreEqual(2000, cases);
    }

    /// <summary>
    /// Pairs biased toward the branch boundaries of the remainder operator (see <see cref="BoundaryPairGenerator"/>), including exponents at both ends of
    /// the exponent range, gaps that do not fit in an <see cref="int"/> and results that cannot be represented.
    /// </summary>
    [TestMethod]
    [Timeout(60000, CooperativeCancellation = false)]
    public void BoundaryPairs()
    {
        var generator = new BoundaryPairGenerator(RemainderCampaignSeed, RemainderCampaignMaxDigits);
        int overflows = 0;

        for (int i = 0; i < RemainderCampaignPairs; i++)
        {
            var (left, right, _, _, _, _, _) = generator.Next(allowZeroRight: false);

            if (AssertIdentity(left, right))
                overflows++;
        }

        Assert.AreEqual(RemainderCampaignPairs, generator.Pairs);
        generator.AssertCoverage(RemainderCampaignMinPerCategory);

        // Remainders with trailing zeros at the top of the exponent range: (b * q + r * 10^t) * 10^e % b * 10^e is r * 10^(e + t), which is unrepresentable
        // when e + t > int.MaxValue and just representable when e + t == int.MaxValue.
        var random = generator.Random;
        int atLimit = 0;

        for (int i = 0; i < 2000; i++)
        {
            var b = RandomInteger(random, random.Next(2, 30));

            if (BigInteger.Remainder(b, 10).IsZero)
                b += b.Sign;

            int t = random.Next(1, Oracle.DigitCount(b));
            var maxRemainder = BigInteger.Abs(b) / BigInteger.Pow(10, t);

            if (maxRemainder < 2)
                continue;

            var r = BigInteger.Pow(10, t) * (1 + (BigInteger.Abs(RandomInteger(random, random.Next(1, 20))) % (maxRemainder - 1)));
            var a = (BigInteger.Abs(b) * BigInteger.Abs(RandomInteger(random, random.Next(1, 20)))) + r;

            // The dividend must be normalized to have the intended exponent, so skip to another multiple of the divisor until it has no trailing zero.
            while (BigInteger.Remainder(a, 10).IsZero)
                a += BigInteger.Abs(b);

            int exponent = int.MaxValue - t + random.Next(-1, Math.Min(t, 3) + 1);

            if (random.Next(2) is 0)
                a = -a;

            if (AssertIdentity(new BigDecimal(a, exponent), new BigDecimal(b, exponent)))
                overflows++;
            else if ((long)exponent + t == int.MaxValue)
                atLimit++;
        }

        Assert.IsTrue(overflows >= 500, $"only {overflows} remainders were unrepresentable");
        Assert.IsTrue(atLimit >= 200, $"only {atLimit} remainders were at the largest exponent");
    }

    [TestMethod]
    public void BoundaryPairGeneratorCoversEveryCategory()
    {
        // The same generator configuration as BoundaryPairs, without the operator, so a coverage failure is reported on its own.
        var generator = new BoundaryPairGenerator(RemainderCampaignSeed, RemainderCampaignMaxDigits);

        for (int i = 0; i < RemainderCampaignPairs; i++)
            generator.Next(allowZeroRight: false);

        generator.AssertCoverage(RemainderCampaignMinPerCategory);
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void HugeExponentGaps()
    {
        // 10^6 == 1 (mod 7), so 10^k == 10^(k mod 6) (mod 7). Materializing 10^1000000000 would take minutes and gigabytes.
        var huge = new BigDecimal(1, 1000000000);
        Check(4, 0, huge, 7); // 10^4 mod 7 == 4
        Check(-4, 0, new BigDecimal(-1, 1000000000), 7);
        Check(4, 0, huge, -7);
        Check(5, -1, huge, new BigDecimal(7, -1)); // 0.1 * (10^1000000001 mod 7)
        Check(1, 0, huge, 3);
        Check(0, 0, huge, 2);
        Check(0, 0, new BigDecimal(1, int.MaxValue), new BigDecimal(1, int.MinValue));

        // Divisors far larger in magnitude than the dividend return the dividend.
        Check(7, 0, 7, huge);
        Check(-7, 0, -7, huge);
        Check(7, 0, 7, new BigDecimal(-1, 1000000000));
        Check(1, -1000000000, new BigDecimal(1, -1000000000), 3);
        Check(1, int.MinValue, new BigDecimal(1, int.MinValue), new BigDecimal(1, int.MaxValue));

        // Divisors with tiny exponents divide every dividend with a larger exponent exactly.
        Check(0, 0, 3, new BigDecimal(1, -1000000000));
        Check(0, 0, new BigDecimal(-35, -1), new BigDecimal(7, -1000000000));

        // Exponent gap that doesn't fit in an int: 123 * 10^(2^32 - 1) mod 7, where (2^32 - 1) mod 6 == 3 and 10^3 mod 7 == 6, so the result is 738 mod 7.
        Check(3, int.MinValue, new BigDecimal(123, int.MaxValue), new BigDecimal(7, int.MinValue));
        Check(-3, int.MinValue, new BigDecimal(-123, int.MaxValue), new BigDecimal(7, int.MinValue));

        // The same digits at the extremes of the exponent range.
        Check(1, int.MinValue, new BigDecimal(7, int.MinValue), new BigDecimal(3, int.MinValue));
        Check(1, int.MaxValue, new BigDecimal(7, int.MaxValue), new BigDecimal(3, int.MaxValue));

        // Checks the explicitly worked out result and the BigInteger oracle, which must agree with it.
        static void Check(BigInteger mantissa, int exponent, BigDecimal left, BigDecimal right)
        {
            Oracle.AssertValue(mantissa, exponent, left % right, $"{left:R} % {right:R}");
            AssertIdentity(left, right);
        }
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void UnrepresentableResultThrowsOverflow()
    {
        // 35E2147483647 % 25E2147483647 is 10E2147483647 == 1E2147483648, which has no representation, so it must throw instead of returning a wrong value.
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(35, int.MaxValue) % new BigDecimal(25, int.MaxValue));

        // More remainders whose normalized exponent is above int.MaxValue, with both signs, different exponents and an exponent gap that is not zero.
        (BigInteger Left, int LeftExponent, BigInteger Right, int RightExponent)[] unrepresentable = [
            (-35, int.MaxValue, 25, int.MaxValue),
            (35, int.MaxValue, -25, int.MaxValue),
            (27, int.MaxValue, 17, int.MaxValue), // 10E2147483647
            (1234567, int.MaxValue, 1234557, int.MaxValue), // 10E2147483647
            (111, int.MaxValue, 101, int.MaxValue - 1), // 1110 mod 101 = 100, so 100E2147483646
            (-111, int.MaxValue, 101, int.MaxValue - 1),
            (1011, int.MaxValue, 1001, int.MaxValue - 2), // 101100 mod 1001 = 1000, so 1000E2147483645
        ];

        foreach (var (l, le, r, re) in unrepresentable)
        {
            var left = new BigDecimal(l, le);
            var right = new BigDecimal(r, re);

            Assert.ThrowsExactly<OverflowException>(() => left % right, $"{l}E{le} % {r}E{re}");
            Assert.IsTrue(AssertIdentity(left, right), $"{l}E{le} % {r}E{re}");
        }

        // Results next to those that are representable, and results at the bottom of the exponent range, where the result exponent is at least the smaller
        // operand exponent so the result is always representable.
        (BigInteger Left, int LeftExponent, BigInteger Right, int RightExponent, BigInteger Mantissa, int Exponent)[] representable = [
            (34, int.MaxValue, 25, int.MaxValue, 9, int.MaxValue),
            (3, int.MaxValue, 29, int.MaxValue - 2, 1, int.MaxValue - 1), // 300 mod 29 = 10
            (7, int.MaxValue - 3, 9, int.MaxValue - 5, 7, int.MaxValue - 5), // 700 mod 9 = 7
            (35, int.MinValue, 25, int.MinValue, 1, int.MinValue + 1),
            (-35, int.MinValue, 25, int.MinValue, -1, int.MinValue + 1),
            (7, int.MinValue + 1, 3, int.MinValue, 1, int.MinValue), // 70 mod 3 = 1
            (123, int.MinValue + 5, 7, int.MinValue, 6, int.MinValue), // 123 * 10^5 mod 7 = 4 * 5 mod 7 = 6
            (1, int.MinValue, 3, int.MinValue + 2, 1, int.MinValue), // the dividend
            (5, int.MaxValue, 3, int.MinValue, 2, int.MinValue), // 10^k mod 3 = 1
            (-5, int.MaxValue, 7, int.MinValue, -2, int.MinValue), // 10^(2^32 - 1) mod 7 = 10^3 mod 7 = 6, and 5 * 6 mod 7 = 2
        ];

        foreach (var (l, le, r, re, m, e) in representable)
        {
            var left = new BigDecimal(l, le);
            var right = new BigDecimal(r, re);

            Oracle.AssertValue(m, e, left % right, $"{l}E{le} % {r}E{re}");
            Assert.IsFalse(AssertIdentity(left, right), $"{l}E{le} % {r}E{re}");
        }
    }

#if NET
    [TestMethod]
    public void GenericMathModulusMatchesOperator()
    {
        Oracle.AssertValue(-1, 0, Modulus<BigDecimal>(-7, 3), "-7 % 3");
        Oracle.AssertValue(1, 0, Modulus<BigDecimal>(7, -3), "7 % -3");
        Oracle.AssertValue(-15, -1, Modulus(new BigDecimal(-75, -1), (BigDecimal)2), "-7.5 % 2");
        Oracle.AssertValue(6, 0, Modulus(new BigDecimal(1, 51), (BigDecimal)7), "1E51 % 7");
        Assert.ThrowsExactly<DivideByZeroException>(() => Modulus(BigDecimal.One, BigDecimal.Zero));

        static T Modulus<T>(T left, T right) where T : IModulusOperators<T, T, T> => left % right;
    }
#endif

    private static void AssertRemainder(string left, string right, string expected)
    {
        var l = Value(left);
        var r = Value(right);
        var result = l % r;

        Oracle.AssertValue(Value(expected), result, $"{left} % {right}");
        AssertIdentity(l, r);
    }

    /// <summary>
    /// Creates a value from an invariant culture string without the library's parser.
    /// </summary>
    private static BigDecimal Value(string s) => ExactDecimal.Parse(s).ToBigDecimal();

    /// <summary>
    /// Checks the result against the exact truncated remainder computed with <see cref="BigInteger"/> arithmetic only, and checks the defining identity
    /// left == right * q + result for an integer q along with the sign and magnitude rules whenever aligning the operands is cheap.
    /// </summary>
    private static bool AssertIdentity(BigDecimal left, BigDecimal right)
    {
        var (leftMantissa, leftExponent) = Oracle.Decompose(left);
        var (rightMantissa, rightExponent) = Oracle.Decompose(right);
        string operands = $"{Oracle.ToRoundTripString(leftMantissa, leftExponent)} % {Oracle.ToRoundTripString(rightMantissa, rightExponent)}";

        var exact = ExactRemainder(leftMantissa, leftExponent, rightMantissa, rightExponent);
        var expected = new ExactDecimal(exact.Mantissa, exact.Exponent).Normalize();

        // The result can be unrepresentable at the top of the exponent range (i.e. 35E2147483647 % 25E2147483647 is 1E2147483648).
        if (expected.Exponent > int.MaxValue)
        {
            Assert.ThrowsExactly<OverflowException>(() => left % right, $"{operands}: expected OverflowException for {expected.Mantissa}E{expected.Exponent}");
            return true;
        }

        var result = left % right;
        var (resultMantissa, resultExponent) = Oracle.Decompose(result);
        string message = $"{operands} = {Oracle.ToRoundTripString(resultMantissa, resultExponent)}";
        Oracle.AssertValue(expected.Mantissa, expected.Exponent, result, message);

        var exactLeft = new ExactDecimal(leftMantissa, leftExponent);
        var exactRight = new ExactDecimal(rightMantissa, rightExponent);
        var exactResult = new ExactDecimal(resultMantissa, resultExponent);

        if (exactResult.Sign is not 0)
            Assert.AreEqual(exactLeft.Sign, exactResult.Sign, message);

        Assert.IsTrue(ExactDecimal.Abs(exactResult) < ExactDecimal.Abs(exactRight), message);

        // q from BigInteger division after aligning both values to the smaller exponent (only when the alignment is cheap).
        if (Math.Abs((long)leftExponent - rightExponent) <= 10000)
        {
            int exponent = Math.Min(leftExponent, rightExponent);
            var alignedLeft = leftMantissa * BigInteger.Pow(10, leftExponent - exponent);
            var alignedRight = rightMantissa * BigInteger.Pow(10, rightExponent - exponent);
            var integerQuotient = BigInteger.Divide(alignedLeft, alignedRight);

            // The result exponent is at least the smaller operand exponent (the result has fewer digits than the divisor), unless the result is zero.
            Assert.IsTrue(resultMantissa.IsZero || resultExponent >= exponent, message);
            var alignedResult = resultMantissa.IsZero ? BigInteger.Zero : resultMantissa * BigInteger.Pow(10, resultExponent - exponent);
            Assert.AreEqual(alignedLeft, (alignedRight * integerQuotient) + alignedResult, message);
        }

        return false;
    }

    /// <summary>
    /// Gets the exact truncated remainder (with the sign of the dividend) of (m1 * 10^e1) / (m2 * 10^e2) for any exponents, using modular exponentiation for
    /// a dividend with a much larger exponent and the fact that a dividend whose magnitude is below that of the divisor is the remainder.
    /// </summary>
    private static (BigInteger Mantissa, long Exponent) ExactRemainder(BigInteger m1, int e1, BigInteger m2, int e2)
    {
        var divisor = BigInteger.Abs(m2);

        if (e1 >= e2)
        {
            // m1 * 10^(e1 - e2) mod |m2|, in units of 10^e2. ModPow is non-negative, so the product keeps the sign of m1.
            var power = BigInteger.ModPow(10, (long)e1 - e2, divisor);
            return (BigInteger.Remainder(m1 * power, divisor), e2);
        }

        // The divisor is at least 10^e2 and the dividend is below 10^(digits + e1), so a gap of at least the digit count means |dividend| < |divisor|.
        long gap = (long)e2 - e1;

        if (gap >= Oracle.DigitCount(m1))
            return (m1, e1);

        return (BigInteger.Remainder(m1, divisor * BigInteger.Pow(10, (int)gap)), e1);
    }

    private static BigInteger RandomInteger(Random random, int digits)
    {
        var sb = new StringBuilder(digits + 1);

        if (random.Next(2) is 0)
            sb.Append('-');

        sb.Append((char)('1' + random.Next(9)));

        for (int i = 1; i < digits; i++)
            sb.Append((char)('0' + random.Next(10)));

        return BigInteger.Parse(sb.ToString(), CultureInfo.InvariantCulture);
    }

#if NET
    private static decimal RandomDecimal(Random random)
    {
        // Mix full width and short mantissas so that both small and large quotients occur.
        int lo = random.Next();
        int mid = random.Next(3) is 0 ? random.Next() : 0;
        int hi = random.Next(3) is 0 ? random.Next() : 0;

        if (random.Next(2) is 0)
            lo = random.Next(1000);

        return new decimal(lo, mid, hi, random.Next(2) is 0, (byte)random.Next(29));
    }
#endif
}
