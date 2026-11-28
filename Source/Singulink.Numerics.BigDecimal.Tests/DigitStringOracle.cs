using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Builds the expected output of the standard formats by working on the decimal digit string of the value: rounding (half away from zero) is done on the
/// digits, zeros are padded as characters and the exponent is a <see langword="long"/>. Nothing is computed with powers of ten, so the oracle handles values
/// with millions of zeros and exponents anywhere in the range, and it is independent of the formatter under test. Sign and symbol patterns are taken from
/// <see cref="decimal"/> formatting with the same <see cref="NumberFormatInfo"/>.
/// </summary>
internal static class DigitStringOracle
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// Builds decimal form output: "G" without a precision (<paramref name="decimals"/> = -1, written out in full), "F", "N", "C" or "P" (rounded half away
    /// from zero to <paramref name="decimals"/>).
    /// </summary>
    public static string Decimal(BigInteger mantissa, long exponent, char style, int decimals, NumberFormatInfo info)
    {
        if (style is 'P' && !mantissa.IsZero)
            exponent += 2;

        var (whole, fraction, isZero) = RoundToDecimals(BigInteger.Abs(mantissa).ToString(Invariant), exponent, decimals);
        bool negative = mantissa.Sign < 0 && !isZero;

        string groupSeparator;
        int[] groupSizes;
        string decimalSeparator;

        switch (style)
        {
            case 'N':
                (groupSeparator, groupSizes, decimalSeparator) = (info.NumberGroupSeparator, info.NumberGroupSizes, info.NumberDecimalSeparator);
                break;
            case 'C':
                (groupSeparator, groupSizes, decimalSeparator) = (info.CurrencyGroupSeparator, info.CurrencyGroupSizes, info.CurrencyDecimalSeparator);
                break;
            case 'P':
                (groupSeparator, groupSizes, decimalSeparator) = (info.PercentGroupSeparator, info.PercentGroupSizes, info.PercentDecimalSeparator);
                break;
            default:
                (groupSeparator, groupSizes, decimalSeparator) = (string.Empty, [], info.NumberDecimalSeparator);
                break;
        }

        string number = Group(whole, groupSizes, groupSeparator);

        if (fraction.Length > 0)
            number += decimalSeparator + fraction;

        var (prefix, suffix) = GetAffixes(style, negative, info);
        return prefix + number + suffix;
    }

    /// <summary>
    /// Builds "E" output (<paramref name="minExponentDigits"/> = 3) or the scientific notation of "G" with a precision (2): the value rounded half away from
    /// zero to <paramref name="decimals"/> + 1 significant digits, zero padded.
    /// </summary>
    public static string Exponential(BigInteger mantissa, long exponent, int decimals, char exponentChar, int minExponentDigits, NumberFormatInfo info)
    {
        string digits;
        long scientificExponent;

        if (mantissa.IsZero)
        {
            digits = "0";
            scientificExponent = 0;
        }
        else
        {
            string all = BigInteger.Abs(mantissa).ToString(Invariant);
            (digits, int carry) = RoundToSignificantDigits(all, decimals + 1);
            scientificExponent = all.Length - 1 + exponent + carry;
        }

        var builder = new StringBuilder();

        if (mantissa.Sign < 0)
            builder.Append(info.NegativeSign);

        builder.Append(digits[0]);

        if (decimals > 0)
            builder.Append(info.NumberDecimalSeparator).Append(digits, 1, digits.Length - 1).Append('0', decimals + 1 - digits.Length);

        builder.Append(exponentChar).Append(scientificExponent < 0 ? info.NegativeSign : info.PositiveSign);
        string exponentDigits = Math.Abs(scientificExponent).ToString(Invariant);
        builder.Append('0', Math.Max(0, minExponentDigits - exponentDigits.Length)).Append(exponentDigits);

        return builder.ToString();
    }

    /// <summary>
    /// Builds "G" output with a precision specifier: the value rounded half away from zero to that many significant digits, in scientific notation if the
    /// rounded value has more than five trailing zeros before the decimal point or its magnitude is below 1E-5, otherwise in decimal form (see
    /// FormattingOracleTests.GeneralOracle for the statement of the rule).
    /// </summary>
    public static string General(BigInteger mantissa, long exponent, int precision, char exponentChar, NumberFormatInfo info)
    {
        if (mantissa.IsZero)
            return "0";

        string all = BigInteger.Abs(mantissa).ToString(Invariant);
        var (digits, carry) = RoundToSignificantDigits(all, precision);
        digits = digits.TrimEnd('0');

        long scientificExponent = all.Length - 1 + exponent + carry;
        long normalizedExponent = scientificExponent - (digits.Length - 1);
        var rounded = BigInteger.Parse(digits, Invariant) * mantissa.Sign;

        if (normalizedExponent > 5 || scientificExponent < -5)
            return Exponential(rounded, normalizedExponent, digits.Length - 1, exponentChar, 2, info);

        return Decimal(rounded, normalizedExponent, 'G', -1, info);
    }

    /// <summary>
    /// Builds "R" output.
    /// </summary>
    public static string RoundTrip(BigInteger mantissa, long exponent)
    {
        string digits = mantissa.ToString(Invariant);
        return exponent is 0 ? digits : digits + "E" + exponent.ToString(Invariant);
    }

    /// <summary>
    /// Groups whole digits from the last digit: groups of the given sizes, the last size repeating, a zero size ending the grouping.
    /// </summary>
    public static string Group(string whole, int[] sizes, string separator)
    {
        if (sizes.Length is 0)
            return whole;

        var groups = new List<string>();
        int end = whole.Length;
        int index = 0;
        int size = sizes[0];

        while (true)
        {
            if (size is 0 || end <= size)
            {
                groups.Add(whole.Substring(0, end));
                break;
            }

            groups.Add(whole.Substring(end - size, size));
            end -= size;

            if (index < sizes.Length - 1)
                size = sizes[++index];
        }

        groups.Reverse();
        return string.Join(separator, groups);
    }

    /// <summary>
    /// Gets the text before and after the number from <see cref="decimal"/> formatting of two one digit values with the same format info. The outputs only
    /// differ in the digit, so the first position where they differ is the position of the number, whatever characters the signs and symbols contain
    /// (including digits).
    /// </summary>
    public static (string Prefix, string Suffix) GetAffixes(char style, bool negative, NumberFormatInfo info)
    {
        string one = FormatDigit(negative ? -1m : 1m);
        string two = FormatDigit(negative ? -2m : 2m);

        int digit = 0;

        while (one[digit] == two[digit])
            digit++;

        if (one.Length != two.Length || one[digit] is not '1' || two[digit] is not '2' || string.CompareOrdinal(one, digit + 1, two, digit + 1, one.Length) is not 0)
            throw new InvalidOperationException($"Unexpected decimal formatting of one digit values: '{one}' and '{two}'.");

        return (one.Substring(0, digit), one.Substring(digit + 1));

        string FormatDigit(decimal value) => style switch {
            'N' => value.ToString("N0", info),
            'C' => value.ToString("C0", info),
            'P' => (value / 100).ToString("P0", info),
            _ => value.ToString("F0", info),
        };
    }

    /// <summary>
    /// Rounds digits * 10^exponent half away from zero to the given number of decimals (-1 for all of them) and returns the whole digits (at least one,
    /// without leading zeros) and the fractional digits.
    /// </summary>
    private static (string Whole, string Fraction, bool IsZero) RoundToDecimals(string digits, long exponent, int decimals)
    {
        // The full decimal form is that of the normalized value (no trailing zeros after the decimal point).
        if (decimals < 0 && digits != "0")
        {
            string trimmed = digits.TrimEnd('0');
            exponent += digits.Length - trimmed.Length;
            digits = trimmed;
        }

        // The digits as a plain digit string with the decimal point after 'point' characters.
        string s;
        long point;
        long fractionDigits = Math.Max(0, -exponent);

        if (exponent >= 0)
        {
            s = digits + new string('0', checked((int)exponent));
            point = s.Length;
        }
        else if (digits.Length > fractionDigits)
        {
            s = digits;
            point = digits.Length - fractionDigits;
        }
        else
        {
            s = new string('0', checked((int)(fractionDigits - digits.Length + 1))) + digits;
            point = 1;
        }

        long keep = point + (decimals < 0 ? fractionDigits : decimals);

        if (s.Length <= keep)
        {
            s += new string('0', checked((int)(keep - s.Length)));
        }
        else
        {
            bool roundUp = s[(int)keep] >= '5';
            s = s.Substring(0, (int)keep);

            if (roundUp)
            {
                s = Increment(s);

                if (s.Length > keep)
                    point++;
            }
        }

        int leadingZeros = 0;

        while (leadingZeros < point - 1 && s[leadingZeros] is '0')
            leadingZeros++;

        s = s.Substring(leadingZeros);
        point -= leadingZeros;

        return (s.Substring(0, (int)point), s.Substring((int)point), s.TrimStart('0').Length is 0);
    }

    /// <summary>
    /// Rounds a digit string half away from zero to at most the given number of significant digits. A carry into a new digit (i.e. 999 to 1000) keeps
    /// the first digits and is returned as 1.
    /// </summary>
    private static (string Digits, int Carry) RoundToSignificantDigits(string digits, int count)
    {
        if (digits.Length <= count)
            return (digits, 0);

        bool roundUp = digits[count] >= '5';
        string kept = digits.Substring(0, count);

        if (!roundUp)
            return (kept, 0);

        kept = Increment(kept);
        return kept.Length > count ? (kept.Substring(0, count), 1) : (kept, 0);
    }

    private static string Increment(string digits)
    {
        char[] chars = digits.ToCharArray();
        int i = chars.Length - 1;

        while (i >= 0 && chars[i] is '9')
            chars[i--] = '0';

        if (i < 0)
            return "1" + new string(chars);

        chars[i]++;
        return new string(chars);
    }
}
