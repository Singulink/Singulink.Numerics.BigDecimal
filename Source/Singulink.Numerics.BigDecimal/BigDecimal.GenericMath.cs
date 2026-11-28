#if NET

using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <content>
/// Contains .NET7+ generic math support for <see cref="BigDecimal"/>.
/// </content>
partial struct BigDecimal : IFloatingPoint<BigDecimal>
{
    /// <summary>
    /// Creates an instance of <see cref="BigDecimal"/> from a value.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal CreateChecked<TOther>(TOther value)
        where TOther : INumberBase<TOther>
    {
        BigDecimal result;

        if (typeof(TOther) == typeof(BigDecimal))
            result = (BigDecimal)(object)value;
        else if (!TryConvertFrom(value, ConversionMode.Checked, out result) && !TOther.TryConvertToChecked(value, out result))
            Throw.NotSupportedEx();

        return result;
    }

    /// <summary>
    /// Creates an instance of <see cref="BigDecimal"/> from a value.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal CreateSaturating<TOther>(TOther value)
        where TOther : INumberBase<TOther>
    {
        BigDecimal result;

        if (typeof(TOther) == typeof(BigDecimal))
            result = (BigDecimal)(object)value;
        else if (!TryConvertFrom(value, ConversionMode.Saturating, out result) && !TOther.TryConvertToSaturating(value, out result))
            Throw.NotSupportedEx();

        return result;
    }

    /// <summary>
    /// Creates an instance of <see cref="BigDecimal"/> from a value.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal CreateTruncating<TOther>(TOther value)
        where TOther : INumberBase<TOther>
    {
        BigDecimal result;

        if (typeof(TOther) == typeof(BigDecimal))
            result = (BigDecimal)(object)value;
        else if (!TryConvertFrom(value, ConversionMode.Truncating, out result) && !TOther.TryConvertToTruncating(value, out result))
            Throw.NotSupportedEx();

        return result;
    }

    private static bool TryConvertFrom<TOther>(TOther value, ConversionMode mode, out BigDecimal result) where TOther : INumberBase<TOther>
    {
        // Floating-point values use the same number of significant digits as FloatConversion.Truncate (the default for float and double), i.e. the
        // digits a value of that type reliably carries: 7 for float, 15 for double and 3 for Half.

        if (typeof(TOther) == typeof(float))
        {
            result = FromFloatingPoint((float)(object)value, 7, mode);
            return true;
        }
        else if (typeof(TOther) == typeof(double))
        {
            result = FromFloatingPoint((double)(object)value, 15, mode);
            return true;
        }
        else if (typeof(TOther) == typeof(Half))
        {
            result = FromFloatingPoint((double)(Half)(object)value, 3, mode);
            return true;
        }
        else if (typeof(TOther) == typeof(NFloat))
        {
            // NFloat is a double on 64-bit platforms and a float on 32-bit platforms (where widening its value to double is exact).
            result = FromFloatingPoint(((NFloat)(object)value).Value, NFloat.Size is sizeof(double) ? 15 : 7, mode);
            return true;
        }
        else if (typeof(TOther) == typeof(decimal))
        {
            result = (BigDecimal)(decimal)(object)value;
            return true;
        }
        else if (typeof(TOther) == typeof(BigInteger))
        {
            result = (BigInteger)(object)value;
            return true;
        }
        else if (IsIntegerType<TOther>())
        {
            // Integer to BigInteger is always exact, so the mode only matters if a third-party type implements the modes inconsistently.

            if (TryConvert(value, mode, out BigInteger intValue))
            {
                result = intValue;
                return true;
            }
        }

        result = default;
        return false;
    }

