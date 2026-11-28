using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests operations on values with exponents near <see cref="int.MinValue"/> and <see cref="int.MaxValue"/>: each must produce the correct result or throw
/// <see cref="OverflowException"/> (never wrap around), and must complete promptly.
/// </summary>
/// <remarks>
/// Operations whose exact result would need billions of digits (i.e. 9E+2147483647 + 1, or converting it to <see cref="BigInteger"/>) are tested in <see
/// cref="DigitLimitTests"/>.
/// </remarks>
[PrefixTestClass]
public class ExtremeExponentTests
{
    private const int ExtremeValuesTimeout = 10000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly BigDecimal Max = new(9, int.MaxValue);

    private static readonly BigDecimal Min = new(1, int.MinValue);

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void Arithmetic()
    {
        Check(new BigDecimal(-9, int.MaxValue), () => -Max);
        Check(Max, () => BigDecimal.Abs(-Max));
        Check(new BigDecimal(18, int.MaxValue), () => Max + Max);
        Check(BigDecimal.Zero, () => Max - Max);
        Check(new BigDecimal(2, int.MinValue), () => Min + Min);
        Check(new BigDecimal(9, -1), () => Max * Min);
        Check(new BigDecimal(9, int.MaxValue - 1), () => Max * Value("0.1"));
        Check(new BigDecimal(1, int.MinValue + 1), () => Min * 10);
        Check(new BigDecimal(1, int.MaxValue), () => new BigDecimal(5, int.MaxValue) * new BigDecimal(2, -1));
        Check(null, () => Max * 10);
        Check(null, () => Min * Value("0.1"));
        Check(null, () => Max * Max);
        Check(null, () => Min * Min);
        Check(null, () => Max + Min);
        Check(null, () => Min + 1);
        Check(null, () => Min - 1);
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void Division()
    {
        Check(new BigDecimal(9, int.MaxValue - 1), () => Max / 10);
        Check(new BigDecimal(3, int.MaxValue), () => Max / 3);
        Check(new BigDecimal(3, int.MaxValue), () => BigDecimal.DivideExact(Max, 3));

        // The same digits as Divide(9, 7, 5), which is 1.28571 (one digit more than the precision since 9 is not below 7, as documented).
        Check(new BigDecimal(128571, int.MaxValue - 5), () => BigDecimal.Divide(Max, 7, 5));
        Check(new BigDecimal(128571, -5), () => BigDecimal.Divide(9, 7, 5));

        // The result can be represented although an intermediate exponent cannot.
        Check(new BigDecimal(2, int.MinValue), () => BigDecimal.DivideExact(new BigDecimal(4, int.MinValue), 2));
        Check(new BigDecimal(1, int.MinValue), () => new BigDecimal(2, int.MinValue) * new BigDecimal(5, -1));
        Check(BigDecimal.Zero, () => BigDecimal.DivideRounded(Min, 7, 0, RoundingMode.MidpointToEven));
        Check(BigDecimal.One, () => BigDecimal.DivideRounded(Min, 7, 0, RoundingMode.AwayFromZero));
        Check(null, () => Min / 10);
        Check(null, () => Min / 3);
        Check(null, () => Max / Min);
        Check(null, () => Min / Max);
        Check(null, () => BigDecimal.Divide(Min, 3, 10));

        Assert.IsTrue(BigDecimal.TryDivideExact(Max, 3, out var result));
        Assert.AreEqual(new BigDecimal(3, int.MaxValue), result);
        Assert.IsFalse(BigDecimal.TryDivideExact(Max, 7, out _));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void PowersAndShifts()
    {
        Check(new BigDecimal(1, int.MaxValue), () => BigDecimal.Pow10(int.MaxValue));
        Check(Min, () => BigDecimal.Pow10(int.MinValue));
        Check(new BigDecimal(1, int.MaxValue - 1), () => BigDecimal.Pow(new BigDecimal(1, 1073741823), 2));
        Check(Min, () => BigDecimal.Pow(Min, 1));
        Check(BigDecimal.One, () => BigDecimal.Pow(Min, 0));
        Check(new BigDecimal(9, int.MaxValue - 1), () => BigDecimal.ShiftDecimal(Max, -1));
        Check(new BigDecimal(1, int.MinValue + 1), () => BigDecimal.ShiftDecimal(Min, 1));
        Check(null, () => BigDecimal.Pow(new BigDecimal(1, int.MaxValue), 2));
        Check(null, () => BigDecimal.Pow(Min, 2));
        Check(null, () => BigDecimal.ShiftDecimal(Max, 1));
        Check(null, () => BigDecimal.ShiftDecimal(Min, -1));
        Check(null, () => BigDecimal.ShiftDecimal(Max, int.MaxValue));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void Rounding()
    {
        var nearMax = new BigDecimal(95, int.MaxValue - 1);

        Check(Max, () => BigDecimal.Truncate(Max));
        Check(Max, () => BigDecimal.Floor(Max));
        Check(Max, () => BigDecimal.Ceiling(Max));
        Check(Max, () => BigDecimal.Round(Max, -5, RoundingMode.AwayFromZero));
        Check(BigDecimal.Zero, () => BigDecimal.Round(Min, 0));
        Check(BigDecimal.One, () => BigDecimal.Round(Min, 0, RoundingMode.AwayFromZero));
        Check(new BigDecimal(1, int.MinValue + 1), () => BigDecimal.Round(Min, int.MaxValue, RoundingMode.AwayFromZero));
        Check(BigDecimal.Zero, () => BigDecimal.Round(Min, int.MaxValue, RoundingMode.MidpointAwayFromZero));
        Check(BigDecimal.MinusOne, () => BigDecimal.Floor(-Min));
        Check(BigDecimal.One, () => BigDecimal.Ceiling(Min));
        Check(new BigDecimal(9, int.MaxValue), () => BigDecimal.RoundToPrecision(nearMax, 1, RoundingMode.ToZero));
        Check(new BigDecimal(9, int.MaxValue), () => BigDecimal.TruncateToPrecision(nearMax, 1));
        Check(null, () => BigDecimal.RoundToPrecision(nearMax, 1, RoundingMode.AwayFromZero));
        Check(null, () => BigDecimal.Round(new BigDecimal(5, int.MaxValue), int.MinValue, RoundingMode.AwayFromZero));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void PropertiesComparisonsAndConversions()
    {
        Assert.AreEqual(1, Max.Precision);
        Assert.AreEqual(1, Min.Precision);
        Assert.AreEqual(0, Max.DecimalPlaces);
        Assert.AreEqual(int.MaxValue, new BigDecimal(1, int.MinValue + 1).DecimalPlaces);
        Assert.ThrowsExactly<OverflowException>(() => Min.DecimalPlaces);
        Assert.IsTrue(BigDecimal.IsInteger(Max));
        Assert.IsTrue(BigDecimal.IsEvenInteger(Max));
        Assert.IsFalse(BigDecimal.IsInteger(Min));
        var max = Max;
        var min = Min;
        Assert.IsTrue(max > min && min > -max && -min > -max && max > BigDecimal.One && min < BigDecimal.One);
        Assert.AreEqual(Max, BigDecimal.MaxMagnitude(Max, -Min));
        Assert.AreEqual(new BigDecimal(9, int.MaxValue).GetHashCode(), Max.GetHashCode());

        Assert.AreEqual("9E+2147483647", Max.ToString("G5", Invariant));
        Assert.AreEqual("9.000E+2147483647", Max.ToString("E3", Invariant));
        Assert.AreEqual("-9E2147483647", (-Max).ToString("R", Invariant));
        Assert.AreEqual("1.000E-2147483648", Min.ToString("E3", Invariant));
        Assert.AreEqual("1E-2147483648", Min.ToString("R", Invariant));
        Assert.AreEqual("0.00", Min.ToString("F2", Invariant));
        Assert.AreEqual("0.0", (-Min).ToString("N1", Invariant));
        Assert.AreEqual(Max, BigDecimal.Parse(Max.ToString("R", Invariant), NumberStyles.Float, Invariant));
        Assert.AreEqual(Min, BigDecimal.Parse(Min.ToString("R", Invariant), NumberStyles.Float, Invariant));
        Assert.AreEqual(Min, BigDecimal.Parse(Min.ToString("E0", Invariant), NumberStyles.Float, Invariant));
        Assert.AreEqual(Max, BigDecimal.Parse(Max.ToString("G1", Invariant), NumberStyles.Float, Invariant));

        Assert.AreEqual(0m, (decimal)Min);
        Assert.AreEqual(BigInteger.Zero, (BigInteger)Min);
        Assert.AreEqual(0L, (long)(-Min));
        Assert.ThrowsExactly<OverflowException>(() => (decimal)Max);
        Assert.ThrowsExactly<OverflowException>(() => (long)Max);
        Assert.ThrowsExactly<OverflowException>(() => (ulong)(-Max));
    }

    [TestMethod]
    [Timeout(ExtremeValuesTimeout, CooperativeCancellation = false)]
    public void IntermediateExponentsOutOfRange()
    {
        // Results are given as (mantissa, exponent) with the exponent computed exactly in long arithmetic, or null if the normalized exponent of the exact
        // result is out of range.
        const long MinE = int.MinValue;
        const long MaxE = int.MaxValue;

        var cases = new (string Name, Func<BigDecimal> Operation, (BigInteger Mantissa, long Exponent)? Expected)[] {
            // Multiplication: the mantissa product has trailing zeros that bring the exponent sum back into range.
            ("2E-2147483648 * 0.5", () => new BigDecimal(2, int.MinValue) * Value("0.5"), (1, MinE)),
            ("0.5 * 2E-2147483648", () => Value("0.5") * new BigDecimal(2, int.MinValue), (1, MinE)),
            ("4E-2147483648 * 2.5", () => new BigDecimal(4, int.MinValue) * Value("2.5"), (1, MinE + 1)),
            ("8E-2147483647 * 1.25E-2", () => new BigDecimal(8, -2147483647) * Value("1.25E-2"), (1, MinE)),
            ("-2E-2147483647 * 5E-2", () => new BigDecimal(-2, -2147483647) * Value("5E-2"), (-1, MinE)),
            ("2E-2147483648 * 0.3", () => new BigDecimal(2, int.MinValue) * Value("0.3"), null),
            ("2E-2147483648 * 5E-2", () => new BigDecimal(2, int.MinValue) * Value("5E-2"), null),
            ("5E2147483647 * 4", () => new BigDecimal(5, int.MaxValue) * 4, null),

            // Exact division.
            ("DivideExact(4E-2147483648, 2)", () => BigDecimal.DivideExact(new BigDecimal(4, int.MinValue), 2), (2, MinE)),
            ("4E-2147483648 / 2", () => new BigDecimal(4, int.MinValue) / 2, (2, MinE)),
            ("-1E-2147483646 / -8E-1", () => new BigDecimal(-1, -2147483646) / Value("-8E-1"), (125, MinE)),
            ("-1E-2147483647 / -8E-1", () => new BigDecimal(-1, -2147483647) / Value("-8E-1"), null),
            ("2E2147483647 / 0.4", () => new BigDecimal(2, int.MaxValue) / Value("0.4"), (5, MaxE)),
            ("DivideExact(1E-5, 1E-2147483648)", () => BigDecimal.DivideExact(Value("1E-5"), new BigDecimal(1, int.MinValue)), (1, MaxE - 4)),
            ("1E-5 / -1E-2147483648", () => Value("1E-5") / new BigDecimal(-1, int.MinValue), (-1, MaxE - 4)),
            ("DivideExact(1, 1E-2147483648)", () => BigDecimal.DivideExact(1, new BigDecimal(1, int.MinValue)), null),
            ("DivideExact(1E-2147483648, 8)", () => BigDecimal.DivideExact(new BigDecimal(1, int.MinValue), 8), null),
            ("DivideExact(9E2147483647, 3E-1)", () => BigDecimal.DivideExact(new BigDecimal(9, int.MaxValue), Value("3E-1")), null),

            // Division with extended precision.
            ("Divide(4E-2147483648, 2, 10)", () => BigDecimal.Divide(new BigDecimal(4, int.MinValue), 2, 10), (2, MinE)),
            ("Divide(1E-2147483648, 0.5, 10)", () => BigDecimal.Divide(new BigDecimal(1, int.MinValue), Value("0.5"), 10), (2, MinE)),
            ("Divide(2E2147483647, 0.4, 50)", () => BigDecimal.Divide(new BigDecimal(2, int.MaxValue), Value("0.4"), 50), (5, MaxE)),
            ("Divide(1E-2147483648, 3, 10)", () => BigDecimal.Divide(new BigDecimal(1, int.MinValue), 3, 10), null),
            ("Divide(9E2147483647, 0.3, 10)", () => BigDecimal.Divide(new BigDecimal(9, int.MaxValue), Value("0.3"), 10), null),

            // Rounded division: the result exponent is -decimals, which is out of range for int.MinValue decimals unless the result is zero.
            ("DivideRounded(1, 3, int.MinValue)", () => BigDecimal.DivideRounded(1, 3, int.MinValue), (0, 0)),
            ("DivideRounded(-1, 3, int.MinValue, ToPositiveInfinity)", () => BigDecimal.DivideRounded(-1, 3, int.MinValue, RoundingMode.ToPositiveInfinity), (0, 0)),
            ("DivideRounded(9E2147483647, 3, -int.MaxValue)", () => BigDecimal.DivideRounded(new BigDecimal(9, int.MaxValue), 3, -int.MaxValue), (3, MaxE)),
            ("DivideRounded(4E-2147483647, 2, int.MaxValue)", () => BigDecimal.DivideRounded(new BigDecimal(4, -int.MaxValue), 2, int.MaxValue), (2, -MaxE)),
            ("DivideRounded(1, 3, int.MinValue, AwayFromZero)", () => BigDecimal.DivideRounded(1, 3, int.MinValue, RoundingMode.AwayFromZero), null),

            // Powers.
            ("Pow(5E-1073741824, 2)", () => BigDecimal.Pow(new BigDecimal(5, -1073741824), 2), (25, MinE)),
            ("Pow(-2E715827882, 3)", () => BigDecimal.Pow(new BigDecimal(-2, 715827882), 3), (-8, 2147483646)),
            ("Pow(1E-1073741825, 2)", () => BigDecimal.Pow(new BigDecimal(1, -1073741825), 2), null),
            ("Pow(3E1073741824, 2)", () => BigDecimal.Pow(new BigDecimal(3, 1073741824), 2), null),

            // Shifts.
            ("ShiftDecimal(1E2147483647, int.MinValue)", () => BigDecimal.ShiftDecimal(new BigDecimal(1, int.MaxValue), int.MinValue), (1, -1)),
            ("ShiftDecimal(1E-2147483648, int.MaxValue)", () => BigDecimal.ShiftDecimal(new BigDecimal(1, int.MinValue), int.MaxValue), (1, -1)),
            ("ShiftDecimal(1E-2147483648, int.MinValue)", () => BigDecimal.ShiftDecimal(new BigDecimal(1, int.MinValue), int.MinValue), null),
            ("ShiftDecimal(0, int.MinValue)", () => BigDecimal.ShiftDecimal(BigDecimal.Zero, int.MinValue), (0, 0)),

            // Rounding.
            ("Round(1, int.MinValue)", () => BigDecimal.Round(1, int.MinValue), (0, 0)),
            ("Round(1E2147483647, int.MinValue)", () => BigDecimal.Round(new BigDecimal(1, int.MaxValue), int.MinValue), (0, 0)),
            ("Round(5E2147483647, int.MinValue)", () => BigDecimal.Round(new BigDecimal(5, int.MaxValue), int.MinValue), (0, 0)),
            ("Round(5E2147483647, int.MinValue, MidpointAwayFromZero)", () => BigDecimal.Round(new BigDecimal(5, int.MaxValue), int.MinValue, RoundingMode.MidpointAwayFromZero), null),
            ("Round(1.5E-2147483647, int.MaxValue)", () => BigDecimal.Round(new BigDecimal(15, int.MinValue), int.MaxValue), (2, -MaxE)),
            ("RoundToPrecision(1005E-2147483648, 3, ToZero)", () => BigDecimal.RoundToPrecision(new BigDecimal(1005, int.MinValue), 3, RoundingMode.ToZero), (1, MinE + 3)),
            ("TruncateToPrecision(95E2147483646, 1)", () => BigDecimal.TruncateToPrecision(new BigDecimal(95, int.MaxValue - 1), 1), (9, MaxE)),

            // Construction and parsing within the int exponent range.
            ("new BigDecimal(1000, int.MaxValue - 3)", () => new BigDecimal(1000, int.MaxValue - 3), (1, MaxE)),
            ("new BigDecimal(10, int.MinValue)", () => new BigDecimal(10, int.MinValue), (1, MinE + 1)),
            ("new BigDecimal(10, int.MaxValue)", () => new BigDecimal(10, int.MaxValue), null),
            ("Parse 0.1E-2147483647", () => BigDecimal.Parse("0.1E-2147483647", NumberStyles.Float, Invariant), (1, MinE)),
            ("Parse 100E2147483645", () => BigDecimal.Parse("100E2147483645", NumberStyles.Float, Invariant), (1, MaxE)),
        };

        foreach (var (name, operation, expected) in cases)
        {
            if (expected is { } value)
                Oracle.AssertValue(value.Mantissa, value.Exponent, operation(), name);
            else
                Assert.ThrowsExactly<OverflowException>(() => operation(), name);
        }
    }

    /// <summary>
    /// Checks that the operation produces the expected value, or throws <see cref="OverflowException"/> if no value is expected (the result cannot be
    /// represented).
    /// </summary>
    private static void Check(BigDecimal? expected, Func<BigDecimal> operation)
    {
        if (expected is { } value)
            Oracle.AssertValue(value, operation(), "operation result");
        else
            Assert.ThrowsExactly<OverflowException>(() => operation());
    }

    /// <summary>
    /// Creates an operand from an invariant culture string without the library's parser.
    /// </summary>
    private static BigDecimal Value(string s) => ExactDecimal.Parse(s).ToBigDecimal();
}
