#if NET

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the generic math interface members (other than the conversions, see <see cref="GenericMathConversionTests"/>) through generic methods so that the
/// static abstract and default interface implementations really run. Where possible the same generic method is also run with <see cref="decimal"/> as a
/// differential oracle.
/// </summary>
[PrefixTestClass]
public class GenericMathSurfaceTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly decimal[] Values = [
        0m,
        1m,
        -1m,
        2m,
        -2m,
        3m,
        -3m,
        10m,
        -10m,
        100m,
        0.5m,
        -0.5m,
        1.5m,
        -1.5m,
        2.5m,
        -2.5m,
        0.1m,
        -0.1m,
        123.456m,
        -123.456m,
        7.9m,
        1000000m,
        0.0000000000000000000000000001m,
        -0.0000000000000000000000000001m,
        79228162514264337593543950335m,
        -79228162514264337593543950335m,
        12345678901234567890.12345678m,
        4.0000000000000000000000000001m,
        5E+20m,
    ];

    [TestMethod]
    public void PredicatesMatchDecimal()
    {
        foreach (decimal d in Values)
        {
            // decimal.IsCanonical is false for values with trailing zeros, which BigDecimal never has, so the decimals here have none.
            bool[] expected = Predicates(d);
            bool[] actual = Predicates((BigDecimal)d);

            CollectionAssert.AreEqual(expected, actual, $"{d}");
        }

        // BigDecimal specific: values beyond the range of decimal.
        foreach (var value in new[] { BigDecimal.Pow10(100), -BigDecimal.Pow10(-100), new BigDecimal(3, int.MaxValue), new BigDecimal(-5, int.MinValue) })
        {
            bool[] predicates = Predicates(value);
            Assert.IsTrue(predicates[0] && !predicates[1] && predicates[3] && !predicates[4] && !predicates[5] && !predicates[7] && !predicates[9] && predicates[10] && !predicates[13] && predicates[14] && !predicates[15] && !predicates[16], $"{value:E3}");
        }

        Assert.IsTrue(IsEvenInteger(BigDecimal.Pow10(100)));
        Assert.IsTrue(IsInteger(BigDecimal.Pow10(100)));
        Assert.IsFalse(IsOddInteger(BigDecimal.Pow10(100)));
        Assert.IsFalse(IsInteger(-BigDecimal.Pow10(-100)));
        Assert.IsTrue(IsOddInteger(BigDecimal.Pow10(100) + 1));
    }

    [TestMethod]
    public void IsPositiveIncludesZero()
    {
        // INumberBase<T>.IsPositive is "zero or a positive real number" and IsNegative is false for zero, the same as int, BigInteger and decimal.
        Assert.IsTrue(IsPositive(0) && IsPositive(BigInteger.Zero) && IsPositive(0m));
        Assert.IsTrue(IsPositive(BigDecimal.Zero));
        Assert.IsTrue(IsPositive(BigDecimal.One));
        Assert.IsTrue(IsPositive(BigDecimal.Pow10(-100)));
        Assert.IsFalse(IsPositive(BigDecimal.MinusOne));
        Assert.IsFalse(IsPositive(-BigDecimal.Pow10(-100)));

        Assert.IsFalse(IsNegative(BigDecimal.Zero));
        Assert.IsFalse(IsNegative(BigDecimal.One));
        Assert.IsTrue(IsNegative(BigDecimal.MinusOne));
    }

    [TestMethod]
    public void NumberFunctionsMatchDecimal()
    {
        foreach (decimal x in Values)
        {
            BigDecimal bx = x;

            Assert.AreEqual((BigDecimal)GenericAbs(x), GenericAbs(bx), $"Abs({x})");
            Assert.AreEqual(GenericSign(x), GenericSign(bx), $"Sign({x})");
            Assert.AreEqual((BigDecimal)GenericCeiling(x), GenericCeiling(bx), $"Ceiling({x})");
            Assert.AreEqual((BigDecimal)GenericFloor(x), GenericFloor(bx), $"Floor({x})");
            Assert.AreEqual((BigDecimal)GenericTruncate(x), GenericTruncate(bx), $"Truncate({x})");
            Assert.AreEqual((BigDecimal)GenericNegate(x), GenericNegate(bx), $"-{x}");
            Assert.AreEqual((BigDecimal)GenericPlus(x), GenericPlus(bx), $"+{x}");

            if (Math.Abs(x) < 1E+28m)
            {
                Assert.AreEqual((BigDecimal)GenericIncrement(x), GenericIncrement(bx), $"++{x}");
                Assert.AreEqual((BigDecimal)GenericDecrement(x), GenericDecrement(bx), $"--{x}");
            }

            foreach (decimal y in Values)
            {
                BigDecimal by = y;
                string context = $"{x}, {y}";

                Assert.AreEqual((BigDecimal)GenericMaxMagnitude(x, y), GenericMaxMagnitude(bx, by), "MaxMagnitude " + context);
                Assert.AreEqual((BigDecimal)GenericMinMagnitude(x, y), GenericMinMagnitude(bx, by), "MinMagnitude " + context);
                Assert.AreEqual((BigDecimal)GenericMaxMagnitudeNumber(x, y), GenericMaxMagnitudeNumber(bx, by), "MaxMagnitudeNumber " + context);
                Assert.AreEqual((BigDecimal)GenericMinMagnitudeNumber(x, y), GenericMinMagnitudeNumber(bx, by), "MinMagnitudeNumber " + context);
                Assert.AreEqual((BigDecimal)GenericMax(x, y), GenericMax(bx, by), "Max " + context);
                Assert.AreEqual((BigDecimal)GenericMin(x, y), GenericMin(bx, by), "Min " + context);
                Assert.AreEqual((BigDecimal)GenericMaxNumber(x, y), GenericMaxNumber(bx, by), "MaxNumber " + context);
                Assert.AreEqual((BigDecimal)GenericMinNumber(x, y), GenericMinNumber(bx, by), "MinNumber " + context);
                Assert.AreEqual((BigDecimal)GenericCopySign(x, y), GenericCopySign(bx, by), "CopySign " + context);
                CollectionAssert.AreEqual(Comparisons(x, y), Comparisons(bx, by), "comparisons " + context);

                // Sums, differences and products that are exact in decimal.
                if (bx.Precision + by.Precision <= 28 && Math.Abs(x) < 1E+12m && Math.Abs(y) < 1E+12m && (x == 0 || Math.Abs(x) > 1E-10m) && (y == 0 || Math.Abs(y) > 1E-10m))
                {
                    Assert.AreEqual((BigDecimal)GenericAdd(x, y), GenericAdd(bx, by), "+ " + context);
                    Assert.AreEqual((BigDecimal)GenericSubtract(x, y), GenericSubtract(bx, by), "- " + context);
                    Assert.AreEqual((BigDecimal)GenericMultiply(x, y), GenericMultiply(bx, by), "* " + context);
                }

                // The generic division operator is the same as the BigDecimal operator.
                if (y != 0)
                    Assert.AreEqual(bx / by, GenericDivide(bx, by), "/ " + context);

                foreach (decimal z in new[] { -2m, 0m, 1.5m })
                {
                    decimal min = Math.Min(y, z);
                    decimal max = Math.Max(y, z);
                    Assert.AreEqual((BigDecimal)GenericClamp(x, min, max), GenericClamp(bx, (BigDecimal)min, (BigDecimal)max), $"Clamp({x}, {min}, {max})");
                }
            }
        }

        Assert.ThrowsExactly<ArgumentException>(() => GenericClamp(1m, 3m, 2m));
        Assert.ThrowsExactly<ArgumentException>(() => GenericClamp((BigDecimal)1, 3, 2));
    }

    [TestMethod]
    public void ConstantsAndIdentities()
    {
        Assert.AreEqual(BigDecimal.Zero, GetZero<BigDecimal>());
        Assert.AreEqual(BigDecimal.One, GetOne<BigDecimal>());
        Assert.AreEqual(BigDecimal.MinusOne, GetNegativeOne<BigDecimal>());
        Assert.AreEqual(BigDecimal.Zero, GetAdditiveIdentity<BigDecimal>());
        Assert.AreEqual(BigDecimal.One, GetMultiplicativeIdentity<BigDecimal>());
        Assert.AreEqual(GetRadix<decimal>(), GetRadix<BigDecimal>());
        Assert.AreEqual(10, GetRadix<BigDecimal>());

        // The constants are correctly rounded to 50 significant digits (see FloatingPointConstantsTests for the exact digits). E rounds up to a value that
        // ends with three zeros, so its normalized precision is 47.
        var unit = BigDecimal.Pow10(-49);
        var trueE = BigDecimal.Parse("2.71828182845904523536028747135266249775724709369995957496697", Invariant);
        var truePi = BigDecimal.Parse("3.14159265358979323846264338327950288419716939937510582097494", Invariant);
        var trueTau = BigDecimal.Parse("6.28318530717958647692528676655900576839433879875021164194989", Invariant);

        Assert.IsTrue(BigDecimal.Abs(GetE<BigDecimal>() - trueE) <= unit / 2, GetE<BigDecimal>().ToString());
        Assert.IsTrue(BigDecimal.Abs(GetPi<BigDecimal>() - truePi) <= unit / 2, GetPi<BigDecimal>().ToString());
        Assert.IsTrue(BigDecimal.Abs(GetTau<BigDecimal>() - trueTau) <= unit / 2, GetTau<BigDecimal>().ToString());
        Assert.AreEqual(50, GetPi<BigDecimal>().Precision);
        Assert.AreEqual(50, GetTau<BigDecimal>().Precision);
        Assert.AreEqual(47, GetE<BigDecimal>().Precision);

        // The decimal constants agree to their precision.
        Assert.AreEqual((BigDecimal)GetE<decimal>(), BigDecimal.Round(GetE<BigDecimal>(), 28));
        Assert.AreEqual((BigDecimal)GetPi<decimal>(), BigDecimal.Round(GetPi<BigDecimal>(), 28));
        Assert.AreEqual((BigDecimal)GetTau<decimal>(), BigDecimal.Round(GetTau<BigDecimal>(), 28));

        // The lazily initialized constants are stable.
        Assert.AreEqual(GetPi<BigDecimal>(), GetPi<BigDecimal>());
        Assert.AreEqual(GetE<BigDecimal>(), GetE<BigDecimal>());
    }

    [TestMethod]
    public void ParsingMatchesDecimal()
    {
        string[] inputs = ["0", "-1.5", " 1,234.5 ", "(5)", "1E5", "-1.5e-3", "¤12.50", "garbage", string.Empty, "1.2.3", "5-", " +7 "];
        NumberStyles[] styles = [NumberStyles.Number, NumberStyles.Float, NumberStyles.Currency, NumberStyles.Any, NumberStyles.Integer];

        foreach (string s in inputs)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(s);

            foreach (var style in styles)
            {
                string context = $"'{s}' {style}";
                bool expectedSuccess = decimal.TryParse(s, style, Invariant, out decimal expected);

                Assert.AreEqual(expectedSuccess, TryParseString<BigDecimal>(s, style, out var result), context);
                Assert.AreEqual(expectedSuccess ? expected : BigDecimal.Zero, result, context);
                Assert.AreEqual(expectedSuccess, TryParseSpan<BigDecimal>(s.AsSpan(), style, out result), context);
                Assert.AreEqual(expectedSuccess ? expected : BigDecimal.Zero, result, context);
                Assert.AreEqual(expectedSuccess, TryParseUtf8<BigDecimal>(utf8, style, out result), context);
                Assert.AreEqual(expectedSuccess ? expected : BigDecimal.Zero, result, context);

                if (expectedSuccess)
                {
                    Assert.AreEqual((BigDecimal)expected, ParseString<BigDecimal>(s, style), context);
                    Assert.AreEqual((BigDecimal)expected, ParseSpan<BigDecimal>(s.AsSpan(), style), context);
                    Assert.AreEqual((BigDecimal)expected, ParseUtf8<BigDecimal>(utf8, style), context);
                }
                else
                {
                    Assert.ThrowsExactly<FormatException>(() => ParseString<BigDecimal>(s, style), context);
                    Assert.ThrowsExactly<FormatException>(() => ParseSpan<BigDecimal>(s.AsSpan(), style), context);
                    Assert.ThrowsExactly<FormatException>(() => ParseUtf8<BigDecimal>(utf8, style), context);
                }
            }

            // IParsable and ISpanParsable use the Number style for both types.
            bool numberSuccess = decimal.TryParse(s, NumberStyles.Number, Invariant, out decimal numberExpected);
            Assert.AreEqual(numberSuccess, TryParseParsable<BigDecimal>(s, out var parsableResult), s);
            Assert.AreEqual(numberSuccess ? numberExpected : BigDecimal.Zero, parsableResult, s);
            Assert.AreEqual(numberSuccess, TryParseSpanParsable<BigDecimal>(s.AsSpan(), out parsableResult), s);
            Assert.AreEqual(numberSuccess, TryParseUtf8Parsable<BigDecimal>(utf8, out parsableResult), s);

            if (numberSuccess)
            {
                Assert.AreEqual((BigDecimal)numberExpected, ParseParsable<BigDecimal>(s), s);
                Assert.AreEqual((BigDecimal)numberExpected, ParseSpanParsable<BigDecimal>(s.AsSpan()), s);
                Assert.AreEqual((BigDecimal)numberExpected, ParseUtf8Parsable<BigDecimal>(utf8), s);
            }
        }

        // Unsupported styles are rejected through the interfaces too.
        Assert.Throws<ArgumentException>(() => ParseString<BigDecimal>("1", NumberStyles.HexNumber));
        Assert.Throws<ArgumentException>(() => TryParseUtf8<BigDecimal>("1"u8.ToArray(), NumberStyles.HexNumber, out _));
    }

    [TestMethod]
    public void Utf8FormattingDestinationSizes()
    {
        var generator = new Oracle.ValueGenerator(70);

        for (int i = 0; i < 100; i++)
        {
            var value = generator.Next(60, 30);

            foreach (var (name, info) in FormattingTestData.FormatInfos)
            {
                foreach (string format in FormattingTestData.StandardFormats)
                {
                    byte[] expected = Encoding.UTF8.GetBytes(value.ToString(format, info));
                    string context = $"{value:R} '{format}' {name}";

                    byte[] exact = new byte[expected.Length];
                    Assert.IsTrue(TryFormatUtf8(value, exact, format, info, out int written), context);
                    Assert.AreEqual(expected.Length, written, context);
                    CollectionAssert.AreEqual(expected, exact, context);

                    Assert.IsFalse(TryFormatUtf8(value, new byte[expected.Length - 1], format, info, out _), context);
                    Assert.IsFalse(TryFormatUtf8(value, [], format, info, out _), context);

                    char[] chars = new char[expected.Length * 2];
                    Assert.IsTrue(TryFormatChars(value, chars, format, info, out written), context);
                    Assert.AreEqual(value.ToString(format, info), new string(chars, 0, written), context);
                    Assert.AreEqual(value.ToString(format, info), FormatViaFormattable(value, format, info), context);
                }
            }
        }
    }

    [TestMethod]
    public void ExponentAndSignificandMembers()
    {
        var generator = new Oracle.ValueGenerator(71);
        var values = new List<BigDecimal> { BigDecimal.Zero, BigDecimal.One, BigDecimal.MinusOne, new BigDecimal(1, int.MaxValue), new BigDecimal(-1, int.MinValue), 255, -256, 32768, -32769 };

        for (int i = 0; i < 500; i++)
            values.Add(generator.Next(60, 1000));

        foreach (var value in values)
        {
            var (mantissa, exponent) = Oracle.Decompose(value);
            string context = value.ToString("R", Invariant);

            int exponentByteCount = GetExponentByteCount(value);
            Assert.AreEqual(sizeof(int), exponentByteCount, context);
            Assert.AreEqual(ShortestBitLength(exponent), GetExponentShortestBitLength(value), context);

            byte[] buffer = new byte[exponentByteCount];
            Assert.IsTrue(TryWriteExponentLittleEndian(value, buffer, out int written), context);
            Assert.AreEqual(exponentByteCount, written, context);
            Assert.AreEqual(exponent, BitConverter.ToInt32(buffer, 0), context);

            Assert.IsTrue(TryWriteExponentBigEndian(value, buffer, out written), context);
            Array.Reverse(buffer);
            Assert.AreEqual(exponent, BitConverter.ToInt32(buffer, 0), context);
            Assert.IsFalse(TryWriteExponentLittleEndian(value, new byte[exponentByteCount - 1], out _), context);
            Assert.IsFalse(TryWriteExponentBigEndian(value, new byte[exponentByteCount - 1], out _), context);

            int significandByteCount = GetSignificandByteCount(value);
            Assert.IsTrue(significandByteCount >= mantissa.GetByteCount(), context);
            Assert.IsTrue(GetSignificandBitLength(value) >= mantissa.GetBitLength(), context);

            buffer = new byte[significandByteCount];
            Assert.IsTrue(TryWriteSignificandLittleEndian(value, buffer, out written), context);
            Assert.AreEqual(significandByteCount, written, context);
            Assert.AreEqual(mantissa, new BigInteger(buffer), context);

            Assert.IsTrue(TryWriteSignificandBigEndian(value, buffer, out written), context);
            Assert.AreEqual(significandByteCount, written, context);
            Assert.AreEqual(mantissa, new BigInteger(buffer, isBigEndian: true), context);

            if (significandByteCount > 0)
                Assert.IsFalse(TryWriteSignificandLittleEndian(value, new byte[significandByteCount - 1], out _), context);
        }
    }

    [TestMethod]
    public void CreateSanity()
    {
        // The conversions are covered in detail by GenericMathConversionTests; this checks a few representative ones through generic code.
        Assert.AreEqual((BigDecimal)1.5m, CreateChecked<BigDecimal, decimal>(1.5m));
        Assert.AreEqual((BigDecimal)(-7), CreateSaturating<BigDecimal, int>(-7));
        Assert.AreEqual(BigDecimal.Pow10(30), CreateTruncating<BigDecimal, BigInteger>(BigInteger.Pow(10, 30)));
        Assert.AreEqual(BigDecimal.Parse("0.1", Invariant), CreateChecked<BigDecimal, double>(0.1));
        Assert.AreEqual(1.5m, CreateChecked<decimal, BigDecimal>(BigDecimal.Parse("1.5", Invariant)));
        Assert.AreEqual(-2, CreateChecked<int, BigDecimal>(BigDecimal.Parse("-2.9", Invariant)));
        Assert.AreEqual(int.MaxValue, CreateSaturating<int, BigDecimal>(BigDecimal.Pow10(20)));
        Assert.AreEqual(long.MinValue, CreateTruncating<long, BigDecimal>(-BigDecimal.Pow10(20)));
        Assert.AreEqual(decimal.MaxValue, CreateSaturating<decimal, BigDecimal>(BigDecimal.Pow10(40)));
        Assert.ThrowsExactly<OverflowException>(() => CreateChecked<decimal, BigDecimal>(BigDecimal.Pow10(40)));
        Assert.ThrowsExactly<OverflowException>(() => CreateChecked<byte, BigDecimal>(256));
        Assert.AreEqual(BigDecimal.Parse("1.5", Invariant), CreateChecked<BigDecimal, BigDecimal>(BigDecimal.Parse("1.5", Invariant)));
    }

    private static int ShortestBitLength(int value)
    {
        // The number of bits in the shortest two's complement representation, not counting the sign bit for positive values (like int.GetShortestBitLength).
        int bits = 0;
        int v = value < 0 ? ~value : value;

        while (v is not 0)
        {
            bits++;
            v >>= 1;
        }

        return value < 0 ? bits + 1 : bits;
    }

    private static bool[] Predicates<T>(T x) where T : INumberBase<T> => [
        T.IsCanonical(x),
        T.IsComplexNumber(x),
        T.IsEvenInteger(x),
        T.IsFinite(x),
        T.IsImaginaryNumber(x),
        T.IsInfinity(x),
        T.IsInteger(x),
        T.IsNaN(x),
        T.IsNegative(x),
        T.IsNegativeInfinity(x),
        T.IsNormal(x),
        T.IsOddInteger(x),
        T.IsPositive(x),
        T.IsPositiveInfinity(x),
        T.IsRealNumber(x),
        T.IsSubnormal(x),
        T.IsZero(x),
    ];

    private static bool[] Comparisons<T>(T x, T y) where T : INumber<T> => [x == y, x != y, x < y, x > y, x <= y, x >= y, x.CompareTo(y) < 0, x.CompareTo(y) > 0, x.Equals(y)];

    private static bool IsInteger<T>(T x) where T : INumberBase<T> => T.IsInteger(x);

    private static bool IsEvenInteger<T>(T x) where T : INumberBase<T> => T.IsEvenInteger(x);

    private static bool IsOddInteger<T>(T x) where T : INumberBase<T> => T.IsOddInteger(x);

    private static bool IsPositive<T>(T x) where T : INumberBase<T> => T.IsPositive(x);

    private static bool IsNegative<T>(T x) where T : INumberBase<T> => T.IsNegative(x);

    private static T GenericAbs<T>(T x) where T : INumberBase<T> => T.Abs(x);

    private static int GenericSign<T>(T x) where T : INumber<T> => T.Sign(x);

    private static T GenericCeiling<T>(T x) where T : IFloatingPoint<T> => T.Ceiling(x);

    private static T GenericFloor<T>(T x) where T : IFloatingPoint<T> => T.Floor(x);

    private static T GenericTruncate<T>(T x) where T : IFloatingPoint<T> => T.Truncate(x);

    private static T GenericNegate<T>(T x) where T : IUnaryNegationOperators<T, T> => -x;

    private static T GenericPlus<T>(T x) where T : IUnaryPlusOperators<T, T> => +x;

    private static T GenericIncrement<T>(T x) where T : IIncrementOperators<T> => ++x;

    private static T GenericDecrement<T>(T x) where T : IDecrementOperators<T> => --x;

    private static T GenericAdd<T>(T x, T y) where T : IAdditionOperators<T, T, T> => x + y;

    private static T GenericSubtract<T>(T x, T y) where T : ISubtractionOperators<T, T, T> => x - y;

    private static T GenericMultiply<T>(T x, T y) where T : IMultiplyOperators<T, T, T> => x * y;

    private static T GenericDivide<T>(T x, T y) where T : IDivisionOperators<T, T, T> => x / y;

    private static T GenericMaxMagnitude<T>(T x, T y) where T : INumberBase<T> => T.MaxMagnitude(x, y);

    private static T GenericMinMagnitude<T>(T x, T y) where T : INumberBase<T> => T.MinMagnitude(x, y);

    private static T GenericMaxMagnitudeNumber<T>(T x, T y) where T : INumberBase<T> => T.MaxMagnitudeNumber(x, y);

    private static T GenericMinMagnitudeNumber<T>(T x, T y) where T : INumberBase<T> => T.MinMagnitudeNumber(x, y);

    private static T GenericMax<T>(T x, T y) where T : INumber<T> => T.Max(x, y);

    private static T GenericMin<T>(T x, T y) where T : INumber<T> => T.Min(x, y);

    private static T GenericMaxNumber<T>(T x, T y) where T : INumber<T> => T.MaxNumber(x, y);

    private static T GenericMinNumber<T>(T x, T y) where T : INumber<T> => T.MinNumber(x, y);

    private static T GenericCopySign<T>(T x, T y) where T : INumber<T> => T.CopySign(x, y);

    private static T GenericClamp<T>(T x, T min, T max) where T : INumber<T> => T.Clamp(x, min, max);

    private static T GetZero<T>() where T : INumberBase<T> => T.Zero;

    private static T GetOne<T>() where T : INumberBase<T> => T.One;

    private static T GetNegativeOne<T>() where T : ISignedNumber<T> => T.NegativeOne;

    private static T GetAdditiveIdentity<T>() where T : IAdditiveIdentity<T, T> => T.AdditiveIdentity;

    private static T GetMultiplicativeIdentity<T>() where T : IMultiplicativeIdentity<T, T> => T.MultiplicativeIdentity;

    private static int GetRadix<T>() where T : INumberBase<T> => T.Radix;

    private static T GetE<T>() where T : IFloatingPointConstants<T> => T.E;

    private static T GetPi<T>() where T : IFloatingPointConstants<T> => T.Pi;

    private static T GetTau<T>() where T : IFloatingPointConstants<T> => T.Tau;

    private static T ParseString<T>(string s, NumberStyles style) where T : INumberBase<T> => T.Parse(s, style, Invariant);

    private static T ParseSpan<T>(ReadOnlySpan<char> s, NumberStyles style) where T : INumberBase<T> => T.Parse(s, style, Invariant);

    private static T ParseUtf8<T>(byte[] utf8, NumberStyles style) where T : INumberBase<T> => T.Parse(utf8.AsSpan(), style, Invariant);

    private static bool TryParseString<T>(string s, NumberStyles style, out T result) where T : INumberBase<T> => T.TryParse(s, style, Invariant, out result!);

    private static bool TryParseSpan<T>(ReadOnlySpan<char> s, NumberStyles style, out T result) where T : INumberBase<T> => T.TryParse(s, style, Invariant, out result!);

    private static bool TryParseUtf8<T>(byte[] utf8, NumberStyles style, out T result) where T : INumberBase<T> => T.TryParse(utf8.AsSpan(), style, Invariant, out result!);

    private static T ParseParsable<T>(string s) where T : IParsable<T> => T.Parse(s, Invariant);

    private static T ParseSpanParsable<T>(ReadOnlySpan<char> s) where T : ISpanParsable<T> => T.Parse(s, Invariant);

    private static T ParseUtf8Parsable<T>(byte[] utf8) where T : IUtf8SpanParsable<T> => T.Parse(utf8, Invariant);

    private static bool TryParseParsable<T>(string s, out T result) where T : IParsable<T> => T.TryParse(s, Invariant, out result!);

    private static bool TryParseSpanParsable<T>(ReadOnlySpan<char> s, out T result) where T : ISpanParsable<T> => T.TryParse(s, Invariant, out result!);

    private static bool TryParseUtf8Parsable<T>(byte[] utf8, out T result) where T : IUtf8SpanParsable<T> => T.TryParse(utf8, Invariant, out result!);

    private static bool TryFormatUtf8<T>(T value, Span<byte> destination, string format, IFormatProvider provider, out int bytesWritten) where T : IUtf8SpanFormattable
    {
        return value.TryFormat(destination, out bytesWritten, format.AsSpan(), provider);
    }

    private static bool TryFormatChars<T>(T value, Span<char> destination, string format, IFormatProvider provider, out int charsWritten) where T : ISpanFormattable
    {
        return value.TryFormat(destination, out charsWritten, format.AsSpan(), provider);
    }

    private static string FormatViaFormattable<T>(T value, string format, IFormatProvider provider) where T : IFormattable => value.ToString(format, provider);

    private static int GetExponentByteCount<T>(T value) where T : IFloatingPoint<T> => value.GetExponentByteCount();

    private static int GetExponentShortestBitLength<T>(T value) where T : IFloatingPoint<T> => value.GetExponentShortestBitLength();

    private static int GetSignificandBitLength<T>(T value) where T : IFloatingPoint<T> => value.GetSignificandBitLength();

    private static int GetSignificandByteCount<T>(T value) where T : IFloatingPoint<T> => value.GetSignificandByteCount();

    private static bool TryWriteExponentBigEndian<T>(T value, Span<byte> destination, out int written) where T : IFloatingPoint<T> => value.TryWriteExponentBigEndian(destination, out written);

    private static bool TryWriteExponentLittleEndian<T>(T value, Span<byte> destination, out int written) where T : IFloatingPoint<T> => value.TryWriteExponentLittleEndian(destination, out written);

    private static bool TryWriteSignificandBigEndian<T>(T value, Span<byte> destination, out int written) where T : IFloatingPoint<T> => value.TryWriteSignificandBigEndian(destination, out written);

    private static bool TryWriteSignificandLittleEndian<T>(T value, Span<byte> destination, out int written) where T : IFloatingPoint<T> => value.TryWriteSignificandLittleEndian(destination, out written);

    private static TTo CreateChecked<TTo, TFrom>(TFrom value) where TTo : INumberBase<TTo> where TFrom : INumberBase<TFrom> => TTo.CreateChecked(value);

    private static TTo CreateSaturating<TTo, TFrom>(TFrom value) where TTo : INumberBase<TTo> where TFrom : INumberBase<TFrom> => TTo.CreateSaturating(value);

    private static TTo CreateTruncating<TTo, TFrom>(TFrom value) where TTo : INumberBase<TTo> where TFrom : INumberBase<TFrom> => TTo.CreateTruncating(value);
}

#endif
