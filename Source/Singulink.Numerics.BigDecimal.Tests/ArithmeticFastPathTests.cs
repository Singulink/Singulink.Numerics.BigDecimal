using System;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the paths that addition, subtraction and the constructor take without aligning mantissas or using <see langword="long"/> exponent arithmetic:
/// values with equal exponents, subtraction without negating the right operand, and normalization at both ends of the exponent range.
/// </summary>
[PrefixTestClass]
public class ArithmeticFastPathTests
{
    private static readonly int[] Exponents = [0, -3, 7, -1000000, int.MaxValue, int.MaxValue - 1, int.MaxValue - 30, int.MinValue, int.MinValue + 2];

    [TestMethod]
    public void SumsAndDifferencesMatchOracle()
    {
        var generator = new Oracle.ValueGenerator(90);
        var random = generator.Random;
        var failures = new Oracle.Failures();

        for (int i = 0; i < 4000; i++)
        {
            int exponent = Exponents[random.Next(Exponents.Length)];

            // Mostly equal exponents, otherwise a small difference (at the ends of the range the shifted exponent is clamped to it).
            long otherExponent = random.Next(3) is 0 ? (long)exponent + random.Next(-25, 26) : exponent;
            otherExponent = Math.Max(int.MinValue, Math.Min(int.MaxValue, otherExponent));

            if (!TryCreate(generator.NextMantissa(40), exponent, out var a, out var exactA) ||
                !TryCreate(generator.NextMantissa(40), otherExponent, out var b, out var exactB))
            {
                continue;
            }

            Check("+", () => a + b, exactA + exactB);
            Check("-", () => a - b, exactA - exactB);
            Check("- reversed", () => b - a, exactB - exactA);
            Check("- self", () => a - a, ExactDecimal.Zero);
            Check("+ negated", () => a + -a, ExactDecimal.Zero);

            void Check(string op, Func<BigDecimal> operation, ExactDecimal expected)
            {
                string context = $"{exactA} {op} {exactB}";
                var (m, e) = expected.Normalize();

                if (!m.IsZero && e is < int.MinValue or > int.MaxValue)
                {
                    try
                    {
                        operation();
                        failures.Add($"{context}: expected OverflowException");
                    }
                    catch (OverflowException)
                    {
                        failures.Pass();
                    }

                    return;
                }

                try
                {
                    Oracle.AssertValue(m, e, operation(), context);
                    failures.Pass();
                }
                catch (Exception ex)
                {
                    failures.Add($"{context}: {ex.Message}");
                }
            }
        }

        failures.AssertNone(15000);
    }

    [TestMethod]
    public void NormalizationAtTheEndsOfTheRange()
    {
        var max = new BigDecimal(5, int.MaxValue);

        // Equal exponents whose normalized sum is beyond the range, or exactly zero.
        Assert.ThrowsExactly<OverflowException>(() => max + max);
        Assert.ThrowsExactly<OverflowException>(() => -max - max);
        Assert.AreEqual(BigDecimal.Zero, max - max);
        Oracle.AssertValue(2, int.MaxValue, new BigDecimal(15, int.MaxValue - 1) + new BigDecimal(5, int.MaxValue - 1), "1.5E+2147483647 + 0.5E+2147483647");
        Oracle.AssertValue(-1, int.MinValue + 1, new BigDecimal(-7, int.MinValue) - new BigDecimal(3, int.MinValue), "-7E-2147483648 - 3E-2147483648");

        // Subtracting from or subtracting zero.
        Oracle.AssertValue(-5, int.MaxValue, BigDecimal.Zero - max, "0 - 5E+2147483647");
        Oracle.AssertValue(5, int.MaxValue, max - BigDecimal.Zero, "5E+2147483647 - 0");
        Oracle.AssertValue(BigInteger.Zero, 0, BigDecimal.Zero - BigDecimal.Zero, "0 - 0");

        // The constructor normalizes trailing zeros, which can move the exponent beyond the range.
        Oracle.AssertValue(1, int.MaxValue, new BigDecimal(10, int.MaxValue - 1), "10E+2147483646");
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(10, int.MaxValue));
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(-1000, int.MaxValue - 2));
        Oracle.AssertValue(-1, int.MinValue + 3, new BigDecimal(-1000, int.MinValue), "-1000E-2147483648");
        Oracle.AssertValue(BigInteger.Zero, 0, new BigDecimal(BigInteger.Zero, int.MinValue), "0E-2147483648");

        // Increment and decrement of values with a zero exponent, and of values that need alignment.
        var minusOne = BigDecimal.MinusOne;
        var half = new BigDecimal(5, -1);
        Oracle.AssertValue(BigInteger.Zero, 0, ++minusOne, "++(-1)");
        Oracle.AssertValue(-1, 0, --minusOne, "--0");
        Oracle.AssertValue(15, -1, ++half, "++0.5");
        Oracle.AssertValue(5, -1, --half, "--1.5");

        // Products whose exponent sum is out of range before normalization.
        Oracle.AssertValue(1, int.MinValue, new BigDecimal(2, int.MinValue) * new BigDecimal(5, -1), "2E-2147483648 * 0.5");
        Oracle.AssertValue(1, int.MaxValue, new BigDecimal(25, int.MaxValue - 2) * new BigDecimal(4, 0), "25E+2147483645 * 4");
    }

    private static bool TryCreate(BigInteger mantissa, long exponent, out BigDecimal value, out ExactDecimal exact)
    {
        exact = new ExactDecimal(mantissa, exponent);
        var (m, e) = exact.Normalize();

        if (e is < int.MinValue or > int.MaxValue)
        {
            value = default;
            return false;
        }

        value = new BigDecimal(m, (int)e);
        return true;
    }
}
