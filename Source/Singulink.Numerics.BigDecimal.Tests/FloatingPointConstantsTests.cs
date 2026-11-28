#if NET

using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the <see cref="IFloatingPointConstants{TSelf}"/> values against known digits (OEIS A001113 for e, A000796 for pi and A019692 for tau), which are
/// themselves checked against values computed here with <see cref="BigInteger"/> arithmetic.
/// </summary>
[PrefixTestClass]
public class FloatingPointConstantsTests
{
    // The constants have the same number of significant digits as the default extended division precision.
    private const int ConstantPrecision = 50;

    private const int KnownDecimals = 75;

    private const string KnownE = "2.718281828459045235360287471352662497757247093699959574966967627724076630353";
    private const string KnownPi = "3.141592653589793238462643383279502884197169399375105820974944592307816406286";
    private const string KnownTau = "6.283185307179586476925286766559005768394338798750211641949889184615632812572";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void KnownDigitsMatchComputedValues()
    {
        var pi = ComputePi(KnownDecimals);

        Assert.AreEqual(KnownE, ToDecimalString(ComputeE(KnownDecimals), KnownDecimals));
        Assert.AreEqual(KnownPi, ToDecimalString(pi, KnownDecimals));
        Assert.AreEqual(KnownTau, ToDecimalString(2 * pi, KnownDecimals));
    }

    [TestMethod]
    public void ConstantsAreCorrectlyRounded()
    {
        Check(KnownE, GetE<BigDecimal>(), "E");
        Check(KnownPi, GetPi<BigDecimal>(), "Pi");
        Check(KnownTau, GetTau<BigDecimal>(), "Tau");

        // The last digits are rounded up for e (...4709369995 9574... becomes ...470937) and down for pi and tau.
        Assert.AreEqual("2.7182818284590452353602874713526624977572470937", GetE<BigDecimal>().ToString(null, Invariant));
        Assert.AreEqual("3.1415926535897932384626433832795028841971693993751", GetPi<BigDecimal>().ToString(null, Invariant));
        Assert.AreEqual("6.2831853071795864769252867665590057683943387987502", GetTau<BigDecimal>().ToString(null, Invariant));

        static void Check(string known, BigDecimal actual, string name)
        {
            var (m, e) = Oracle.ParseScientific(known);
            var (expectedMantissa, expectedExponent) = Oracle.RoundToPrecision(m, e, ConstantPrecision, RoundingMode.MidpointToEven);
            Oracle.AssertValue(expectedMantissa, expectedExponent, actual, name);
        }
    }

    private static T GetE<T>() where T : IFloatingPointConstants<T> => T.E;

    private static T GetPi<T>() where T : IFloatingPointConstants<T> => T.Pi;

    private static T GetTau<T>() where T : IFloatingPointConstants<T> => T.Tau;

    /// <summary>
    /// Gets the value truncated to the given number of decimals, computed with a few guard digits.
    /// </summary>
    private static BigInteger ComputeE(int decimals)
    {
        var scale = BigInteger.Pow(10, decimals + 10);
        var sum = BigInteger.Zero;
        var term = scale;

        for (int k = 1; !term.IsZero; k++)
        {
            sum += term;
            term /= k;
        }

        return sum / BigInteger.Pow(10, 10);
    }

    /// <summary>
    /// Gets pi truncated to the given number of decimals using Machin's formula pi = 16 * atan(1/5) - 4 * atan(1/239), computed with a few guard digits.
    /// </summary>
    private static BigInteger ComputePi(int decimals)
    {
        var scale = BigInteger.Pow(10, decimals + 10);
        return ((16 * ArcTanInverse(5, scale)) - (4 * ArcTanInverse(239, scale))) / BigInteger.Pow(10, 10);

        static BigInteger ArcTanInverse(int x, BigInteger scale)
        {
            var sum = BigInteger.Zero;
            var power = scale / x;
            int x2 = x * x;

            for (int k = 0; !power.IsZero; k++)
            {
                var term = power / ((2 * k) + 1);
                sum += k % 2 is 0 ? term : -term;
                power /= x2;
            }

            return sum;
        }
    }

    private static string ToDecimalString(BigInteger value, int decimals)
    {
        string digits = value.ToString(Invariant);
        return digits.Substring(0, digits.Length - decimals) + "." + digits.Substring(digits.Length - decimals);
    }
}

#endif