    private static bool TryConvertTo<TOther>(BigDecimal value, ConversionMode mode, [MaybeNullWhen(false)] out TOther result) where TOther : INumberBase<TOther>
    {
        // Binary floating-point targets are rounded once from the exact value (never through another floating-point type) and produce infinities for out of
        // range values in every mode, the same as the BCL does for its own conversions to floating-point types.

        if (typeof(TOther) == typeof(float))
        {
            result = (TOther)(object)(float)value;
            return true;
        }
        else if (typeof(TOther) == typeof(double))
        {
            result = (TOther)(object)(double)value;
            return true;
        }
        else if (typeof(TOther) == typeof(Half))
        {
            result = (TOther)(object)BitConverter.UInt16BitsToHalf((ushort)GetBinaryFloatBits(value, BinaryFloatFormat.Half));
            return true;
        }
        else if (typeof(TOther) == typeof(NFloat))
        {
            // NFloat is a double on 64-bit platforms and a float on 32-bit platforms, so it is converted directly to the underlying type.
            result = (TOther)(object)(NFloat.Size is sizeof(double) ? (NFloat)(double)value : (NFloat)(float)value);
            return true;
        }
        else if (typeof(TOther) == typeof(decimal))
        {
            if (mode is ConversionMode.Checked)
            {
                result = (TOther)(object)(decimal)value;
            }
            else
            {
                // decimal.MaxValue has 29 integer digits: values with more are always out of range and values with fewer can't overflow, so only values
                // with exactly 29 need to be compared. This avoids comparisons that materialize enormous values (or fail) for extreme exponents. The
                // conditions have a margin of one digit so that they hold even if the stored precision is one digit off (see CompareTo).

                long integerDigits = GetIntegerDigitCount(value);

                if (integerDigits > MaxDecimalIntegerDigits + 1)
                {
                    result = (TOther)(object)(IsNegative(value) ? decimal.MinValue : decimal.MaxValue);
                }
                else if (integerDigits < MaxDecimalIntegerDigits - 1)
                {
                    result = (TOther)(object)(decimal)value;
                }
                else
                {
                    result = value < decimal.MinValue ? (TOther)(object)decimal.MinValue :
                             value > decimal.MaxValue ? (TOther)(object)decimal.MaxValue :
                             (TOther)(object)(decimal)value;
                }
            }

            return true;
        }
        else if (typeof(TOther) == typeof(BigInteger))
        {
            result = (TOther)(object)(BigInteger)value;
            return true;
        }
        else if (IsIntegerType<TOther>())
        {
            // The fraction is truncated toward zero and the value is then converted from BigInteger, where checked throws on overflow and saturating
            // clamps. Truncating also clamps since that is what the BCL does for its non-integer types (decimal, double, etc.) in truncating mode;
            // only integer to integer conversions wrap.
            //
            // Fixed-width BCL targets get the integer part with the huge value guard (the target's own conversion then throws or clamps), while other
            // integer types (e.g. third-party ones) need the exact integer since their range is unknown.

            var intMode = mode is ConversionMode.Truncating ? ConversionMode.Saturating : mode;
            var intValue = IsFixedWidthIntegerType<TOther>() ? GetFixedWidthIntegerPart(value) : (BigInteger)value;
            return TryConvert(intValue, intMode, out result);
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Converts a floating-point value with the same NaN and infinity behavior as <see cref="BigInteger"/>: NaN throws in checked mode and produces zero
    /// otherwise, and infinities throw in all modes since <see cref="BigDecimal"/> has no maximum value to saturate to.
    /// </summary>
    private static BigDecimal FromFloatingPoint(double value, int precision, ConversionMode mode)
    {
        if (double.IsNaN(value))
        {
            if (mode is ConversionMode.Checked)
                Throw.OverflowEx("Floating point NaN values cannot be converted to BigDecimal.");

            return Zero;
        }

        if (double.IsInfinity(value))
            Throw.OverflowEx("Floating point infinity values cannot be converted to BigDecimal.");

        return FromFloat(value, precision);
    }

    /// <summary>
    /// Determines whether <typeparamref name="T"/> is an integer type, i.e. one that cannot represent fractional values.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a property of the type and not the value so that a given type pair either always converts through <see cref="BigInteger"/> or never does,
    /// so a type that can represent fractions never has its fraction dropped and never converts its integral values only. Non-integer types other than the
    /// ones handled explicitly can still convert through their own <c>TryConvertTo*</c>/<c>TryConvertFrom*</c> implementations, e.g.
    /// <see cref="Complex"/> does on some runtimes.</para>
    /// <para>
    /// <see cref="BigInteger"/> is handled separately by all callers before this is called, so it is not listed here.</para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsIntegerType<T>() where T : INumberBase<T> => IsFixedWidthIntegerType<T>() || IntegerTypeProbe<T>.IsIntegerType;

    /// <summary>
    /// Determines whether <typeparamref name="T"/> is one of the BCL fixed-width integer types (including <see cref="char"/>).
    /// </summary>
    /// <remarks>
    /// The JIT folds these checks to a constant when <typeparamref name="T"/> is a value type since code is specialized per value type (verified for
    /// <see cref="int"/> and <see cref="Int128"/> on .NET 8 and .NET 11). Code for reference types is shared between all of them, so there is no such
    /// guarantee there, but the checks are cheap type handle comparisons.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFixedWidthIntegerType<T>()
    {
        return typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte) || typeof(T) == typeof(short) || typeof(T) == typeof(ushort) ||
               typeof(T) == typeof(int) || typeof(T) == typeof(uint) || typeof(T) == typeof(long) || typeof(T) == typeof(ulong) ||
               typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128) ||
               typeof(T) == typeof(char);
    }

