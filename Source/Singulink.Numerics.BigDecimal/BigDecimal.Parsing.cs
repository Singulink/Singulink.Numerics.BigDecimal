using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Singulink.Enums;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <content>
/// Contains parsing functionality for <see cref="BigDecimal"/>.
/// </content>
partial struct BigDecimal
{
    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?)"/>
    public static BigDecimal Parse(string s, IFormatProvider? provider) => Parse(s.AsSpan(), provider);

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?)"/>
    public static BigDecimal Parse(string s, NumberStyles style = NumberStyles.Number, IFormatProvider? provider = null) => Parse(s.AsSpan(), style, provider);

    /// <inheritdoc cref="Parse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?)"/>
    public static BigDecimal Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s, NumberStyles.Number, provider);

    /// <summary>
    /// Converts the string representation of a number to its decimal equivalent.
    /// </summary>
    /// <param name="s">The string representation of the number to convert.</param>
    /// <param name="style">A combination of <see cref="NumberStyles"/> values that indicate the styles that can be parsed. With <see
    /// cref="NumberStyles.AllowCurrencySymbol"/>, the currency decimal and group separators are used and, like <see cref="decimal"/> parsing, the number decimal
    /// and group separators are also accepted until a currency symbol is found before the number.</param>
    /// <param name="provider">A format provider that supplies culture-specific parsing information.</param>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a format compliant with <paramref name="style"/>.</exception>
    /// <exception cref="OverflowException"><paramref name="s"/> represents a value whose exponent is out of range once it is combined with the digits (i.e.
    /// <c>10E2147483647</c>), or whose mantissa needs more digits than a <see cref="BigInteger"/> can hold on all supported runtimes (646456974).</exception>
    public static BigDecimal Parse(ReadOnlySpan<char> s, NumberStyles style = NumberStyles.Number, IFormatProvider? provider = null)
    {
        if (!TryParseCore(s, style, provider, out var result, out bool overflow))
        {
            if (overflow)
                Throw.OverflowEx("The value is too large or too small to be represented by a BigDecimal.");

            Throw.FormatEx("Input string was not in a correct format.");
        }

        return result;
    }

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out BigDecimal result) => TryParse(s.AsSpan(), out result);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out BigDecimal result) => TryParse(s.AsSpan(), provider, out result);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, NumberStyles style, IFormatProvider? provider, out BigDecimal result) => TryParse(s.AsSpan(), style, provider, out result);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/>
    public static bool TryParse(ReadOnlySpan<char> s, out BigDecimal result) => TryParse(s, NumberStyles.Number, null, out result);

    /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out BigDecimal result) => TryParse(s, NumberStyles.Number, provider, out result);

    /// <summary>
    /// Converts the string representation of a number to its decimal equivalent.
    /// </summary>
    /// <param name="s">The string representation of the number to convert.</param>
    /// <param name="style">A combination of <see cref="NumberStyles"/> values that indicate the styles that can be parsed. With <see
    /// cref="NumberStyles.AllowCurrencySymbol"/>, the currency decimal and group separators are used and, like <see cref="decimal"/> parsing, the number decimal
    /// and group separators are also accepted until a currency symbol is found before the number.</param>
    /// <param name="provider">A format provider that supplies culture-specific parsing information.</param>
    /// <param name="result">The parsed decimal value if parsing was successful, otherwise zero.</param>
    /// <returns><see langword="true"/> if parsing was successful, otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out BigDecimal result) =>
        TryParseCore(s, style, provider, out result, out _);

    /// <summary>
    /// Parses like <see cref="TryParse(ReadOnlySpan{char}, NumberStyles, IFormatProvider?, out BigDecimal)"/> and also reports whether parsing failed
    /// because the value is out of range rather than because the format is invalid.
    /// </summary>
    private static bool TryParseCore(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out BigDecimal result, out bool overflow) =>
        TryParseCore(s, style, provider, MaxIntegerDigits, out result, out overflow);

    /// <summary>
    /// Parses with a digit limit (see <see cref="ExceedsDigitLimit(long, long, long, long, long)"/>), which is <see cref="MaxIntegerDigits"/> except in tests
    /// that check the decisions at the limit with short inputs.
    /// </summary>
    private static bool TryParseCore(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, int digitLimit, out BigDecimal result, out bool overflow)
    {
        // The first attempt does not remove a currency symbol that ends with the decimal separator (i.e. "kr.") from the end, like version 3.6.0, so that
        // removing it is only tried for input that does not parse otherwise and nothing that parsed before parses differently. The second attempt only
        // differs from the first if the first one stopped removing symbols and signs from the end at such a symbol, which it reports.
        if (TryParseCore(s, style, provider, digitLimit, false, out result, out overflow, out bool stoppedAtSymbolEndingWithSeparator))
            return true;

        return !overflow && stoppedAtSymbolEndingWithSeparator && TryParseCore(s, style, provider, digitLimit, true, out result, out overflow, out _);
    }

    private static bool TryParseCore(
        ReadOnlySpan<char> s,
        NumberStyles style,
        IFormatProvider? provider,
        int digitLimit,
        bool removeSymbolEndingWithSeparator,
        out BigDecimal result,
        out bool overflow,
        out bool stoppedAtSymbolEndingWithSeparator)
    {
        const NumberStyles AllowedStyles =
            NumberStyles.AllowCurrencySymbol |
            NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowLeadingSign |
            NumberStyles.AllowTrailingWhite |
            NumberStyles.AllowTrailingSign |
            NumberStyles.AllowParentheses |
            NumberStyles.AllowExponent |
            NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowThousands;

        if (!AllowedStyles.HasAllFlags(style))
            Throw.ArgumentOutOfRangeEx(nameof(style), "Unsupported or invalid number styles specified.");

        bool allowCurrencySymbol = style.HasAllFlags(NumberStyles.AllowCurrencySymbol);
        bool allowLeadingWhite = style.HasAllFlags(NumberStyles.AllowLeadingWhite);
        bool allowLeadingSign = style.HasAllFlags(NumberStyles.AllowLeadingSign);
        bool allowTrailingWhite = style.HasAllFlags(NumberStyles.AllowTrailingWhite);
        bool allowTrailingSign = style.HasAllFlags(NumberStyles.AllowTrailingSign);
        bool allowParenthesis = style.HasAllFlags(NumberStyles.AllowParentheses);
        bool allowExponent = style.HasAllFlags(NumberStyles.AllowExponent);
        bool allowDecimalPoint = style.HasAllFlags(NumberStyles.AllowDecimalPoint);
        bool allowThousands = style.HasAllFlags(NumberStyles.AllowThousands);

        var formatInfo = NumberFormatInfo.GetInstance(provider);

        // Currency styles use the currency separators and, like decimal parsing, also accept the number separators where they differ until a currency symbol
        // is found before the digits. At each position the decimal separators are matched before the group separators and the currency separators before the
        // number separators. The separators are read from the format info where they are used: keeping them in locals that the local functions share costs a
        // write barrier for each of them on every parse.
        bool groupSeparatorsDiffer = allowCurrencySymbol && allowThousands && SeparatorsDiffer(formatInfo.CurrencyGroupSeparator, formatInfo.NumberGroupSeparator);
        bool acceptNumberDecimalSeparator = allowCurrencySymbol && SeparatorsDiffer(formatInfo.CurrencyDecimalSeparator, formatInfo.NumberDecimalSeparator);
        bool acceptNumberGroupSeparator = groupSeparatorsDiffer;

        const StringComparison Ordinal = StringComparison.Ordinal;
        bool hasCurrencySymbol = false;
        int sign = 0;
        int fractionalDigits = 0;
        int fractionalMantissaDigits = 0;
        bool stoppedAtSymbol = false;

        // Whether a hyphen-minus matches the negative sign (see HyphenMatchesNegativeSign), decided at most once: 0 if not decided yet, 1 if it does and -1
        // if it does not.
        int hyphenIsNegativeSign = 0;

        // Set if a part is valid but has too many digits (see ExceedsDigitLimit). That part is not parsed, and the parts after it are still validated, so
        // that the value only overflows if the whole input is valid.
        bool tooManyDigits = false;

        int exponent = 0;
        BigDecimal? fractional = null;
        BigDecimal? whole = null;

        s = s.TrimEnd('\0');
        TrimIfAllowed(ref s);

        bool valid = TryParseParenthesis(ref s) &&
            TryParseStart(ref s) &&
            TryParseEnd(ref s) &&
            TryParseExponent(ref s, out exponent) &&
            TryParseFractional(ref s, out fractional) &&
            TryParseWhole(s, out whole);

        stoppedAtSymbolEndingWithSeparator = stoppedAtSymbol;
        overflow = valid && tooManyDigits;

        if (valid && !tooManyDigits && (fractional.HasValue || whole.HasValue))
        {
            result = fractional.GetValueOrDefault() + whole.GetValueOrDefault();

            if (sign < 0)
                result = -result;

            if (exponent is not 0 && !result.IsZero)
            {
                // The value cannot be represented if the combined exponent is out of range.
                long combinedExponent = (long)result._exponent + exponent;

                if (combinedExponent is < int.MinValue or > int.MaxValue)
                {
                    result = Zero;
                    overflow = true;
                    return false;
                }

                result *= Pow10(exponent);
            }

            return true;
        }

        result = Zero;
        return false;

        bool TryParseParenthesis(ref ReadOnlySpan<char> s)
        {
            if (allowParenthesis && s.Length >= 3 && s[0] == '(')
            {
                if (s[^1] != ')')
                    return false;

                sign = -1;
                s = s[1..^1];
            }

            return true;
        }

        bool TryParseStart(ref ReadOnlySpan<char> s)
        {
            while (s.Length > 0 && !char.IsDigit(s[0]) && !StartsWithDecimalSeparator(s))
            {
                if (allowCurrencySymbol && s.StartsWith(formatInfo.CurrencySymbol.AsSpan(), Ordinal))
                {
                    if (hasCurrencySymbol)
                        return false;

                    hasCurrencySymbol = true;
                    s = s[formatInfo.CurrencySymbol.Length..];

                    acceptNumberDecimalSeparator = false;
                    acceptNumberGroupSeparator = false;
                }
                else if (allowLeadingSign && StartsWithSign(s, out int parsedSign, out int signLength))
                {
                    if (sign is not 0)
                        return false;

                    sign = parsedSign;
                    s = s[signLength..];
                }
                else
                {
                    return false;
                }

                TrimStartIfAllowed(ref s);
            }

            return true;

            bool StartsWithSign(ReadOnlySpan<char> s, out int sign, out int signLength)
            {
                if (s.StartsWith(formatInfo.PositiveSign.AsSpan(), Ordinal))
                {
                    sign = 1;
                    signLength = formatInfo.PositiveSign.Length;
                    return true;
                }
                else if (s.StartsWith(formatInfo.NegativeSign.AsSpan(), Ordinal))
                {
                    sign = -1;
                    signLength = formatInfo.NegativeSign.Length;
                    return true;
                }
                else if (s.Length > 0 && s[0] is '-' && HyphenIsNegativeSign())
                {
                    sign = -1;
                    signLength = 1;
                    return true;
                }

                sign = 0;
                signLength = 0;
                return false;
            }
        }

        bool TryParseEnd(ref ReadOnlySpan<char> s)
        {
            while (s.Length > 0 && !char.IsDigit(s[^1]) && (!EndsWithDecimalSeparator(s) || EndsWithUnparsedSymbol(s)))
            {
                if (allowCurrencySymbol && s.EndsWith(formatInfo.CurrencySymbol.AsSpan(), Ordinal))
                {
                    if (hasCurrencySymbol)
                        return false;

                    hasCurrencySymbol = true;
                    s = s[..^formatInfo.CurrencySymbol.Length];
                }
                else if (allowTrailingSign && EndsWithSign(s, out int parsedSign, out int signLength))
                {
                    if (sign is not 0)
                        return false;

                    sign = parsedSign;
                    s = s[..^signLength];
                }
                else
                {
                    return false;
                }

                TrimEndIfAllowed(ref s);
            }

            // The loop only stops at a trailing non-digit if it is a decimal separator. The second attempt continues there if a currency symbol that ends
            // with the decimal separator has not been removed yet and ends there, and nowhere else, so it can only parse differently in that case.
            if (!removeSymbolEndingWithSeparator && s.Length > 0 && !char.IsDigit(s[^1]))
                stoppedAtSymbol = EndsWithSymbolEndingWithSeparator(s);

            return true;

            // A trailing decimal separator ends the loop (i.e. "5."), so a currency symbol that ends with it (i.e. "kr." or "ج.س.") is only removed on the
            // second attempt.
            bool EndsWithUnparsedSymbol(ReadOnlySpan<char> s) => removeSymbolEndingWithSeparator && EndsWithSymbolEndingWithSeparator(s);

            bool EndsWithSymbolEndingWithSeparator(ReadOnlySpan<char> s)
            {
                string symbol = formatInfo.CurrencySymbol;

                return allowCurrencySymbol && !hasCurrencySymbol && symbol.Length > 0 && s.EndsWith(symbol.AsSpan(), Ordinal) &&
                    EndsWithDecimalSeparator(symbol.AsSpan());
            }

            bool EndsWithSign(ReadOnlySpan<char> s, out int sign, out int signLength)
            {
                if (s.EndsWith(formatInfo.PositiveSign.AsSpan(), Ordinal))
                {
                    sign = 1;
                    signLength = formatInfo.PositiveSign.Length;
                    return true;
                }
                else if (s.EndsWith(formatInfo.NegativeSign.AsSpan(), Ordinal))
                {
                    sign = -1;
                    signLength = formatInfo.NegativeSign.Length;
                    return true;
                }
                else if (s.Length > 0 && s[^1] is '-' && HyphenIsNegativeSign())
                {
                    sign = -1;
                    signLength = 1;
                    return true;
                }

                sign = 0;
                signLength = 0;
                return false;
            }
        }

        bool TryParseExponent(ref ReadOnlySpan<char> s, out int result)
        {
            if (allowExponent)
            {
                int index = s.LastIndexOfAny('E', 'e');

                if (index >= 0)
                {
                    var e = s[(index + 1)..];
                    s = s[..index];

                    if (EndsWithNullTerminator(e))
                    {
                        result = default;
                        return false;
                    }

#if NETSTANDARD
                    return int.TryParse(e.ToString(), NumberStyles.AllowLeadingSign, provider, out result);
#else
                    return int.TryParse(e, NumberStyles.AllowLeadingSign, provider, out result);
#endif
                }
            }

            result = 0;
            return true;
        }

        bool TryParseFractional(ref ReadOnlySpan<char> s, out BigDecimal? result)
        {
            if (!allowDecimalPoint || !SplitFractional(ref s, out var f))
            {
                result = null;
                return true;
            }

            f = f.TrimEnd('0');

            if (f.Length is 0)
            {
                result = Zero;
                return true;
            }

            int exponent = -f.Length;
            f = f.TrimStart('0');

            fractionalDigits = -exponent;
            fractionalMantissaDigits = f.Length;

            if (EndsWithNullTerminator(f))
            {
                result = null;
                return false;
            }

            // The lengths are the digit counts if the fraction is valid. With only a fractional part so far, its mantissa is what can have too many digits (see
            // ExceedsDigitLimit), and then the fraction is validated without parsing it.
            if (f.Length > digitLimit)
            {
                result = null;

                if (!IsAsciiDigits(f))
                    return false;

                tooManyDigits = true;
                return true;
            }

            if (!TryParseInteger(f, NumberStyles.None, provider, out var mantissa))
            {
                result = null;
                return false;
            }

            result = tooManyDigits ? null : new BigDecimal(mantissa, exponent, f.Length);
            return true;

            bool SplitFractional(ref ReadOnlySpan<char> s, out ReadOnlySpan<char> f)
            {
                string decimalSeparator = allowCurrencySymbol ? formatInfo.CurrencyDecimalSeparator : formatInfo.NumberDecimalSeparator;
                int decimalIndex = s.IndexOf(decimalSeparator.AsSpan(), Ordinal);

                // The first decimal separator of either kind is the one, and the currency decimal separator if both start there.
                if (acceptNumberDecimalSeparator)
                {
                    string numberDecimalSeparator = formatInfo.NumberDecimalSeparator;
                    int numberIndex = s.IndexOf(numberDecimalSeparator.AsSpan(), Ordinal);

                    if (numberIndex >= 0 && (decimalIndex < 0 || numberIndex < decimalIndex))
                    {
                        decimalIndex = numberIndex;
                        decimalSeparator = numberDecimalSeparator;
                    }
                }

                if (decimalIndex >= 0)
                {
                    f = s[(decimalIndex + decimalSeparator.Length)..];
                    s = s[..decimalIndex];

                    return f.Length > 0;
                }

                f = default;
                return false;
            }
        }

        bool TryParseWhole(ReadOnlySpan<char> s, out BigDecimal? result)
        {
            if (s.Length is 0)
            {
                result = null;
                return true;
            }

            var significant = s.TrimStart('0');

            if (significant.Length is 0)
            {
                result = Zero;
                return true;
            }

            // Leading zeros are digits that group separators can follow (i.e. "0,001"), so they are kept for the group separator aware parsing.
            if (!allowThousands)
                s = significant;

            int preTrimLength = s.Length;
            s = s.TrimEnd('0');
            int exponent = preTrimLength - s.Length;

            // The runtime's integer parsing only accepts the number group separator, so the digits of currency input whose group separators differ are
            // copied without the group separators instead, which the scanner matches like the runtime does (see TryCountWholeDigits).
            bool copyDigits = groupSeparatorsDiffer;
            var wholeStyle = allowThousands && !copyDigits ? NumberStyles.AllowThousands : NumberStyles.None;

            if (EndsWithNullTerminator(s))
            {
                result = null;
                return false;
            }

            // The text is an upper bound of the digit count (it can contain group separators), so the digits are only counted if there can be too many or the
            // fraction has too many. The text is then validated without parsing it, so that the value only overflows if it is valid. The digits are also
            // counted if trailing zeros end at a group separator, so that the zeros of all trailing groups (i.e. the last six of "1,000,000") only add to the
            // exponent instead of being parsed, and if that text is not valid then the parsing below rejects it.
            bool mustCount = tooManyDigits || s.Length + (long)exponent + fractionalDigits > digitLimit;

            if (mustCount || copyDigits || (allowThousands && s[^1] is < '0' or > '9'))
            {
                string? groupSeparator = allowThousands ? GetGroupSeparator() : null;
                string? numberGroupSeparator = acceptNumberGroupSeparator ? formatInfo.NumberGroupSeparator : null;
                bool countedValid = TryCountWholeDigits(
                    s, groupSeparator, numberGroupSeparator, default, out long digits, out long mantissaDigits, out int significantLength, out bool usedRuntimeRule);

                if (mustCount || copyDigits)
                {
                    if (!countedValid)
                    {
                        result = null;
                        return false;
                    }

                    if (tooManyDigits || ExceedsDigitLimit(digits + exponent, mantissaDigits, fractionalDigits, fractionalMantissaDigits, digitLimit))
                    {
                        tooManyDigits = true;
                        result = null;
                        return true;
                    }
                }

                // Below the limit the runtime's parsing decides whenever the result depends on a matching rule that differs between runtimes, which the
                // scanner probes but which is not worth relying on where the runtime can decide quickly (it cannot where the digits are copied).
                if (countedValid && (mustCount || copyDigits || !usedRuntimeRule))
                {
                    if (mantissaDigits is 0)
                    {
                        result = Zero;
                        return true;
                    }

                    exponent += (int)(digits - mantissaDigits);
                    s = s[..significantLength];
                }
            }

            if (!(copyDigits ? TryParseWithoutGroupSeparators(s, out var mantissa) : TryParseInteger(s, wholeStyle, formatInfo, out mantissa)))
            {
                result = null;
                return false;
            }

            if (tooManyDigits)
                result = null;
            else if (allowThousands)
                result = new BigDecimal(mantissa, exponent);
            else
                result = new BigDecimal(mantissa, exponent, s.Length);

            return true;

            // Parses the digits of valid text from its first nonzero digit on, which are copied without the group separators.
            bool TryParseWithoutGroupSeparators(ReadOnlySpan<char> s, out BigInteger result)
            {
                const int MaxStackLength = 128;
                Span<char> digits = s.Length <= MaxStackLength ? stackalloc char[MaxStackLength] : new char[s.Length];
                string? numberGroupSeparator = acceptNumberGroupSeparator ? formatInfo.NumberGroupSeparator : null;
                TryCountWholeDigits(s, formatInfo.CurrencyGroupSeparator, numberGroupSeparator, digits, out long count, out _, out _, out _);

                return TryParseInteger(digits[..(int)count], NumberStyles.None, provider, out result);
            }
        }

        // Returns false if the text is not valid. An integer with too many digits for a BigInteger sets tooManyDigits instead: the digit count checks let
        // through integers with exactly the maximum number of digits, and on .NET 9 and later those with large leading digits are still too large.
        bool TryParseInteger(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out BigInteger result)
        {
            if (s.Length < MaxIntegerDigits)
                return TryParseBigInteger(s, style, provider, out result);

            try
            {
                return TryParseBigInteger(s, style, provider, out result);
            }
            catch (OverflowException)
            {
                tooManyDigits = true;
                result = default;
                return true;
            }
        }

        bool EndsWithNullTerminator(ReadOnlySpan<char> s) => s.Length > 0 && s[^1] == '\0';

        string GetDecimalSeparator() => allowCurrencySymbol ? formatInfo.CurrencyDecimalSeparator : formatInfo.NumberDecimalSeparator;

        string GetGroupSeparator() => allowCurrencySymbol ? formatInfo.CurrencyGroupSeparator : formatInfo.NumberGroupSeparator;

        bool StartsWithDecimalSeparator(ReadOnlySpan<char> s) =>
            s.StartsWith(GetDecimalSeparator().AsSpan(), Ordinal) || (acceptNumberDecimalSeparator && s.StartsWith(formatInfo.NumberDecimalSeparator.AsSpan(), Ordinal));

        bool EndsWithDecimalSeparator(ReadOnlySpan<char> s) =>
            s.EndsWith(GetDecimalSeparator().AsSpan(), Ordinal) || (acceptNumberDecimalSeparator && s.EndsWith(formatInfo.NumberDecimalSeparator.AsSpan(), Ordinal));

        bool HyphenIsNegativeSign()
        {
            if (hyphenIsNegativeSign is 0)
                hyphenIsNegativeSign = HyphenMatchesNegativeSign(formatInfo) ? 1 : -1;

            return hyphenIsNegativeSign > 0;
        }

        void TrimIfAllowed(ref ReadOnlySpan<char> s)
        {
            TrimStartIfAllowed(ref s);
            TrimEndIfAllowed(ref s);
        }

        void TrimStartIfAllowed(ref ReadOnlySpan<char> s)
        {
            if (allowLeadingWhite)
                s = s.TrimStart();
        }

        void TrimEndIfAllowed(ref ReadOnlySpan<char> s)
        {
            if (allowTrailingWhite)
                s = s.TrimEnd();
        }
    }

    private static bool TryParseBigInteger(ReadOnlySpan<char> s, NumberStyles style, IFormatProvider? provider, out BigInteger result)
    {
#if NETSTANDARD
        return BigInteger.TryParse(s.ToString(), style, provider, out result);
#else
        return BigInteger.TryParse(s, style, provider, out result);
#endif
    }

    /// <summary>
    /// Determines whether two separators differ. Separators are almost always a single character, which is compared faster than strings are.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SeparatorsDiffer(string a, string b) => a.Length is 1 && b.Length is 1 ? a[0] != b[0] : a != b;

    /// <summary>
    /// Determines whether a hyphen-minus in the input matches the negative sign of the culture, which is the case if the negative sign is a single minus sign
    /// like character (i.e. U+2212 MINUS SIGN in cultures such as sv-SE). This is the rule of <see cref="decimal"/> parsing on .NET 5 and later, which BigDecimal
    /// applies to the sign of the number on every framework. The hyphen-minus is only matched after the actual signs fail to match, so it never changes the
    /// result for input that parses without it. The sign of the exponent is parsed by <see cref="int"/> parsing of the runtime. A hyphen-minus is not matched if
    /// the positive sign, a separator or the currency symbol contains one, where it could also mean that (decimal parsing reads "9000-" as 9000 if the group
    /// separator is a hyphen-minus).
    /// </summary>
    private static bool HyphenMatchesNegativeSign(NumberFormatInfo info)
    {
        string negativeSign = info.NegativeSign;

        return negativeSign.Length is 1 && negativeSign[0] is '\u2012' or '\u207B' or '\u208B' or '\u2212' or '\u2796' or '\uFE63' or '\uFF0D' &&
            !ContainsHyphen(info.PositiveSign) &&
            !ContainsHyphen(info.NumberDecimalSeparator) &&
            !ContainsHyphen(info.NumberGroupSeparator) &&
            !ContainsHyphen(info.CurrencyDecimalSeparator) &&
            !ContainsHyphen(info.CurrencyGroupSeparator) &&
            !ContainsHyphen(info.CurrencySymbol);

        // The strings are short, so a loop is faster than a vectorized search.
        static bool ContainsHyphen(string s)
        {
            foreach (char c in s)
            {
                if (c is '-')
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Determines from the digit counts of the parts of a parsed value whether it needs an integer with more than <see cref="MaxIntegerDigits"/> digits, so
    /// that parsing fails up front instead of attempting it (a <see cref="BigInteger"/> cannot hold such a value on .NET 9 and later, and adding the parts
    /// would throw).
    /// </summary>
    /// <param name="wholeDigits">The number of digits of the whole part from its first nonzero digit to the units digit, or zero if it is zero.</param>
    /// <param name="wholeMantissaDigits">The number of digits of the whole part that are parsed as an integer, which excludes leading zeros and the trailing
    /// zeros that are removed before parsing, or zero if it is zero.</param>
    /// <param name="fractionalDigits">The number of digits of the fractional part up to its last nonzero digit, or zero if it is zero.</param>
    /// <param name="fractionalMantissaDigits">The number of those digits from the first nonzero digit, or zero if the fractional part is zero.</param>
    /// <param name="digitLimit">The digit limit, which is <see cref="MaxIntegerDigits"/> except in tests.</param>
    private static bool ExceedsDigitLimit(long wholeDigits, long wholeMantissaDigits, long fractionalDigits, long fractionalMantissaDigits, long digitLimit)
    {
        if (wholeMantissaDigits > digitLimit || fractionalMantissaDigits > digitLimit)
            return true;

        // The sum of nonzero parts has every digit from the first nonzero whole digit to the last nonzero fractional digit.
        return wholeMantissaDigits > 0 && fractionalMantissaDigits > 0 && wholeDigits + fractionalDigits > digitLimit;
    }

    /// <summary>
    /// Determines whether the text consists of ASCII digits only, which is what <see cref="BigInteger"/> parsing with <see cref="NumberStyles.None"/> accepts.
    /// </summary>
    private static bool IsAsciiDigits(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (c is < '0' or > '9')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Validates the whole part of a number like <see cref="BigInteger"/> parsing with <see cref="NumberStyles.AllowThousands"/> (or <see
    /// cref="NumberStyles.None"/> if <paramref name="groupSeparator"/> is <see langword="null"/>) does, without parsing it, and counts its digits.
    /// </summary>
    /// <param name="s">The text of the whole part.</param>
    /// <param name="groupSeparator">The group separator, which is accepted anywhere after the first digit, or <see langword="null"/> if group separators are not
    /// allowed.</param>
    /// <param name="alternateGroupSeparator">Another group separator that is accepted where <paramref name="groupSeparator"/> does not match (the number group
    /// separator of currency input, like <see cref="decimal"/> parsing accepts it), or <see langword="null"/>.</param>
    /// <param name="destination">Receives the digits from the first nonzero digit on (<paramref name="digits"/> of them) without the group separators, unless
    /// it is empty. It must be as long as <paramref name="s"/> otherwise.</param>
    /// <param name="digits">The number of digits from the first nonzero digit on, or zero if there is none.</param>
    /// <param name="mantissaDigits">The number of digits from the first to the last nonzero digit, or zero if there is none.</param>
    /// <param name="significantLength">The length of the text up to and including the last nonzero digit, which parses to the mantissa digits.</param>
    /// <param name="usedRuntimeRule">Whether the result depends on a matching rule that differs between runtimes (see <see cref="GroupSeparatorMatching"/>),
    /// i.e. a separator with a null character, a space-like character matched to a different one or null characters after the number.</param>
    /// <returns><see langword="true"/> if the text is valid, otherwise <see langword="false"/>.</returns>
    private static bool TryCountWholeDigits(
        ReadOnlySpan<char> s,
        string? groupSeparator,
        string? alternateGroupSeparator,
        Span<char> destination,
        out long digits,
        out long mantissaDigits,
        out int significantLength,
        out bool usedRuntimeRule)
    {
        // Like the number parsing of the runtime: a digit is accepted first, otherwise a group separator if a digit came before it, and the text must have a
        // digit. Some runtimes match separators only up to their first null character.

        usedRuntimeRule = false;
        groupSeparator = GetMatchedSeparator(groupSeparator, ref usedRuntimeRule);
        alternateGroupSeparator = GetMatchedSeparator(alternateGroupSeparator, ref usedRuntimeRule);

        bool hasDigit = false;
        long count = 0;
        digits = 0;
        mantissaDigits = 0;
        significantLength = 0;

        for (int i = 0; i < s.Length;)
        {
            char c = s[i];

            if (c is >= '0' and <= '9')
            {
                hasDigit = true;
                i++;

                if (c is not '0')
                {
                    mantissaDigits = ++count;
                    significantLength = i;
                }
                else if (count > 0)
                {
                    count++;
                }

                if (count > 0 && !destination.IsEmpty)
                    destination[(int)count - 1] = c;
            }
            else if (hasDigit && groupSeparator is { Length: > 0 } && GroupSeparatorMatching.StartsWithGroupSeparator(s[i..], groupSeparator, ref usedRuntimeRule))
            {
                i += groupSeparator.Length;
            }
            else if (hasDigit && alternateGroupSeparator is { Length: > 0 } &&
                GroupSeparatorMatching.StartsWithGroupSeparator(s[i..], alternateGroupSeparator, ref usedRuntimeRule))
            {
                i += alternateGroupSeparator.Length;
            }
            else if (hasDigit && GroupSeparatorMatching.TrailingNullsAllowed && s[i..].TrimStart('\0').Length is 0)
            {
                usedRuntimeRule = true;
                break;
            }
            else
            {
                return false;
            }
        }

        digits = count;
        return hasDigit;

        static string? GetMatchedSeparator(string? separator, ref bool usedRuntimeRule)
        {
            int nullIndex = separator?.IndexOf('\0') ?? -1;

            if (nullIndex < 0)
                return separator;

            usedRuntimeRule = true;
            return GroupSeparatorMatching.NullEndsSeparator ? separator!.Substring(0, nullIndex) : separator;
        }
    }

    /// <summary>
    /// Matches group separators in the input like the number parsing of the runtime does. The rules that differ between runtimes are not hard-coded but
    /// probed once with the runtime's own <see cref="BigInteger"/> parsing.
    /// </summary>
    private static class GroupSeparatorMatching
    {
        /// <summary>
        /// Gets a value indicating whether the runtime matches a group separator only up to its first null character (.NET Framework and .NET 10 and earlier
        /// do, and .NET 11 matches the whole separator).
        /// </summary>
        public static bool NullEndsSeparator { get; } = Accepts("1,000", ",\0x");

        /// <summary>
        /// Gets a value indicating whether the runtime accepts null characters after the digits.
        /// </summary>
        public static bool TrailingNullsAllowed { get; } = Accepts("1\0", ",");

        // The characters that the runtime may match to each other: a space, U+00A0 NO-BREAK SPACE and U+202F NARROW NO-BREAK SPACE.
        private static readonly char[] SpaceLikeCharacters = [' ', '\u00A0', '\u202F'];

        // Whether a space-like character in the input (first index) matches a different one in a separator (second index): .NET Framework matches a space to
        // U+00A0, .NET 10 also to U+202F, and .NET 11 matches all three to each other.
        private static readonly bool[,] SpaceLikeMatches = ProbeSpaceLikeMatches();

        public static bool StartsWithGroupSeparator(ReadOnlySpan<char> s, string groupSeparator, ref bool usedRuntimeRule)
        {
            if (s.Length < groupSeparator.Length)
                return false;

            bool substituted = false;

            for (int i = 0; i < groupSeparator.Length; i++)
            {
                char c = s[i];
                char expected = groupSeparator[i];

                if (c == expected)
                    continue;

                int inputIndex = Array.IndexOf(SpaceLikeCharacters, c);
                int separatorIndex = Array.IndexOf(SpaceLikeCharacters, expected);

                if (inputIndex < 0 || separatorIndex < 0 || !SpaceLikeMatches[inputIndex, separatorIndex])
                    return false;

                substituted = true;
            }

            usedRuntimeRule |= substituted;
            return true;
        }

        private static bool[,] ProbeSpaceLikeMatches()
        {
            var matches = new bool[SpaceLikeCharacters.Length, SpaceLikeCharacters.Length];

            for (int input = 0; input < SpaceLikeCharacters.Length; input++)
            {
                for (int separator = 0; separator < SpaceLikeCharacters.Length; separator++)
                    matches[input, separator] = Accepts("1" + SpaceLikeCharacters[input] + "000", SpaceLikeCharacters[separator].ToString());
            }

            return matches;
        }

        private static bool Accepts(string s, string groupSeparator)
        {
            var info = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            info.NumberGroupSeparator = groupSeparator;

            return TryParseBigInteger(s.AsSpan(), NumberStyles.AllowThousands, info, out _);
        }
    }
}