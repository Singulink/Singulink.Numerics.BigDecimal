#if NET

using System;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the <see cref="IFloatingPoint{TSelf}"/> rounding members, which take a <see cref="MidpointRounding"/> value. Undefined values used to be cast to
/// unrelated <see cref="RoundingMode"/> values instead of throwing like the BCL types do.
/// </summary>
[PrefixTestClass]
public class GenericMathRoundingModeTests
{
    private static readonly MidpointRounding[] AllModes = (MidpointRounding[])Enum.GetValues(typeof(MidpointRounding));

    private static readonly decimal[] Values = [
        0m,
        1.5m,
        2.5m,
        -1.5m,
        -2.5m,
        1.2m,
        -1.2m,
        1.7m,
        -1.7m,
        0.05m,
        -0.05m,
        0.0049m,
        123.456m,
        -123.455m,
        999.9995m,
        -999.9995m,
    ];

    [TestMethod]
    public void MatchesDecimal()
    {
        foreach (decimal d in Values)
        {
            BigDecimal value = d;

            foreach (var mode in AllModes)
            {
                for (int digits = 0; digits <= 4; digits++)
                    Assert.AreEqual((BigDecimal)decimal.Round(d, digits, mode), GenericRound(value, digits, mode), $"{d}, {digits}, {mode}");

                Assert.AreEqual((BigDecimal)decimal.Round(d, mode), GenericRound(value, mode), $"{d}, {mode}");
            }

            Assert.AreEqual((BigDecimal)decimal.Round(d), GenericRound(value), $"{d}");
            Assert.AreEqual((BigDecimal)decimal.Round(d, 2), GenericRound(value, 2), $"{d}");
        }
    }

    [TestMethod]
    public void UndefinedModesThrow()
    {
        BigDecimal value = 1.2m;

        foreach (int mode in new[] { -1, AllModes.Length, 5, 8, int.MaxValue, int.MinValue })
        {
            // The BCL types throw ArgumentException for these.
            Assert.ThrowsExactly<ArgumentException>(() => decimal.Round(1.2m, 0, (MidpointRounding)mode));

            Assert.Throws<ArgumentException>(() => GenericRound(value, 0, (MidpointRounding)mode), $"{mode}");
            Assert.Throws<ArgumentException>(() => GenericRound(value, (MidpointRounding)mode), $"{mode}");
        }
    }

    private static T GenericRound<T>(T x) where T : IFloatingPoint<T> => T.Round(x);

    private static T GenericRound<T>(T x, int digits) where T : IFloatingPoint<T> => T.Round(x, digits);

    private static T GenericRound<T>(T x, MidpointRounding mode) where T : IFloatingPoint<T> => T.Round(x, mode);

    private static T GenericRound<T>(T x, int digits, MidpointRounding mode) where T : IFloatingPoint<T> => T.Round(x, digits, mode);
}

#endif
