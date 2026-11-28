using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests addition, subtraction, multiplication, negation, powers, the value properties and equality against exact <see cref="BigInteger"/> results.
/// </summary>
[PrefixTestClass]
public class ArithmeticOracleTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void AddSubtractMultiply()
    {
        var generator = new Oracle.ValueGenerator(1);
        var failures = new Oracle.Failures();

        for (int i = 0; i < 6000; i++)
        {
            var (m1, e1) = generator.NextParts();
            var (m2, e2) = generator.NextParts();

            // Exponent gaps both small and large.
            if (generator.Random.Next(4) is 0)
                e2 = e1 + generator.Random.Next(-2, 3);

            var a = new BigDecimal(m1, e1);
            var b = new BigDecimal(m2, e2);
            int min = Math.Min(e1, e2);
            var alignedA = m1 * Oracle.Pow10(e1 - min);
            var alignedB = m2 * Oracle.Pow10(e2 - min);
            string context = $"a = {Oracle.ToRoundTripString(m1, e1)}, b = {Oracle.ToRoundTripString(m2, e2)}";

            Check(failures, alignedA + alignedB, min, a + b, context + ", a + b");
            Check(failures, alignedA - alignedB, min, a - b, context + ", a - b");
            Check(failures, alignedB - alignedA, min, b - a, context + ", b - a");
            Check(failures, m1 * m2, (long)e1 + e2, a * b, context + ", a * b");
            Check(failures, m1 * m2, (long)e1 + e2, b * a, context + ", b * a");
            Check(failures, -m1, e1, -a, context + ", -a");
            Check(failures, m1, e1, +a, context + ", +a");
            Check(failures, BigInteger.Abs(m1), e1, BigDecimal.Abs(a), context + ", Abs(a)");

            var incremented = a;
            incremented++;
            var decremented = a;
            decremented--;
            int minOne = Math.Min(e1, 0);
            Check(failures, (m1 * Oracle.Pow10(e1 - minOne)) + Oracle.Pow10(-minOne), minOne, incremented, context + ", a++");
            Check(failures, (m1 * Oracle.Pow10(e1 - minOne)) - Oracle.Pow10(-minOne), minOne, decremented, context + ", a--");

            // Identities.
            failures.Check(a + b - b == a, () => context + ": (a + b) - b != a");
            failures.Check(a - b + b == a, () => context + ": (a - b) + b != a");
            failures.Check(a + b == b + a, () => context + ": a + b != b + a");
            failures.Check(a + (-a) == BigDecimal.Zero, () => context + ": a + -a != 0");
            failures.Check(a * BigDecimal.One == a && a * BigDecimal.MinusOne == -a && a * BigDecimal.Zero == BigDecimal.Zero, () => context + ": identity");
            failures.Check(b.IsZero || (a * b / b == a), () => context + ": a * b / b != a");
            failures.Check(Math.Sign(a.CompareTo(b)) == (a - b).Sign, () => context + ": comparison sign differs from subtraction sign");
        }

        failures.AssertNone(6000 * 17);
    }

    [TestMethod]
    public void AssociativeAndDistributive()
    {
        var generator = new Oracle.ValueGenerator(2);
        int cases = 0;

        for (int i = 0; i < 2000; i++)
        {
            var a = generator.Next(40, 20);
            var b = generator.Next(40, 20);
            var c = generator.Next(40, 20);

            Assert.AreEqual((a + b) + c, a + (b + c));
            Assert.AreEqual((a * b) * c, a * (b * c));
            Assert.AreEqual(a * (b + c), (a * b) + (a * c));
            Assert.AreEqual((a - b) * c, (a * c) - (b * c));
            cases++;
        }

        Assert.AreEqual(2000, cases);
    }

    [TestMethod]
    public void Pow()
    {
        var generator = new Oracle.ValueGenerator(3);
        int cases = 0;

        for (int i = 0; i < 600; i++)
        {
            var (m, e) = generator.NextParts(30, 20);
            var value = new BigDecimal(m, e);
            var repeated = BigDecimal.One;

            for (int exponent = 0; exponent <= 12; exponent++)
            {
                var result = BigDecimal.Pow(value, exponent);
                Oracle.AssertValue(BigInteger.Pow(m, exponent), (long)e * exponent, result, $"Pow({value}, {exponent})");
                Assert.AreEqual(repeated, result, $"Pow({value}, {exponent}) vs repeated multiplication");
                repeated *= value;
                cases++;
            }
        }

        Assert.AreEqual(600 * 13, cases);

        // 0^0 is 1 like Math.Pow and BigInteger.Pow.
        Assert.AreEqual(BigDecimal.One, BigDecimal.Pow(BigDecimal.Zero, 0));
        Assert.AreEqual(BigDecimal.Zero, BigDecimal.Pow(BigDecimal.Zero, 5));
        Assert.AreEqual(BigDecimal.MinusOne, BigDecimal.Pow(BigDecimal.MinusOne, 12345));
        Oracle.AssertValue(1, -300, BigDecimal.Pow(new BigDecimal(1, -1), 300), "Pow(0.1, 300)");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Pow(2, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BigDecimal.Pow(0, int.MinValue));
    }

    [TestMethod]
    public void Pow10AndShiftDecimal()
    {
        foreach (int exponent in new[] { 0, 1, -1, 2, 17, -17, 1000, -1000, int.MaxValue, int.MinValue })
        {
            var value = BigDecimal.Pow10(exponent);
            Assert.AreEqual(Oracle.ToRoundTripString(1, exponent), value.ToString("R", Invariant));
            Assert.IsTrue(value.IsPowerOfTen);
            Assert.AreEqual(1, value.Precision);
            Assert.AreEqual(exponent is 0, value.IsOne);
            Assert.AreEqual(new BigDecimal(1, exponent).GetHashCode(), value.GetHashCode());
        }

        var generator = new Oracle.ValueGenerator(4);
        int cases = 0;

        for (int i = 0; i < 3000; i++)
        {
            var (m, e) = generator.NextParts(50, 30);
            int shift = generator.Random.Next(-40, 41);
            var value = new BigDecimal(m, e);

            Oracle.AssertValue(m, (long)e + shift, BigDecimal.ShiftDecimal(value, shift), $"ShiftDecimal({value}, {shift})");
            Assert.AreEqual(value * BigDecimal.Pow10(shift), BigDecimal.ShiftDecimal(value, shift));
            cases++;
        }

        Assert.AreEqual(3000, cases);
    }

    [TestMethod]
    public void Properties()
    {
        var generator = new Oracle.ValueGenerator(5);
        int cases = 0;

        for (int i = 0; i < 6000; i++)
        {
            var (m, e) = generator.NextParts(60, 40);
            var value = new BigDecimal(m, e);
            var (nm, ne) = Oracle.Normalize(m, e);
            string context = Oracle.ToRoundTripString(m, e);

            bool isInteger = nm.IsZero || ne >= 0;

            // An integer is even if its last digit is even (a positive exponent means the last digit is zero).
            bool isEven = isInteger && (nm.IsZero || ne > 0 || nm.IsEven);

            Assert.AreEqual(Oracle.DigitCount(nm), value.Precision, context);
            Assert.AreEqual(ne < 0 ? -ne : 0, value.DecimalPlaces, context);
            Assert.AreEqual(nm.IsOne && ne is 0, value.IsOne, context);
            Assert.AreEqual(nm.IsOne, value.IsPowerOfTen, context);
            Assert.AreEqual(nm.IsZero, value.IsZero, context);
            Assert.AreEqual(nm.Sign, value.Sign, context);
            Assert.AreEqual(isInteger, BigDecimal.IsInteger(value), context);
            Assert.AreEqual(isEven, BigDecimal.IsEvenInteger(value), context);
            Assert.AreEqual(isInteger && !isEven, BigDecimal.IsOddInteger(value), context);
            Assert.AreEqual(nm.Sign < 0, BigDecimal.IsNegative(value), context);
            Assert.AreEqual(nm.Sign >= 0, BigDecimal.IsPositive(value), context);
            cases++;
        }

        Assert.AreEqual(6000, cases);

        // IsPowerOfTen is documented as "0.1, 1, 10, 100, etc." so negative values are not powers of ten.
        Assert.IsTrue(new BigDecimal(1, -1).IsPowerOfTen);
        Assert.IsTrue(((BigDecimal)100).IsPowerOfTen);
        Assert.IsFalse(BigDecimal.Zero.IsPowerOfTen);
        Assert.IsFalse(((BigDecimal)20).IsPowerOfTen);
    }

    [TestMethod]
    public void MagnitudeFunctions()
    {
        // Equal magnitudes return the positive value for the max and the negative value for the min, like Math.MaxMagnitude/MinMagnitude.
        Assert.AreEqual((BigDecimal)5, BigDecimal.MaxMagnitude(5, -5));
        Assert.AreEqual((BigDecimal)5, BigDecimal.MaxMagnitude(-5, 5));
        Assert.AreEqual((BigDecimal)(-5), BigDecimal.MinMagnitude(5, -5));
        Assert.AreEqual((BigDecimal)(-5), BigDecimal.MinMagnitude(-5, 5));

        var generator = new Oracle.ValueGenerator(6);
        int cases = 0;

        for (int i = 0; i < 4000; i++)
        {
            var (m1, e1) = generator.NextParts(30, 20);
            var (m2, e2) = generator.Random.Next(3) is 0 ? (-m1, e1) : generator.NextParts(30, 20);
            var a = new BigDecimal(m1, e1);
            var b = new BigDecimal(m2, e2);
            int magnitude = Oracle.Compare(BigInteger.Abs(m1), e1, BigInteger.Abs(m2), e2);

            var expectedMax = magnitude > 0 ? a : magnitude < 0 ? b : (m1.Sign >= 0 ? a : b);
            var expectedMin = magnitude < 0 ? a : magnitude > 0 ? b : (m1.Sign < 0 ? a : b);

            Assert.AreEqual(expectedMax, BigDecimal.MaxMagnitude(a, b), $"MaxMagnitude({a}, {b})");
            Assert.AreEqual(expectedMin, BigDecimal.MinMagnitude(a, b), $"MinMagnitude({a}, {b})");
            cases++;
        }

        Assert.AreEqual(4000, cases);
    }

    [TestMethod]
    public void EqualValuesFromEveryConstructionPathAreIdentical()
    {
        // Each group contains the same value constructed in different ways.
        BigDecimal[][] groups = [
            [
                1,
                1L,
                1ul,
                (byte)1,
                BigInteger.One,
                1m,
                1.0m,
                1.000000000000000000000000000m,
                (BigDecimal)1.0,
                (BigDecimal)1.0f,
                BigDecimal.FromDouble(1, FloatConversion.Exact),
                BigDecimal.FromDouble(1, FloatConversion.Roundtrip),
                BigDecimal.FromDouble(1, FloatConversion.ParseString),
                BigDecimal.Parse("1.0", Invariant),
                BigDecimal.Parse("10E-1", NumberStyles.Float, Invariant),
                BigDecimal.Parse("0.001E3", NumberStyles.Float, Invariant),
                BigDecimal.Parse("1,000E-3", NumberStyles.Float | NumberStyles.AllowThousands, Invariant),
                new BigDecimal(10, -1),
                new BigDecimal(1000000, -6),
                BigDecimal.One,
                BigDecimal.Pow10(0),
                BigDecimal.DivideExact(3, 3),
                BigDecimal.Divide(7, 7, 5),
                BigDecimal.DivideRounded(10, 10, 5),
                (BigDecimal)0.5m + 0.5m,
                (BigDecimal)0.25m * 4,
                BigDecimal.Round(1.0004m, 3),
                BigDecimal.RoundToPrecision(0.99999m, 2),
                BigDecimal.Ceiling(0.1m),
                BigDecimal.Truncate(1.9m),
                BigDecimal.Floor(1.5m),
                -BigDecimal.MinusOne,
                BigDecimal.Abs(-1),
                BigDecimal.Pow(1, 99),
                BigDecimal.ShiftDecimal(100, -2),
                BigDecimal.TruncateToPrecision(1.09m, 2),
            ],
            [
                100,
                100m,
                100.00m,
                (BigDecimal)100.0,
                (BigDecimal)100.0f,
                BigDecimal.FromDouble(100, FloatConversion.Exact),
                BigDecimal.Parse("100", Invariant),
                BigDecimal.Parse("1E2", NumberStyles.Float, Invariant),
                BigDecimal.Parse("1,00", Invariant),
                new BigDecimal(100, 0),
                new BigDecimal(1, 2),
                BigDecimal.Pow10(2),
                BigDecimal.Pow(10, 2),
                BigDecimal.Pow(-10, 2),
                (BigDecimal)99 + 1,
                BigDecimal.Round(99.5m, 0),
                BigDecimal.Round(149, -2),
                BigDecimal.RoundToPrecision(99.9m, 2),
                BigDecimal.DivideExact(1, 0.01m),
            ],
            [
                -0.025m,
                -0.0250m,
                (BigDecimal)(-0.025),
                BigDecimal.Parse("-25E-3", NumberStyles.Float, Invariant),
                BigDecimal.Parse("(0.025)", NumberStyles.Number | NumberStyles.AllowParentheses, Invariant),
                BigDecimal.Parse("0.0250-", Invariant),
                new BigDecimal(-250, -4),
                BigDecimal.DivideExact(-1, 40),
                (BigDecimal)(-1) / 40,
                BigDecimal.Divide(1, -40, 10),
                BigDecimal.Round(-0.02501m, 3),
            ],
            [
                default,
                BigDecimal.Zero,
                0,
                0m,
                0.000m,
                -0.000m,
                new decimal(0, 0, 0, true, 5),
                (BigDecimal)0.0,
                (BigDecimal)(-0.0),
                (BigDecimal)(-0.0f),
                BigDecimal.FromDouble(-0.0, FloatConversion.Exact),
                BigDecimal.Parse("0", Invariant),
                BigDecimal.Parse("-0.000", Invariant),
                BigDecimal.Parse("0E+5", NumberStyles.Float, Invariant),
                new BigDecimal(0, 12345),
                new BigDecimal(BigInteger.Zero, int.MinValue),
                -BigDecimal.Zero,
                (BigDecimal)5 - 5,
                (BigDecimal)5 * 0,
                BigDecimal.Pow(0, 3),
                BigDecimal.Round(0.4m, 0),
                BigDecimal.Round(-0.4m, 0),
                BigDecimal.Truncate(-0.9m),
                BigDecimal.Ceiling(-0.9m),
                BigDecimal.DivideRounded(-1, 3, 0),
                BigDecimal.ShiftDecimal(0, 100),
            ],
        ];

        foreach (var group in groups)
        {
            var canonical = group[0];
            string canonicalString = canonical.ToString(null, Invariant);
            string canonicalRoundTrip = canonical.ToString("R", Invariant);
            Oracle.Decompose(canonical);

            for (int i = 0; i < group.Length; i++)
            {
                var value = group[i];
                string context = $"{canonicalString} group, item {i}";

                Assert.IsTrue(value == canonical, context);
                Assert.IsFalse(value != canonical, context);
                Assert.IsTrue(value.Equals(canonical), context);
                Assert.IsTrue(value.Equals((object)canonical), context);
                Assert.AreEqual(0, value.CompareTo(canonical), context);
                Assert.AreEqual(canonical.GetHashCode(), value.GetHashCode(), context);
                Assert.AreEqual(canonical.Precision, value.Precision, context);
                Assert.AreEqual(canonical.DecimalPlaces, value.DecimalPlaces, context);
                Assert.AreEqual(canonicalString, value.ToString(null, Invariant), context);
                Assert.AreEqual(canonicalRoundTrip, value.ToString("R", Invariant), context);
                Assert.AreEqual(canonical.ToString("E5", Invariant), value.ToString("E5", Invariant), context);
                Oracle.Decompose(value);
            }
        }
    }

    [TestMethod]
    public void DefaultBehavesAsZero()
    {
        BigDecimal zero = default;

        Assert.IsTrue(zero.IsZero);
        Assert.AreEqual(0, zero.Sign);
        Assert.AreEqual(1, zero.Precision);
        Assert.AreEqual(0, zero.DecimalPlaces);
        Assert.IsFalse(zero.IsOne);
        Assert.IsFalse(zero.IsPowerOfTen);
        Assert.IsTrue(BigDecimal.IsInteger(zero));
        Assert.IsTrue(BigDecimal.IsEvenInteger(zero));
        Assert.IsFalse(BigDecimal.IsOddInteger(zero));
        Assert.IsFalse(BigDecimal.IsNegative(zero));
        Assert.IsTrue(BigDecimal.IsPositive(zero));

        Assert.AreEqual("0", zero.ToString(null, Invariant));
        Assert.AreEqual("0", zero.ToString("R", Invariant));
        Assert.AreEqual("0.00", zero.ToString("F2", Invariant));
        Assert.AreEqual("0.000E+000", zero.ToString("E3", Invariant));
        Assert.AreEqual("0", zero.ToString("G5", Invariant));
        Assert.AreEqual("¤0.00", zero.ToString("C", Invariant));
        Assert.AreEqual("0.00 %", zero.ToString("P", Invariant));

        var five = (BigDecimal)5;
        Assert.AreEqual(five, zero + five);
        Assert.AreEqual(five, five + zero);
        Assert.AreEqual(-five, zero - five);
        Assert.AreEqual(zero, zero * five);
        Assert.AreEqual(zero, zero / five);
        Assert.AreEqual(zero, BigDecimal.Divide(zero, five, 10));
        Assert.AreEqual(zero, BigDecimal.DivideExact(zero, five));
        Assert.AreEqual(zero, BigDecimal.DivideRounded(zero, five, 3));
        Assert.AreEqual(BigDecimal.One, zero + 1);
        Assert.AreEqual(BigDecimal.MinusOne, zero - 1);
        Assert.AreEqual(zero, -zero);
        Assert.AreEqual(zero, BigDecimal.Abs(zero));
        Assert.AreEqual(zero, BigDecimal.Round(zero, 5));
        Assert.AreEqual(zero, BigDecimal.Round(zero, -5, RoundingMode.AwayFromZero));
        Assert.AreEqual(zero, BigDecimal.RoundToPrecision(zero, 3, RoundingMode.AwayFromZero));
        Assert.AreEqual(zero, BigDecimal.TruncateToPrecision(zero, 1));
        Assert.AreEqual(zero, BigDecimal.Floor(zero));
        Assert.AreEqual(zero, BigDecimal.Ceiling(zero));
        Assert.AreEqual(zero, BigDecimal.Truncate(zero));
        Assert.AreEqual(zero, BigDecimal.ShiftDecimal(zero, 10));
        Assert.AreEqual(BigDecimal.One, BigDecimal.Pow(zero, 0));
        var otherZero = BigDecimal.Zero;
        Assert.IsTrue(zero < five && five > zero && zero > -five && zero <= otherZero && zero >= otherZero && !(zero < otherZero) && !(zero > otherZero));
        Assert.AreEqual(0, zero.CompareTo(BigDecimal.Zero));
        Assert.AreEqual(BigDecimal.Zero.GetHashCode(), zero.GetHashCode());

        Assert.AreEqual(0m, (decimal)zero);
        Assert.AreEqual(BigInteger.Zero, (BigInteger)zero);
        Assert.AreEqual(0, (int)zero);
        Assert.AreEqual(0ul, (ulong)zero);

        Assert.ThrowsExactly<DivideByZeroException>(() => five / zero);
        Assert.ThrowsExactly<DivideByZeroException>(() => zero / zero);
    }

    [TestMethod]
    public void IsPositiveIncludesZero()
    {
        // Matches INumberBase<T>.IsPositive ("zero or a positive real number"), like int, BigInteger and decimal. IsNegative stays false for zero.
        Assert.IsTrue(BigDecimal.IsPositive(BigDecimal.Zero));
        Assert.IsTrue(BigDecimal.IsPositive(BigDecimal.One));
        Assert.IsTrue(BigDecimal.IsPositive(BigDecimal.Pow10(-100)));
        Assert.IsTrue(BigDecimal.IsPositive(BigDecimal.Pow10(100)));
        Assert.IsFalse(BigDecimal.IsPositive(BigDecimal.MinusOne));
        Assert.IsFalse(BigDecimal.IsPositive(-BigDecimal.Pow10(-100)));
        Assert.IsFalse(BigDecimal.IsPositive(-BigDecimal.Pow10(100)));

        Assert.IsFalse(BigDecimal.IsNegative(BigDecimal.Zero));
        Assert.IsFalse(BigDecimal.IsNegative(BigDecimal.One));
        Assert.IsTrue(BigDecimal.IsNegative(BigDecimal.MinusOne));
    }

    [TestMethod]
    public void StaticMembers()
    {
        Oracle.AssertValue(0, 0, BigDecimal.Zero, "Zero");
        Oracle.AssertValue(1, 0, BigDecimal.One, "One");
        Oracle.AssertValue(-1, 0, BigDecimal.MinusOne, "MinusOne");
        Assert.AreEqual(50, BigDecimal.MaxExtendedDivisionPrecision);

        // IComparable: null sorts first, other types are not comparable. This matches the BCL numeric types.
        IComparable comparable = (BigDecimal)5;
        Assert.AreEqual(1, Math.Sign(comparable.CompareTo(null)));
        Assert.AreEqual(1, Math.Sign(comparable.CompareTo((BigDecimal)4)));
        Assert.AreEqual(0, comparable.CompareTo((BigDecimal)5));
        Assert.AreEqual(-1, Math.Sign(comparable.CompareTo((BigDecimal)6)));
        Assert.AreEqual(1, Math.Sign(((IComparable)5m).CompareTo(null)));
        Assert.AreEqual(1, Math.Sign(((IComparable)BigInteger.One).CompareTo(null)));

        foreach (object other in new object[] { 5, 5m, 5.0, BigInteger.One, "5", new object() })
        {
            Assert.ThrowsExactly<ArgumentException>(() => ((IComparable)5m).CompareTo(other is decimal ? 5 : other), $"decimal vs {other.GetType()}");
            Assert.ThrowsExactly<ArgumentException>(() => ((IComparable)BigInteger.One).CompareTo(other is BigInteger ? 5 : other), $"BigInteger vs {other.GetType()}");

            var ex = Assert.ThrowsExactly<ArgumentException>(() => comparable.CompareTo(other), other.GetType().ToString());
            Assert.AreEqual("obj", ex.ParamName);
        }

        Assert.IsFalse(((BigDecimal)5).Equals((object)5));
        Assert.IsFalse(((BigDecimal)5).Equals((object)5m));
        Assert.IsFalse(((BigDecimal)5).Equals(null));
    }

    private static void Check(Oracle.Failures failures, BigInteger mantissa, long exponent, BigDecimal actual, string context)
    {
        var (m, e) = Oracle.Normalize(mantissa, exponent);
        var (am, ae) = Oracle.Decompose(actual);
        failures.Check(m == am && e == ae && Oracle.DigitCount(m) == actual.Precision, () => $"{context}: expected {Oracle.ToRoundTripString(m, e)}, actual {actual.ToString("R", Invariant)}, precision {actual.Precision}");
    }
}