    /// <summary>
    /// Converts between two number types without throwing <see cref="NotSupportedException"/> by trying the conversion implementations of both types,
    /// the same way <c>TTo.CreateChecked/Saturating/Truncating</c> do.
    /// </summary>
    private static bool TryConvert<TFrom, TTo>(TFrom value, ConversionMode mode, [MaybeNullWhen(false)] out TTo result)
        where TFrom : INumberBase<TFrom>
        where TTo : INumberBase<TTo>
    {
        return mode switch {
            ConversionMode.Checked => TTo.TryConvertFromChecked(value, out result) || TFrom.TryConvertToChecked(value, out result),
            ConversionMode.Saturating => TTo.TryConvertFromSaturating(value, out result) || TFrom.TryConvertToSaturating(value, out result),
            _ => TTo.TryConvertFromTruncating(value, out result) || TFrom.TryConvertToTruncating(value, out result),
        };
    }

    #region Explicit Generic Math Implementations

    private static BigDecimal _e;
    private static BigDecimal _pi;
    private static BigDecimal _tau;

    /// <inheritdoc />
    static BigDecimal IFloatingPointConstants<BigDecimal>.E
    {
        get {
            if (_e.IsZero)
                _e = Parse("2.7182818284590452353602874713526624977572470937");

            return _e;
        }
    }

    /// <inheritdoc />
    static BigDecimal IFloatingPointConstants<BigDecimal>.Pi
    {
        get {
            if (_pi.IsZero)
                _pi = Parse("3.1415926535897932384626433832795028841971693993751");

            return _pi;
        }
    }

    /// <inheritdoc />
    static BigDecimal IFloatingPointConstants<BigDecimal>.Tau
    {
        get {
            if (_tau.IsZero)
                _tau = Parse("6.2831853071795864769252867665590057683943387987502");

            return _tau;
        }
    }

    /// <inheritdoc />
    static BigDecimal ISignedNumber<BigDecimal>.NegativeOne => MinusOne;

    /// <inheritdoc />
    static int INumberBase<BigDecimal>.Radix => 10;

    /// <inheritdoc />
    static BigDecimal IAdditiveIdentity<BigDecimal, BigDecimal>.AdditiveIdentity => Zero;

    /// <inheritdoc />
    static BigDecimal IMultiplicativeIdentity<BigDecimal, BigDecimal>.MultiplicativeIdentity => One;

    /// <inheritdoc />
    int IFloatingPoint<BigDecimal>.GetExponentByteCount() => sizeof(int);

    /// <inheritdoc />
    int IFloatingPoint<BigDecimal>.GetExponentShortestBitLength() => ((IBinaryInteger<int>)_exponent).GetShortestBitLength();

    /// <inheritdoc />
    int IFloatingPoint<BigDecimal>.GetSignificandBitLength() => _mantissa.GetByteCount(false) * 8;

    /// <inheritdoc />
    int IFloatingPoint<BigDecimal>.GetSignificandByteCount() => _mantissa.GetByteCount();

    /// <inheritdoc />
    static BigDecimal IFloatingPoint<BigDecimal>.Round(BigDecimal x, int digits, MidpointRounding mode)
    {
        // MidpointRounding values map directly onto the first RoundingMode values, but the RoundingMode values after those are not MidpointRounding values.
        if (mode is < MidpointRounding.ToEven or > MidpointRounding.ToPositiveInfinity)
            Throw.ArgumentOutOfRangeEx(nameof(mode), "Undefined MidpointRounding value.");

        return Round(x, digits, (RoundingMode)mode);
    }

