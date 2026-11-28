#if NET

using System;
using System.Globalization;
using System.Numerics;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests that the significand write methods write the number of bytes reported by <see cref="IFloatingPoint{TSelf}.GetSignificandByteCount"/> and that the
/// bytes are the two's complement of the mantissa. The writes used to go through the <see cref="IBinaryInteger{TSelf}"/> implementation of <see
/// cref="BigInteger"/>, which needs more bytes than the reported (minimal) count, so writing into a buffer of the reported size failed for every mantissa
/// that fits in an <see cref="int"/>, and which drops the sign bit of some positive values (i.e. 2147483649 was written as the bytes of -2147483647).
/// </summary>
[PrefixTestClass]
public class GenericMathSignificandTests
{
    [TestMethod]
    public void WriteIntoBufferOfReportedSize()
    {
        BigDecimal[] values = [
            0,
            1,
            -1,
            BigDecimal.Parse("1.5", CultureInfo.InvariantCulture),
            127,
            128,
            -128,
            -129,
            int.MaxValue,
            int.MinValue,
            (BigDecimal)int.MaxValue + 2,
            uint.MaxValue,
            -(BigDecimal)uint.MaxValue,
            BigDecimal.Parse("9999999999999999999", CultureInfo.InvariantCulture),
            ulong.MaxValue,
            (BigDecimal)(BigInteger.One << 63) + 5,
            long.MinValue,
            BigDecimal.Pow10(-50) * 7,
            -BigInteger.Pow(3, 200),
            new BigDecimal(BigInteger.Pow(2, 64) + 1, int.MinValue),
        ];

        foreach (var value in values)
        {
            var mantissa = GetMantissa(value);
            int byteCount = GetSignificandByteCount(value);
            string context = value.ToString("R", CultureInfo.InvariantCulture);

            // The BCL default interface implementations throw if the buffer is too small.
            byte[] little = new byte[byteCount];
            Assert.AreEqual(byteCount, WriteSignificandLittleEndian(value, little), context);
            Assert.AreEqual(mantissa, new BigInteger(little), context);

            byte[] big = new byte[byteCount];
            Assert.AreEqual(byteCount, WriteSignificandBigEndian(value, big), context);
            Assert.AreEqual(mantissa, new BigInteger(big, isBigEndian: true), context);

            Assert.IsFalse(TryWriteSignificandLittleEndian(value, new byte[byteCount - 1]), context);
            Assert.IsFalse(TryWriteSignificandBigEndian(value, new byte[byteCount - 1]), context);

            byte[] withOffset = new byte[byteCount + 3];
            Assert.AreEqual(byteCount, WriteSignificandLittleEndian(value, withOffset, 3), context);
            Assert.AreEqual(mantissa, new BigInteger(withOffset.AsSpan(3)), context);

            int exponentByteCount = GetExponentByteCount(value);
            byte[] exponent = new byte[exponentByteCount];
            Assert.AreEqual(exponentByteCount, WriteExponentLittleEndian(value, exponent), context);
            Assert.AreEqual(GetExponent(value), BitConverter.ToInt32(exponent, 0), context);
        }
    }

    private static BigInteger GetMantissa(BigDecimal value)
    {
        string s = value.ToString("R", CultureInfo.InvariantCulture);
        int e = s.IndexOf('E');
        return BigInteger.Parse(e < 0 ? s : s.Substring(0, e), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    private static int GetExponent(BigDecimal value)
    {
        string s = value.ToString("R", CultureInfo.InvariantCulture);
        int e = s.IndexOf('E');
        return e < 0 ? 0 : int.Parse(s.Substring(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    private static int GetSignificandByteCount<T>(T value) where T : IFloatingPoint<T> => value.GetSignificandByteCount();

    private static int GetExponentByteCount<T>(T value) where T : IFloatingPoint<T> => value.GetExponentByteCount();

    private static int WriteSignificandLittleEndian<T>(T value, byte[] destination) where T : IFloatingPoint<T> => value.WriteSignificandLittleEndian(destination);

    private static int WriteSignificandLittleEndian<T>(T value, byte[] destination, int startIndex) where T : IFloatingPoint<T> => value.WriteSignificandLittleEndian(destination, startIndex);

    private static int WriteSignificandBigEndian<T>(T value, byte[] destination) where T : IFloatingPoint<T> => value.WriteSignificandBigEndian(destination);

    private static int WriteExponentLittleEndian<T>(T value, byte[] destination) where T : IFloatingPoint<T> => value.WriteExponentLittleEndian(destination);

    private static bool TryWriteSignificandLittleEndian<T>(T value, byte[] destination) where T : IFloatingPoint<T> => value.TryWriteSignificandLittleEndian(destination, out _);

    private static bool TryWriteSignificandBigEndian<T>(T value, byte[] destination) where T : IFloatingPoint<T> => value.TryWriteSignificandBigEndian(destination, out _);
}

#endif
