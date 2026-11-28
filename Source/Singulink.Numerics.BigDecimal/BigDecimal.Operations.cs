using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Singulink.Enums;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

/// <content>
/// Contains operator implementations for <see cref="BigDecimal"/>.
/// </content>
partial struct BigDecimal
{
    public static BigDecimal operator +(BigDecimal value) => value;

    public static BigDecimal operator -(BigDecimal value) => new(BigInteger.Negate(value._mantissa), value._exponent, value._precision);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal operator ++(BigDecimal value)
    {
        // Same as value + One: one aligned to a negative exponent is just the power of ten.
        if (value._exponent is 0)
            return new BigDecimal(value._mantissa + BigInteger.One, 0);

        if (value._exponent < 0)
            return new BigDecimal(value._mantissa + BigIntegerPow10.Get(GetAlignmentShift(One, value)), value._exponent);

        return value + One;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal operator --(BigDecimal value)
    {
        // Same as value - One, see the increment operator.
        if (value._exponent is 0)
            return new BigDecimal(value._mantissa - BigInteger.One, 0);

        if (value._exponent < 0)
            return new BigDecimal(value._mantissa - BigIntegerPow10.Get(GetAlignmentShift(One, value)), value._exponent);

        return value - One;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal operator +(BigDecimal left, BigDecimal right)
    {
        if (left.IsZero)
            return right;

        if (right.IsZero)
            return left;

        // The sum has the smaller exponent, so it is only out of range if its normalized exponent overflows (i.e. 5E+2147483647 + 5E+2147483647). Addition
        // is commutative, so the operands are ordered by exponent and a single path aligns the mantissa with the larger exponent, which keeps the method
        // small and its stack frame (which is cleared on entry) small.

        if (left._exponent < right._exponent)
            (left, right) = (right, left);

        var leftMantissa = left._exponent == right._exponent ? left._mantissa : AlignMantissa(left, right);
        return new BigDecimal(leftMantissa + right._mantissa, right._exponent);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigDecimal operator -(BigDecimal left, BigDecimal right)
    {
        // Same as left + (-right) without negating the right mantissa first.

        if (right.IsZero)
            return left;

        if (left.IsZero)
            return -right;

        // A single path aligns the mantissa with the larger exponent like in the addition operator.

        bool leftIsAligned = left._exponent >= right._exponent;
        var (aligned, reference) = leftIsAligned ? (left, right) : (right, left);
        var alignedMantissa = aligned._exponent == reference._exponent ? aligned._mantissa : AlignMantissa(aligned, reference);

        return new BigDecimal(leftIsAligned ? alignedMantissa - reference._mantissa : reference._mantissa - alignedMantissa, reference._exponent);
    }

    public static BigDecimal operator *(BigDecimal left, BigDecimal right)
    {
        if (left.IsZero || right.IsZero)
            return Zero;

        if (left.IsPowerOfTenIgnoringSign)
            return ShiftDecimal(right, left._exponent, IsNegative(left));

        if (right.IsPowerOfTenIgnoringSign)
            return ShiftDecimal(left, right._exponent, IsNegative(right));

        // The product of the mantissas can have trailing zeros (i.e. 2 * 5), so the exponent sum can be out of range while the normalized result isn't.
        return Create(left._mantissa * right._mantissa, (long)left._exponent + right._exponent);
    }

#pragma warning disable SA1315 // Parameter names should match inherited names: public API, a rename would break callers using named arguments
    public static BigDecimal operator /(BigDecimal dividend, BigDecimal divisor)
    {
        if (TryDivideExact(dividend, divisor, out var result))
            return result;

        return Divide(dividend, divisor, MaxExtendedDivisionPrecision);
    }
#pragma warning restore SA1315

    /// <summary>
    /// Computes the exact remainder of a truncated division, matching the <c>%</c> operator of <see cref="decimal"/>, <see cref="int"/> and <see
    /// cref="BigInteger"/>: the result is zero or has the sign of <paramref name="left"/>, its magnitude is less than the magnitude of <paramref name="right"/>,
    /// and <c>left == right * Truncate(left / right) + result</c> holds exactly, e.g. <c>-7 % 3 == -1</c> and <c>7 % -3 == 1</c>.
    /// </summary>
    /// <exception cref="DivideByZeroException"><paramref name="right"/> is zero.</exception>
    public static BigDecimal operator %(BigDecimal left, BigDecimal right)
    {
        if (right.IsZero)
            Throw.DivideByZeroEx();

        if (left.IsZero)
            return Zero;

        // Values with at least two fewer integer digits are smaller in magnitude even if a stored precision is one digit off (see CompareTo), which avoids
        // aligning mantissas that are an arbitrarily large number of digits apart. Otherwise the exponents differ by at most the larger precision, so the
        // exact comparison is cheap.

        long integerDigitDifference = GetIntegerDigitCount(left) - GetIntegerDigitCount(right);

        if (integerDigitDifference < -1 || (integerDigitDifference < 2 && Abs(left) < Abs(right)))
            return left;

        var rightMagnitude = BigInteger.Abs(right._mantissa);

        // BigInteger remainders are truncated (they have the sign of the dividend), which gives the result its required sign in both cases below.

        if (left._exponent >= right._exponent)
        {
            // The result is a multiple of 10^right._exponent. The left mantissa scaled to that exponent is reduced modulo the right mantissa without
            // materializing the (potentially enormous) power of ten, since (a * 10^k) mod m == (a * (10^k mod m)) mod m.

            long scale = (long)left._exponent - right._exponent;
            var scaleRemainder = BigInteger.ModPow(10, scale, rightMagnitude);
            return new BigDecimal(BigInteger.Remainder(left._mantissa * scaleRemainder, rightMagnitude), right._exponent);
        }

        // The result is a multiple of 10^left._exponent. Since |left| >= |right| means left has at least as many integer digits as right, the scale is
        // smaller than the number of digits of the left mantissa, so the scaled right mantissa is no larger than the left mantissa. The stored precision
        // can be one digit too low (see CompareTo), so the scale is only checked against it with that margin.

        int rightScale = right._exponent - left._exponent;
        Debug.Assert(rightScale <= left._precision, "scale should be bounded by the precision of the dividend");

        return new BigDecimal(BigInteger.Remainder(left._mantissa, rightMagnitude * BigIntegerPow10.Get(rightScale)), left._exponent);
    }

    public static bool operator ==(BigDecimal left, BigDecimal right) => left._exponent == right._exponent && left._mantissa == right._mantissa;

    public static bool operator !=(BigDecimal left, BigDecimal right) => left._exponent != right._exponent || left._mantissa != right._mantissa;

    public static bool operator <(BigDecimal left, BigDecimal right) => left.CompareTo(right) < 0;

    public static bool operator >(BigDecimal left, BigDecimal right) => left.CompareTo(right) > 0;

    public static bool operator <=(BigDecimal left, BigDecimal right) => left.CompareTo(right) <= 0;

    public static bool operator >=(BigDecimal left, BigDecimal right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// Gets the absolute value of the given value.
    /// </summary>
    public static BigDecimal Abs(BigDecimal value) => value._mantissa.Sign >= 0 ? value : -value;

    /// <summary>
    /// Performs a division operation using the specified maximum extended precision.
    /// </summary>
    /// <param name="dividend">The dividend of the division operation.</param>
    /// <param name="divisor">The divisor of the division operation.</param>
    /// <param name="maxExtendedPrecision">The precision used for a result that is not exact if the dividend and divisor precisions are lower. The result
    /// can have one more significant digit than the precision used, see the remarks.</param>
    /// <param name="mode">The rounding mode to use.</param>
    /// <remarks>
    /// <para>With P being the largest of <paramref name="maxExtendedPrecision"/>, the dividend precision and the divisor precision, a result that is not
    /// exact is rounded to P + 1 significant digits if the significant digits of the dividend are greater than or equal to those of the divisor (compared
    /// digit by digit from the first significant digit, ignoring the decimal point position), and to P significant digits otherwise. For example, with
    /// <paramref name="maxExtendedPrecision"/> set to 5, 1 / 3 is 0.33333 and 2 / 3 is 0.66667, but 5 / 3 is 1.66667. Trailing zeros of the rounded
    /// result are removed.</para>
    /// </remarks>
    public static BigDecimal Divide(BigDecimal dividend, BigDecimal divisor, int maxExtendedPrecision, RoundingMode mode = RoundingMode.MidpointToEven)
    {
        if (maxExtendedPrecision <= 0)
            Throw.ArgumentOutOfRangeEx(nameof(maxExtendedPrecision));

        mode.ThrowIfNotDefined(nameof(mode));

        if (divisor.IsZero)
            Throw.DivideByZeroEx();

        if (dividend.IsZero)
            return Zero;

        if (divisor.IsOne)
            return dividend;

        int exponentChange = GetDivisionScale(dividend._precision, divisor._precision, maxExtendedPrecision);
        var dividendMantissa = dividend._mantissa * BigIntegerPow10.Get(exponentChange);
        long exponent = (long)dividend._exponent - divisor._exponent - exponentChange;

        return Create(dividendMantissa.Divide(divisor._mantissa, mode), exponent);
    }

    /// <summary>
    /// Performs a division operation that results in an exact decimal answer (i.e. no repeating decimals).
    /// </summary>
    /// <param name="dividend">The dividend of the division operation.</param>
    /// <param name="divisor">The divisor of the division operation.</param>
    /// <exception cref="ArithmeticException">The result could not be represented exactly as a decimal value.</exception>
    public static BigDecimal DivideExact(BigDecimal dividend, BigDecimal divisor)
    {
        if (!TryDivideExact(dividend, divisor, out var result))
            Throw.ArithmeticEx("The result of the division could not be represented exactly as a decimal value.");

        return result;
    }

    /// <summary>
    /// Performs a division operation that results in a rounded decimal answer.
    /// </summary>
    /// <param name="dividend">The dividend of the division operation.</param>
    /// <param name="divisor">The divisor of the division operation.</param>
    /// <param name="decimals">The number of decimal places the result should be rounded to.</param>
    /// <param name="mode">The rounding mode to use.</param>
    public static BigDecimal DivideRounded(BigDecimal dividend, BigDecimal divisor, int decimals, RoundingMode mode = RoundingMode.MidpointToEven)
    {
        mode.ThrowIfNotDefined(nameof(mode));

        if (divisor.IsZero)
            Throw.DivideByZeroEx();

        if (dividend.IsZero)
            return Zero;

        if (divisor.IsOne)
            return Round(dividend, decimals, mode);

        // The result is round(dividend / divisor * 10^decimals) * 10^-decimals. Scaling the dividend up or the divisor up (depending on the sign of the
        // exponent shift) keeps the division exact up to a single integer division, so the rounding is done once from the true remainder.

        long shift = (long)dividend._exponent - divisor._exponent + decimals;
        BigInteger scaledDividend;
        BigInteger scaledDivisor;

        if (shift >= 0)
        {
            int scale = GetRoundedDivisionScale(dividend._precision, shift);
            scaledDividend = scale is 0 ? dividend._mantissa : dividend._mantissa * BigIntegerPow10.Get(scale);
            scaledDivisor = divisor._mantissa;
        }
        else if (-shift + divisor._precision > dividend._precision + 2)
        {
            // With p and q the digit counts of the dividend and divisor mantissas: |dividend mantissa| < 10^p and |divisor mantissa| * 10^-shift >=
            // 10^(q - 1 - shift) >= 10^(p + 1) if -shift + q > p + 1, so the scaled quotient is nonzero and below 1/10 in magnitude. Every rounding mode
            // rounds such a value the same way it rounds 1/3 with the same sign, which avoids building an enormous power of ten. One step earlier the quotient
            // can be exactly 1/2, so the condition has a margin of one more digit in case a stored precision is one digit off (see CompareTo).

            scaledDividend = dividend._mantissa.Sign;
            scaledDivisor = divisor._mantissa.Sign * 3;
        }
        else
        {
            // Here -shift <= dividend precision + 2 - divisor precision, which is at most one more than the digits of the dividend mantissa.
            Debug.Assert(-shift <= dividend._precision + 1L, "the scale of the divisor should be bounded by the precision of the dividend");

            scaledDividend = dividend._mantissa;
            scaledDivisor = divisor._mantissa * BigIntegerPow10.Get((int)-shift);
        }

        return Create(scaledDividend.Divide(scaledDivisor, mode), -(long)decimals);
    }

    /// <summary>
    /// Determines whether a value represents an integral value.
    /// </summary>
    public static bool IsInteger(BigDecimal value) => value._exponent >= 0;

    /// <summary>
    /// Determines whether a value represents an odd integral value.
    /// </summary>
    public static bool IsOddInteger(BigDecimal value) => value._exponent is 0 && !value._mantissa.IsEven;

    /// <summary>
    /// Determines whether a value represents an even integral value.
    /// </summary>
    public static bool IsEvenInteger(BigDecimal value) => value._exponent > 0 || (value._exponent is 0 && value._mantissa.IsEven);

    /// <summary>
    /// Determines if a value is negative.
    /// </summary>
    public static bool IsNegative(BigDecimal value) => value._mantissa.Sign < 0;

    /// <summary>
    /// Determines if a value is zero or positive.
    /// </summary>
    public static bool IsPositive(BigDecimal value) => value._mantissa.Sign >= 0;

    /// <summary>
    /// Compares to values to compute which has a greater magnitude.
    /// </summary>
    public static BigDecimal MaxMagnitude(BigDecimal x, BigDecimal y)
    {
        var ax = Abs(x);
        var ay = Abs(y);

        if (ax > ay)
            return x;

        if (ax == ay)
            return IsNegative(x) ? y : x;

        return y;
    }

    /// <summary>
    /// Compares to values to compute which has a lesser magnitude.
    /// </summary>
    public static BigDecimal MinMagnitude(BigDecimal x, BigDecimal y)
    {
        var ax = Abs(x);
        var ay = Abs(y);

        if (ax < ay)
            return x;

        if (ax == ay)
            return IsNegative(x) ? x : y;

        return y;
    }

    /// <summary>
    /// Returns the specified basis raised to the specified exponent. Exponent must be greater than or equal to 0.
    /// </summary>
    public static BigDecimal Pow(BigDecimal basis, int exponent)
    {
        switch (exponent)
        {
            case < 0:
                return Throw.ArgumentOutOfRangeEx<BigDecimal>(nameof(exponent));
            case 0:
                return One;
            case 1:
                return basis;
        }

        if (basis.IsZero)
            return Zero;

        // The first bound of the predicate decides ordinary powers without calling it.
        if ((long)exponent * basis._precision > MaxIntegerDigits && IsPowerTooLarge(basis._mantissa, basis._precision, exponent))
            ThrowTooManyDigits();

        return Create(BigInteger.Pow(basis._mantissa, exponent), (long)basis._exponent * exponent);
    }

    /// <summary>
    /// Returns ten (10) raised to the specified exponent.
    /// </summary>
    public static BigDecimal Pow10(int exponent) => exponent is 0 ? One : new BigDecimal(BigInteger.One, exponent, 1);

    /// <summary>
    /// Shifts the decimal point of a value by the specified number of places, effectively multiplying or dividing the value by a power of 10. A positive shift
    /// moves the decimal point to the right (i.e. increases the exponent) and a negative shift moves the decimal point to the left (i.e. decreases the
    /// exponent).
    /// </summary>
    public static BigDecimal ShiftDecimal(BigDecimal value, int shift)
    {
        return ShiftDecimal(value, shift, false);
    }

    /// <summary>
    /// Performs a division operation that results in an exact decimal answer (i.e. no repeating decimals).
    /// </summary>
    /// <param name="dividend">The dividend of the division operation.</param>
    /// <param name="divisor">The divisor of the division operation.</param>
    /// <param name="result">The result of the division operation.</param>
    /// <returns><see langword="true"/> if an exact result could be produced, otherwise <see langword="false"/>.</returns>
    public static bool TryDivideExact(BigDecimal dividend, BigDecimal divisor, out BigDecimal result)
    {
        if (divisor.IsZero)
            Throw.DivideByZeroEx();

        if (dividend.IsZero)
        {
            result = Zero;
            return true;
        }

        if (divisor.IsPowerOfTenIgnoringSign)
        {
            result = ShiftDecimal(dividend, -(long)divisor._exponent, IsNegative(divisor));
            return true;
        }

        int exponentChange = GetExactDivisionScale(dividend._precision, divisor._precision);
        var dividendMantissa = dividend._mantissa * BigIntegerPow10.Get(exponentChange);

        var mantissa = BigInteger.DivRem(dividendMantissa, divisor._mantissa, out var remainder);

        if (remainder.IsZero)
        {
            result = Create(mantissa, (long)dividend._exponent - divisor._exponent - exponentChange);
            return true;
        }

        result = Zero;
        return false;
    }

    /// <summary>
    /// Shifts the decimal point of a value and optionally negates it. The shift is a <see langword="long"/> so that negated exponents (i.e. dividing by
    /// 1E-2147483648) don't overflow before the result exponent is known.
    /// </summary>
    private static BigDecimal ShiftDecimal(BigDecimal value, long shift, bool negate)
    {
        if (value.IsZero)
            return Zero;

        // The mantissa is already normalized, so the exponent of the result is exact.
        var mantissa = negate ? BigInteger.Negate(value._mantissa) : value._mantissa;
        return new BigDecimal(mantissa, ToExponent(value._exponent + shift), value._precision);
    }

    /// <summary>
    /// Returns the mantissa of value, aligned to the reference exponent. Assumes the value exponent is larger than the reference exponent.
    /// </summary>
    private static BigInteger AlignMantissa(in BigDecimal value, in BigDecimal reference)
    {
        Debug.Assert(value._exponent >= reference._exponent, "value exponent must be greater than or equal to reference exponent");
        return value._mantissa * BigIntegerPow10.Get(GetAlignmentShift(value, reference));
    }

    /// <summary>
    /// Determines whether |<paramref name="mantissa"/>|^<paramref name="exponent"/> would have more than <see cref="MaxIntegerDigits"/> digits, given the
    /// number of digits of the mantissa. It never returns <see langword="false"/> for a power above the limit. It returns <see langword="true"/> for a power
    /// at or below the limit only if the power is within <see cref="PowDigitEstimateMargin"/> in log10 terms (about 0.02%) below 10^MaxIntegerDigits, where
    /// the floating-point estimate cannot decide.
    /// </summary>
    private static bool IsPowerTooLarge(BigInteger mantissa, int precision, int exponent)
    {
        Debug.Assert(!mantissa.IsZero && exponent >= 0, "mantissa must not be zero and exponent must not be negative");

        // With p digits, 10^(p - 1) <= |m| < 10^p, so |m|^n has at least n * (p - 1) + 1 and at most n * p digits. That decides almost every power exactly,
        // including all powers of ten (which have exactly the lower bound), without a logarithm.

        if ((long)exponent * precision <= MaxIntegerDigits)
            return false;

        if (((long)exponent * (precision - 1)) + 1 > MaxIntegerDigits)
            return true;

        // Otherwise |m|^n has floor(x) + 1 digits with x = n * log10(|m|), so it has too many if x >= MaxIntegerDigits. BigInteger.Log10 is the log10 of the
        // top 64 bits plus the bit length times log10(2), and multiplying by n adds another rounding, so the estimate has a relative error of a few units in
        // the last place: below 1E-6 at this magnitude (6.5E+8 * 2.2E-16 per unit), which the margin exceeds a hundredfold. Estimates within the margin of
        // the limit are rejected since deciding them exactly would take a far more precise logarithm.

        double x = exponent * BigInteger.Log10(BigInteger.Abs(mantissa));
        return x > MaxIntegerDigits - PowDigitEstimateMargin;
    }

    /// <summary>
    /// Gets the number of places the dividend mantissa is shifted for <see cref="Divide(BigDecimal, BigDecimal, int, RoundingMode)"/>, or throws <see
    /// cref="OverflowException"/> if the shifted mantissa would have more than <see cref="MaxIntegerDigits"/> digits.
    /// </summary>
    private static int GetDivisionScale(int dividendPrecision, int divisorPrecision, int maxExtendedPrecision)
    {
        // Never reduce precision of the result compared to input values but cap precision extensions to maxExtendedPrecision
        int maxPrecision = Math.Max(Math.Max(maxExtendedPrecision, dividendPrecision), divisorPrecision);
        long exponentChange = Math.Max(0, (long)maxPrecision - dividendPrecision + divisorPrecision);
        ThrowIfTooManyDigits(dividendPrecision + exponentChange);

        return (int)exponentChange;
    }

    /// <summary>
    /// Gets the number of places the dividend mantissa is shifted for <see cref="TryDivideExact(BigDecimal, BigDecimal, out BigDecimal)"/>, or throws <see
    /// cref="OverflowException"/> if the shifted mantissa would have more than <see cref="MaxIntegerDigits"/> digits.
    /// </summary>
    private static int GetExactDivisionScale(int dividendPrecision, int divisorPrecision)
    {
        int maxPrecision = (int)Math.Min(dividendPrecision + (long)Math.Ceiling(10.0 * divisorPrecision / 3.0), int.MaxValue);
        long exponentChange = Math.Max(0, (long)maxPrecision - dividendPrecision + divisorPrecision);
        ThrowIfTooManyDigits(dividendPrecision + exponentChange);

        return (int)exponentChange;
    }

    /// <summary>
    /// Gets the number of places the dividend mantissa is shifted for <see cref="DivideRounded(BigDecimal, BigDecimal, int, RoundingMode)"/> when the
    /// exponent shift is not negative, or throws <see cref="OverflowException"/> if the shifted mantissa would have more than <see cref="MaxIntegerDigits"/>
    /// digits.
    /// </summary>
    private static int GetRoundedDivisionScale(int dividendPrecision, long shift)
    {
        Debug.Assert(shift >= 0, "shift must not be negative");

        ThrowIfTooManyDigits(dividendPrecision + shift);
        return (int)shift;
    }
}