    /// <inheritdoc />
    bool IFloatingPoint<BigDecimal>.TryWriteExponentBigEndian(Span<byte> destination, out int bytesWritten)
    {
        return ((IBinaryInteger<int>)_exponent).TryWriteBigEndian(destination, out bytesWritten);
    }

    /// <inheritdoc />
    bool IFloatingPoint<BigDecimal>.TryWriteExponentLittleEndian(Span<byte> destination, out int bytesWritten)
    {
        return ((IBinaryInteger<int>)_exponent).TryWriteLittleEndian(destination, out bytesWritten);
    }

    /// <inheritdoc />
    bool IFloatingPoint<BigDecimal>.TryWriteSignificandBigEndian(Span<byte> destination, out int bytesWritten)
    {
        // The minimal two's complement bytes, matching GetSignificandByteCount. The IBinaryInteger<BigInteger> writes need a different (larger) byte count
        // and drop the sign bit of some positive values (i.e. 2147483649 is written as the 4 bytes of -2147483647).
        return _mantissa.TryWriteBytes(destination, out bytesWritten, isUnsigned: false, isBigEndian: true);
    }

    /// <inheritdoc />
    bool IFloatingPoint<BigDecimal>.TryWriteSignificandLittleEndian(Span<byte> destination, out int bytesWritten)
    {
        return _mantissa.TryWriteBytes(destination, out bytesWritten, isUnsigned: false, isBigEndian: false);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsCanonical(BigDecimal value) => true;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsComplexNumber(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsFinite(BigDecimal value) => true;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsImaginaryNumber(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsInfinity(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsNaN(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsNegativeInfinity(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsNormal(BigDecimal value) => !value.IsZero;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsPositiveInfinity(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsRealNumber(BigDecimal value) => true;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsSubnormal(BigDecimal value) => false;

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.IsZero(BigDecimal value) => value.IsZero;

    /// <inheritdoc />
    static BigDecimal INumberBase<BigDecimal>.MaxMagnitudeNumber(BigDecimal x, BigDecimal y) => MaxMagnitude(x, y);

    /// <inheritdoc />
    static BigDecimal INumberBase<BigDecimal>.MinMagnitudeNumber(BigDecimal x, BigDecimal y) => MinMagnitude(x, y);

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertFromChecked<TOther>(TOther value, out BigDecimal result)
    {
        return TryConvertFrom(value, ConversionMode.Checked, out result);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertFromSaturating<TOther>(TOther value, out BigDecimal result)
    {
        return TryConvertFrom(value, ConversionMode.Saturating, out result);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertFromTruncating<TOther>(TOther value, out BigDecimal result)
    {
        return TryConvertFrom(value, ConversionMode.Truncating, out result);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertToChecked<TOther>(BigDecimal value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, ConversionMode.Checked, out result);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertToSaturating<TOther>(BigDecimal value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, ConversionMode.Saturating, out result);
    }

    /// <inheritdoc />
    static bool INumberBase<BigDecimal>.TryConvertToTruncating<TOther>(BigDecimal value, [MaybeNullWhen(false)] out TOther result)
    {
        return TryConvertTo(value, ConversionMode.Truncating, out result);
    }

    #endregion

    private enum ConversionMode
    {
        Checked,
        Saturating,
        Truncating,
    }

    /// <summary>
    /// Determines once per type whether a type that is not a known BCL integer type (e.g. a third-party one) is an integer type.
    /// </summary>
    /// <remarks>
    /// Testing for <see cref="IBinaryInteger{TSelf}"/> isn't possible without reflection (<c>Type.GetInterfaces</c>/<c>MakeGenericType</c>, which is not
    /// trimming/AOT friendly) since <typeparamref name="T"/> does not satisfy its self-referencing constraint, so the type is probed instead: integer
    /// division of one by two produces an integer for any integer type, while any type that can represent fractions produces one half. A type where one
    /// plus one is zero (e.g. modulo 2 arithmetic) or where the probe throws is treated as not being an integer type, so conversions then fall back to the
    /// type's own conversion implementations (if any) instead of throwing.
    /// </remarks>
    private static class IntegerTypeProbe<T> where T : INumberBase<T>
    {
        public static readonly bool IsIntegerType = Probe();

        private static bool Probe()
        {
            try
            {
                var two = T.One + T.One;
                return !T.IsZero(two) && T.IsInteger(T.One / two);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

#endif