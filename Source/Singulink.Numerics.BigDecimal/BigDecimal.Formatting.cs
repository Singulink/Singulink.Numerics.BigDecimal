using System;
using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Singulink.Numerics.Utilities;

namespace Singulink.Numerics;

/// <content>
/// Contains string formatting functionality for <see cref="BigDecimal"/>.
/// </content>
#if NET
partial struct BigDecimal : IFormattable, ISpanFormattable
#else
partial struct BigDecimal : IFormattable
#endif
{
#if !NET
    private const int StackAllocCharThreshold = 512;
#endif

    // The maximum length of a string (the internal string.MaxLength constant of .NET, which is also the limit of 64-bit .NET Framework).
    private const int MaxStringLength = 0x3FFFFFDF;

    private enum FormatKind
    {
        /// <summary>
        /// Decimal form output: the whole part, followed by a decimal separator and the fractional digits if there are any (i.e. "-1,234.50").
        /// </summary>
        Decimal,

        /// <summary>
        /// Scientific notation output (i.e. "1.23E+005").
        /// </summary>
        Exponential,

        /// <summary>
        /// Invariant culture mantissa followed by "E" and the exponent (i.e. "123E-2").
        /// </summary>
        RoundTrip,
    }

    /// <summary>
    /// The standard format that determines the sign pattern, symbols and separators of decimal form output.
    /// </summary>
    private enum DecimalStyle
    {
        /// <summary>
        /// "G": negative sign prefix, no group separators.
        /// </summary>
        General,

        /// <summary>
        /// "F": negative sign prefix, no group separators.
        /// </summary>
        FixedPoint,

        /// <summary>
        /// "N": <see cref="NumberFormatInfo.NumberNegativePattern"/> and number group separators.
        /// </summary>
        Number,

        /// <summary>
        /// "C": currency patterns, symbol and separators.
        /// </summary>
        Currency,

        /// <summary>
        /// "P": percent patterns, symbol and separators.
        /// </summary>
        Percent,
    }

    /// <summary>
    /// Returns a full-precision decimal form string representation of this value using the current culture.
    /// </summary>
    public override string ToString() => ToString(null);

    /// <summary>
    /// Returns a string representation of this value.
    /// </summary>
    /// <param name="format">The string format to use. The "G" format is used if none is provided.</param>
    /// <param name="formatProvider">The format provider that will be used to obtain number format information. The current culture is used if none is
    /// provided.</param>
    /// <remarks>
    /// <para>String format is composed of a format specifier followed by an optional precision specifier.</para>
    /// <para>Format specifiers:</para>
    /// <list type="table">
    ///   <listheader>
    ///     <term>Specifier</term>
    ///     <term>Name</term>
    ///     <description>Description</description>
    ///   </listheader>
    ///   <item>
    ///     <term>"G"</term>
    ///     <term>General</term>
    ///     <description>Default format specifier if none is provided. Precision specifier determines the number of significant digits. If the precision
    ///     specifier is omitted then the value is written out in full precision decimal form. If a precision specifier is provided then the value is rounded
    ///     to that many significant digits, and scientific notation is used if decimal form would need 6 or more trailing zeros (i.e. 1E+06 instead of
    ///     1000000) or 5 or more zeros between the decimal separator and the first significant digit (i.e. 1E-06 instead of 0.000001). Scientific notation
    ///     exponents contain a sign and at least two digits.</description>
    ///   </item>
    ///   <item>
    ///     <term>"F"</term>
    ///     <term>Fixed-point</term>
    ///     <description>Precision specifier determines the number of decimal digits. Default value is <see cref="NumberFormatInfo.NumberDecimalDigits"/>.</description>
    ///   </item>
    ///   <item>
    ///     <term>"N"</term>
    ///     <term>Number</term>
    ///     <description>Like fixed-point, but also outputs group separators. Precision specifier determines the number of decimal digits. Default value is <see cref="NumberFormatInfo.NumberDecimalDigits"/>.</description>
    ///   </item>
    ///   <item>
    ///     <term>"E"</term>
    ///     <term>Exponential</term>
    ///     <description>Exponential (scientific) notation. Precision specifier determines the number of decimal digits. Default value is 6. The exponent
    ///     always contains a sign and at least three digits.</description>
    ///   </item>
    ///   <item>
    ///     <term>"C"</term>
    ///     <term>Currency</term>
    ///     <description>Precision specifier determines the number of decimal digits. Default value is <see cref="NumberFormatInfo.CurrencyDecimalDigits"/>.</description>
    ///   </item>
    ///   <item>
    ///     <term>"P"</term>
    ///     <term>Percentage</term>
    ///     <description>Precision specifier determines the number of decimal digits. Default value is <see cref="NumberFormatInfo.PercentDecimalDigits"/>.</description>
    ///   </item>
    ///   <item>
    ///     <term>"R"</term>
    ///     <term>Round-trip</term>
    ///     <description>Outputs the mantissa followed by <c>E</c> and then the exponent, always using the <see cref="CultureInfo.InvariantCulture"/>.
    ///     Parsing the output requires a style that allows exponents such as <see cref="NumberStyles.Float"/> since the default style of the parsing methods
    ///     is <see cref="NumberStyles.Number"/>.</description>
    ///   </item>
    /// </list>
    /// <para>Format specifiers are case-insensitive, but lowercase "g" and "e" specifiers produce a lowercase exponent character ("e") when scientific
    /// notation is used, matching the behavior of the standard .NET numeric types.</para>
    /// <para>Values are rounded using <see cref="RoundingMode.MidpointAwayFromZero"/> when the format does not have enough precision to represent the value
    /// exactly.</para>
    /// </remarks>
    /// <exception cref="OverflowException">The output would be longer than the maximum length of a string (1,073,741,791 characters), i.e. the decimal
    /// form of 1E+2000000000 or 1E-2000000000, or a precision specifier of more than a billion decimals.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        var plan = FormatPlan.Create(this, format.AsSpan(), formatProvider);
        long length = plan.GetLength();

        if (length > MaxStringLength)
            ThrowOutputTooLong(length);

        return CreateString(plan, (int)length);
    }

    /// <summary>
    /// Tries to format this value into the provided span of characters.
    /// </summary>
    /// <param name="destination">The span in which to write this value formatted as a span of characters.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters that were written in <paramref name="destination"/>.</param>
    /// <param name="format">The string format to use. The "G" format is used if none is provided.</param>
    /// <param name="provider">The format provider that will be used to obtain number format information. The current culture is used if none is
    /// provided.</param>
    /// <returns><see langword="true"/> if the formatting was successful; otherwise, <see langword="false"/> if <paramref name="destination"/> was too
    /// small.</returns>
    /// <remarks>
    /// <para>See <see cref="ToString(string?, IFormatProvider?)"/> for details on the supported format specifiers.</para>
    /// <para>The length of the output is determined before anything is written, so a destination that is too small is detected without formatting the
    /// value.</para>
    /// </remarks>
    /// <exception cref="OverflowException"><paramref name="destination"/> is too small and the output would be longer than the maximum length of a string
    /// (see <see cref="ToString(string?, IFormatProvider?)"/>). Returning <see langword="false"/> would make callers that grow their buffer until the value
    /// fits (such as string interpolation) try forever, since such output can never become a string.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        var plan = FormatPlan.Create(this, format, provider);
        long length = plan.GetLength();

        if (length > destination.Length)
        {
            if (length > MaxStringLength)
                ThrowOutputTooLong(length);

            charsWritten = 0;
            return false;
        }

        plan.Write(destination[..(int)length]);
        charsWritten = (int)length;
        return true;
    }

    private static void ThrowOutputTooLong(long length)
    {
        Throw.OverflowEx($"The formatted value would be {length} characters long, which is more than the maximum length of a string ({MaxStringLength}).");
    }

#if NET
    private static string CreateString(in FormatPlan plan, int length) => string.Create(length, plan, static (destination, plan) => plan.Write(destination));
#else
    private static unsafe string CreateString(in FormatPlan plan, int length)
    {
        if (length <= StackAllocCharThreshold)
        {
            Span<char> buffer = stackalloc char[length];
            plan.Write(buffer);
            return buffer.ToString();
        }

        // The output is written into a new string directly so that huge outputs don't need a second buffer of the same size.
        string result = new('\0', length);

        fixed (char* chars = result)
            plan.Write(new Span<char>(chars, length));

        return result;
    }
#endif

    /// <summary>
    /// Formats an integer using the specified standard format string and writes it to the destination.
    /// </summary>
    private static bool TryFormatInteger(BigInteger value, Span<char> destination, out int charsWritten, string format, NumberFormatInfo info)
    {
#if NET
        return value.TryFormat(destination, out charsWritten, format, info);
#else
        return TryCopy(value.ToString(format, info), destination, out charsWritten);
#endif
    }

#if !NET
    private static bool TryCopy(string value, Span<char> destination, out int charsWritten)
    {
        if (destination.Length < value.Length)
        {
            charsWritten = 0;
            return false;
        }

        value.AsSpan().CopyTo(destination);
        charsWritten = value.Length;
        return true;
    }
#endif

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private static int CountDigits(ulong value)
    {
        int count = 1;

        while (value >= 10)
        {
            value /= 10;
            count++;
        }

        return count;
    }

    /// <summary>
    /// Writes the digits of the value right-aligned into the destination, filling any remaining leading characters with zeros.
    /// </summary>
    private static void WriteDigits(ulong value, Span<char> destination)
    {
        for (int i = destination.Length - 1; i >= 0; i--)
        {
            destination[i] = (char)('0' + (int)(value % 10));
            value /= 10;
        }

        Debug.Assert(value is 0, "destination was too small to hold all the digits");
    }

    /// <summary>
    /// Gets the number of group separators that a whole part with the given number of digits contains, using the same rules as the standard .NET numeric
    /// formats: separators are placed between groups of the given sizes counted from the last digit, the last size repeats, and a size of zero ends the
    /// grouping.
    /// </summary>
    private static long CountGroupSeparators(long digits, int[] groupSizes)
    {
        if (groupSizes.Length is 0 || groupSizes[0] is 0)
            return 0;

        long count = 0;
        long boundary = groupSizes[0];
        int index = 0;

        while (digits > boundary)
        {
            count++;

            if (index < groupSizes.Length - 1)
                index++;

            int size = groupSizes[index];

            if (size is 0)
                break;

            if (index == groupSizes.Length - 1)
            {
                // The last size repeats, so the remaining separators are at boundary + size, boundary + 2 * size, etc. while there are digits before them.
                count += (digits - boundary - 1) / size;
                break;
            }

            boundary += size;
        }

        return count;
    }

    /// <summary>
    /// Describes how a value should be formatted after the format string has been parsed and the value has been rounded to the required precision. The
    /// rounded value is kept as a mantissa and a <see langword="long"/> exponent, and the exact length of the output is known before anything is written.
    /// </summary>
    private readonly struct FormatPlan
    {
        private const int DefaultExponentialDecimals = 6;
        private const int ExponentialMinExponentDigits = 3;
        private const int GeneralMinExponentDigits = 2;

        // Mantissas with at most this many digits fit in a long and their digits are written without BigInteger formatting.
        private const int MaxSmallMantissaDigits = 18;

        // The sign/symbol patterns of the standard .NET numeric formats: '#' is the number, '$' the currency (or percent) symbol, '-' the negative sign and
        // any other character is written as is.

        private static readonly string[] NumberNegativePatterns = ["(#)", "-#", "- #", "#-", "# -"];

        private static readonly string[] CurrencyPositivePatterns = ["$#", "#$", "$ #", "# $"];

        private static readonly string[] CurrencyNegativePatterns = [
            "($#)",
            "-$#",
            "$-#",
            "$#-",
            "(#$)",
            "-#$",
            "#-$",
            "#$-",
            "-# $",
            "-$ #",
            "# $-",
            "$ #-",
            "$ -#",
            "#- $",
            "($ #)",
            "(# $)",
            "$- #",
        ];

        private readonly BigInteger _mantissa;
        private readonly long _exponent;
        private readonly int _precision;
        private readonly NumberFormatInfo _info;
        private readonly FormatKind _kind;
        private readonly DecimalStyle _style;
        private readonly int _decimals;
        private readonly int _minExponentDigits;
        private readonly char _exponentChar;
        private readonly int[]? _groupSizes;

        /// <summary>
        /// Initializes a new instance of the <see cref="FormatPlan"/> struct.
        /// </summary>
        /// <param name="kind">The kind of output to produce.</param>
        /// <param name="mantissa">The mantissa of the value to format, already rounded as required by the format.</param>
        /// <param name="exponent">The exponent of the value to format.</param>
        /// <param name="precision">The number of digits of the mantissa (1 for zero).</param>
        /// <param name="info">The number format info to use.</param>
        /// <param name="style">The style of <see cref="FormatKind.Decimal"/> output.</param>
        /// <param name="decimals">For <see cref="FormatKind.Decimal"/>: the fixed number of decimal places, or -1 to output only as many as needed. For <see
        /// cref="FormatKind.Exponential"/>: the number of digits after the decimal separator.</param>
        /// <param name="minExponentDigits">Minimum number of exponent digits for <see cref="FormatKind.Exponential"/>.</param>
        /// <param name="exponentChar">The exponent character for <see cref="FormatKind.Exponential"/>.</param>
        private FormatPlan(
            FormatKind kind,
            BigInteger mantissa,
            long exponent,
            int precision,
            NumberFormatInfo info,
            DecimalStyle style,
            int decimals,
            int minExponentDigits = 0,
            char exponentChar = 'E')
        {
            _kind = kind;
            _mantissa = mantissa;
            _exponent = exponent;
            _precision = precision;
            _info = info;
            _style = style;
            _decimals = decimals;
            _minExponentDigits = minExponentDigits;
            _exponentChar = exponentChar;

            // The group sizes getters return a copy, so they are only read when there can be a group separator.
            if (kind is FormatKind.Decimal && precision + exponent > 1)
            {
                _groupSizes = style switch {
                    DecimalStyle.Number => info.NumberGroupSizes,
                    DecimalStyle.Currency => info.CurrencyGroupSizes,
                    DecimalStyle.Percent => info.PercentGroupSizes,
                    _ => null,
                };
            }
        }

        /// <summary>
        /// Gets the number of digits before the decimal separator (1 for values below one, which have a zero whole part).
        /// </summary>
        private long WholeDigitCount => Math.Max(1, _precision + _exponent);

        /// <summary>
        /// Gets the number of digits after the decimal separator.
        /// </summary>
        private long FractionDigitCount => _decimals >= 0 ? _decimals : Math.Max(0, -_exponent);

        private string DecimalSeparator => _style switch {
            DecimalStyle.Currency => _info.CurrencyDecimalSeparator,
            DecimalStyle.Percent => _info.PercentDecimalSeparator,
            _ => _info.NumberDecimalSeparator,
        };

        private string GroupSeparator => _style switch {
            DecimalStyle.Number => _info.NumberGroupSeparator,
            DecimalStyle.Currency => _info.CurrencyGroupSeparator,
            DecimalStyle.Percent => _info.PercentGroupSeparator,
            _ => string.Empty,
        };

        private string Symbol => _style switch {
            DecimalStyle.Currency => _info.CurrencySymbol,
            DecimalStyle.Percent => _info.PercentSymbol,
            _ => string.Empty,
        };

        public static FormatPlan Create(BigDecimal value, ReadOnlySpan<char> format, IFormatProvider? provider)
        {
            format = format.Trim();
            var info = NumberFormatInfo.GetInstance(provider);

            char specifier = 'G';
            int precision = -1;

            if (format.Length > 0)
            {
                specifier = format[0];

                if (format.Length > 1 && !TryParsePrecision(format[1..], out precision))
                    Throw.FormatEx($"Invalid precision specifier: '{format[1..].ToString()}'");
            }

            switch (char.ToUpperInvariant(specifier))
            {
                case 'G':
                    return CreateGeneral(value, info, precision, specifier is 'g' ? 'e' : 'E');
                case 'F':
                    return CreateFixed(value, info, DecimalStyle.FixedPoint, precision < 0 ? info.NumberDecimalDigits : precision);
                case 'N':
                    return CreateFixed(value, info, DecimalStyle.Number, precision < 0 ? info.NumberDecimalDigits : precision);
                case 'E':
                    return CreateExponential(value, info, precision < 0 ? DefaultExponentialDecimals : precision, ExponentialMinExponentDigits, specifier is 'e' ? 'e' : 'E');
                case 'C':
                    return CreateFixed(value, info, DecimalStyle.Currency, precision < 0 ? info.CurrencyDecimalDigits : precision);
                case 'P':
                    return CreatePercent(value, info, precision < 0 ? info.PercentDecimalDigits : precision);
                case 'R':
                    return new FormatPlan(FormatKind.RoundTrip, value._mantissa, value._exponent, value.Precision, info, DecimalStyle.General, 0);
                default:
                    return Throw.FormatEx<FormatPlan>($"Format specifier was invalid: '{specifier}'.");
            }
        }

        /// <summary>
        /// Gets the exact length of the formatted output.
        /// </summary>
        public long GetLength()
        {
            switch (_kind)
            {
                case FormatKind.RoundTrip:
                    long length = (_mantissa.Sign < 0 ? 1 : 0) + (long)_precision;

                    if (_exponent is not 0)
                        length += 1 + (_exponent < 0 ? 1 : 0) + CountDigits((ulong)Math.Abs(_exponent));

                    return length;

                case FormatKind.Exponential:
                    long exponent = GetScientificExponent();
                    string exponentSign = exponent < 0 ? _info.NegativeSign : _info.PositiveSign;

                    return (_mantissa.Sign < 0 ? _info.NegativeSign.Length : 0) + 1 +
                        (_decimals > 0 ? _info.NumberDecimalSeparator.Length + (long)_decimals : 0) +
                        1 + exponentSign.Length + GetExponentDigitCount(exponent);

                default:
                    long numberLength = GetNumberLength();
                    long decimalLength = 0;

                    foreach (char c in GetPattern())
                    {
                        decimalLength += c switch {
                            '#' => numberLength,
                            '$' => Symbol.Length,
                            '-' => _info.NegativeSign.Length,
                            _ => 1,
                        };
                    }

                    return decimalLength;
            }
        }

        /// <summary>
        /// Writes the output into a destination of exactly the length returned by <see cref="GetLength"/>.
        /// </summary>
        public void Write(Span<char> destination)
        {
            Debug.Assert(destination.Length == GetLength(), "destination must have the exact length of the output");

            switch (_kind)
            {
                case FormatKind.RoundTrip:
                    WriteRoundTrip(destination);
                    break;
                case FormatKind.Exponential:
                    WriteExponential(destination);
                    break;
                default:
                    WriteDecimal(destination);
                    break;
            }
        }

        private static bool TryParsePrecision(ReadOnlySpan<char> value, out int precision)
        {
            long result = 0;

            foreach (char c in value)
            {
                if (!IsAsciiDigit(c))
                {
                    precision = 0;
                    return false;
                }

                result = (result * 10) + (c - '0');

                if (result > int.MaxValue)
                {
                    precision = 0;
                    return false;
                }
            }

            precision = (int)result;
            return true;
        }

        private static FormatPlan CreateGeneral(BigDecimal value, NumberFormatInfo info, int precision, char exponentChar)
        {
            if (precision > 0)
            {
                var (mantissa, exponent, digits) = RoundToSignificantDigits(value, precision);

                if (GetEstimatedFullDecimalLength(exponent, digits) > GetEstimatedExponentialLength(digits))
                    return new FormatPlan(FormatKind.Exponential, mantissa, exponent, digits, info, DecimalStyle.General, digits - 1, GeneralMinExponentDigits, exponentChar);

                return new FormatPlan(FormatKind.Decimal, mantissa, exponent, digits, info, DecimalStyle.General, -1);
            }

            return CreateDecimal(value, info, DecimalStyle.General, -1);

            static long GetEstimatedFullDecimalLength(long exponent, int precision)
            {
                if (exponent >= 0)
                    return precision + exponent;

                return precision + Math.Max(0, -exponent - precision) + 1; // digits + additional leading zeros + decimal separator
            }

            static long GetEstimatedExponentialLength(int precision) => precision + 5L; // .E+99
        }

        private static FormatPlan CreateFixed(BigDecimal value, NumberFormatInfo info, DecimalStyle style, int decimals)
        {
            return CreateDecimal(Round(value, decimals, RoundingMode.MidpointAwayFromZero), info, style, decimals);
        }

        private static FormatPlan CreatePercent(BigDecimal value, NumberFormatInfo info, int decimals)
        {
            // The value is multiplied by 100. Values with an exponent close to the maximum are integers, so they don't need rounding and only the exponent
            // of the plan changes (the output is far too long to be written anyway).
            if (value._exponent > int.MaxValue - 2)
                return new FormatPlan(FormatKind.Decimal, value._mantissa, value._exponent + 2L, value._precision, info, DecimalStyle.Percent, decimals);

            return CreateFixed(ShiftDecimal(value, 2), info, DecimalStyle.Percent, decimals);
        }

        private static FormatPlan CreateExponential(BigDecimal value, NumberFormatInfo info, int decimals, int minExponentDigits, char exponentChar)
        {
            // A precision specifier of int.MaxValue has more digits than any value, so there is nothing to round.
            var (mantissa, exponent, digits) = decimals < value.Precision - 1
                ? RoundToSignificantDigits(value, decimals + 1)
                : (value._mantissa, value._exponent, value.Precision);

            return new FormatPlan(FormatKind.Exponential, mantissa, exponent, digits, info, DecimalStyle.General, decimals, minExponentDigits, exponentChar);
        }

        /// <summary>
        /// Rounds the value half away from zero to the given number of significant digits and normalizes it. The exponent is a <see langword="long"/> since
        /// dropping digits moves the exponent of the mantissa beyond the exponent range (i.e. 12E+2147483647 rounded to one digit is 1E+2147483648), and so
        /// can a carry into a new digit (999E+2147483645 rounded to two digits is 1E+2147483648).
        /// </summary>
        private static (BigInteger Mantissa, long Exponent, int Precision) RoundToSignificantDigits(BigDecimal value, int digits)
        {
            int extraDigits = value.Precision - digits;

            if (extraDigits <= 0)
                return (value._mantissa, value._exponent, value.Precision);

            var mantissa = value._mantissa.Divide(GetPowerOfTen(extraDigits), RoundingMode.MidpointAwayFromZero);
            long exponent = (long)value._exponent + extraDigits;
            var (precision, trailingZeros) = mantissa.CountDigitsAndTrailingZeros();

            if (trailingZeros > 0)
            {
                mantissa /= GetPowerOfTen(trailingZeros);
                exponent += trailingZeros;
                precision -= trailingZeros;
            }

            return (mantissa, exponent, precision);
        }

        /// <summary>
        /// Creates a plan that outputs the value in decimal form.
        /// </summary>
        /// <param name="value">The value to format, already rounded to the required number of decimals.</param>
        /// <param name="info">The number format info to use.</param>
        /// <param name="style">The style of the output.</param>
        /// <param name="decimals">The fixed number of decimal places, or -1 to output only as many as needed.</param>
        private static FormatPlan CreateDecimal(BigDecimal value, NumberFormatInfo info, DecimalStyle style, int decimals)
        {
            return new FormatPlan(FormatKind.Decimal, value._mantissa, value._exponent, value.Precision, info, style, decimals);
        }

        /// <summary>
        /// Maps a percent pattern onto the currency pattern that writes percentages the same way, with the percent symbol in place of the currency symbol.
        /// </summary>
        private static int PositivePercentagePatternToCurrencyPattern(int positivePercentagePattern) => positivePercentagePattern switch {
            0 => 3,
            1 => 1,
            2 => 0,
            3 => 2,
            _ => Throw.NotSupportedEx<int>("Unsupported positive percentage pattern."),
        };

        private static int NegativePercentagePatternToCurrencyPattern(int negativePercentagePattern) => negativePercentagePattern switch {
            0 => 8,
            1 => 5,
            2 => 1,
            3 => 2,
            4 => 3,
            5 => 6,
            6 => 7,
            7 => 9,
            8 => 10,
            9 => 11,
            10 => 12,
            11 => 13,
            _ => Throw.NotSupportedEx<int>("Unsupported negative percentage pattern."),
        };

        private int GetExponentDigitCount(long exponent) => Math.Max(_minExponentDigits, CountDigits((ulong)Math.Abs(exponent)));

        /// <summary>
        /// Gets the exponent of the value in scientific notation, i.e. 2 for 1.23E+002.
        /// </summary>
        private long GetScientificExponent() => _mantissa.IsZero ? 0 : _precision - 1 + _exponent;

        /// <summary>
        /// Gets the sign/symbol pattern of decimal form output.
        /// </summary>
        private string GetPattern()
        {
            bool negative = _mantissa.Sign < 0;

            return _style switch {
                DecimalStyle.Number => negative ? NumberNegativePatterns[_info.NumberNegativePattern] : "#",
                DecimalStyle.Currency => negative
                    ? CurrencyNegativePatterns[_info.CurrencyNegativePattern]
                    : CurrencyPositivePatterns[_info.CurrencyPositivePattern],
                DecimalStyle.Percent => negative
                    ? CurrencyNegativePatterns[NegativePercentagePatternToCurrencyPattern(_info.PercentNegativePattern)]
                    : CurrencyPositivePatterns[PositivePercentagePatternToCurrencyPattern(_info.PercentPositivePattern)],
                _ => negative ? "-#" : "#",
            };
        }

        /// <summary>
        /// Gets the length of the number part of decimal form output: the whole digits with any group separators, and the decimal separator followed by the
        /// fractional digits if there are any.
        /// </summary>
        private long GetNumberLength()
        {
            long wholeDigits = WholeDigitCount;
            long fractionDigits = FractionDigitCount;
            long length = wholeDigits;

            if (_groupSizes is not null)
                length += CountGroupSeparators(wholeDigits, _groupSizes) * GroupSeparator.Length;

            if (fractionDigits > 0)
                length += DecimalSeparator.Length + fractionDigits;

            return length;
        }

        /// <summary>
        /// Gets the digits of the magnitude of the mantissa. Small mantissas are written into the provided buffer, larger ones into a rented buffer that must
        /// be returned to the shared array pool (if not <see langword="null"/>).
        /// </summary>
        private ReadOnlySpan<char> GetMantissaDigits(Span<char> smallBuffer, out char[]? rentedBuffer)
        {
            if (_precision <= MaxSmallMantissaDigits)
            {
                rentedBuffer = null;
                var digits = smallBuffer[.._precision];
                WriteDigits((ulong)Math.Abs((long)_mantissa), digits);
                return digits;
            }

#if NET
            rentedBuffer = ArrayPool<char>.Shared.Rent(_precision + 1);
            bool formatted = _mantissa.TryFormat(rentedBuffer, out int length, default, NumberFormatInfo.InvariantInfo);
            Debug.Assert(formatted && length == _precision + (_mantissa.Sign < 0 ? 1 : 0), "unexpected mantissa format result");

            return rentedBuffer.AsSpan(length - _precision, _precision);
#else
            rentedBuffer = null;
            string s = _mantissa.ToString(CultureInfo.InvariantCulture);
            return s.AsSpan(s.Length - _precision);
#endif
        }

        private void WriteRoundTrip(Span<char> destination)
        {
            int position;

            if (_precision <= MaxSmallMantissaDigits)
            {
                position = 0;

                if (_mantissa.Sign < 0)
                    destination[position++] = '-';

                WriteDigits((ulong)Math.Abs((long)_mantissa), destination.Slice(position, _precision));
                position += _precision;
            }
            else
            {
                // The invariant format of the mantissa is the sign followed by the digits, which is written directly.
                bool formatted = TryFormatInteger(_mantissa, destination, out position, "D", NumberFormatInfo.InvariantInfo);
                Debug.Assert(formatted && position == _precision + (_mantissa.Sign < 0 ? 1 : 0), "unexpected mantissa format result");
            }

            if (_exponent is not 0)
            {
                destination[position++] = 'E';

                if (_exponent < 0)
                    destination[position++] = '-';

                WriteDigits((ulong)Math.Abs(_exponent), destination[position..]);
            }
        }

        private void WriteExponential(Span<char> destination)
        {
            var info = _info;
            int digitCount = _precision;
            Debug.Assert(digitCount <= _decimals + 1, "value has more significant digits than the format allows");

            long exponent = GetScientificExponent();
            string exponentSign = exponent < 0 ? info.NegativeSign : info.PositiveSign;
            int exponentDigits = GetExponentDigitCount(exponent);
            string decimalSeparator = info.NumberDecimalSeparator;
            int signLength = _mantissa.Sign < 0 ? info.NegativeSign.Length : 0;

            // Writes the sign (if negative) followed by all the digits:

            bool formatted = TryFormatInteger(_mantissa, destination, out int mantissaLength, "D", info);
            Debug.Assert(formatted && mantissaLength == signLength + digitCount, "unexpected mantissa format result");

            int position = signLength + 1;

            if (_decimals > 0)
            {
                // Shift the digits after the first digit over to make room for the decimal separator and then pad with zeros to the required decimals.

                int remainingDigits = digitCount - 1;
                destination.Slice(position, remainingDigits).CopyTo(destination[(position + decimalSeparator.Length)..]);
                decimalSeparator.AsSpan().CopyTo(destination[position..]);
                position += decimalSeparator.Length + remainingDigits;

                int zeroPadding = _decimals - remainingDigits;
                destination.Slice(position, zeroPadding).Fill('0');
                position += zeroPadding;
            }

            destination[position++] = _exponentChar;
            exponentSign.AsSpan().CopyTo(destination[position..]);
            position += exponentSign.Length;
            WriteDigits((ulong)Math.Abs(exponent), destination.Slice(position, exponentDigits));
        }

        private void WriteDecimal(Span<char> destination)
        {
            Span<char> smallBuffer = stackalloc char[MaxSmallMantissaDigits];
            var digits = GetMantissaDigits(smallBuffer, out char[]? rentedBuffer);

            try
            {
                WriteDecimal(destination, digits);
            }
            finally
            {
                if (rentedBuffer is not null)
                    ArrayPool<char>.Shared.Return(rentedBuffer);
            }
        }

        private void WriteDecimal(Span<char> destination, ReadOnlySpan<char> digits)
        {
            // The mantissa digits are split at the decimal point: the whole part is the leading digits followed by any zeros up to the decimal point (or a
            // single zero if there are none), and the fraction is any zeros after the decimal point, the trailing digits and any zeros up to the required
            // decimals. Zeros are written out as characters, so values like 1E-600000000 don't need a power of ten.

            long fractionDigitCount = FractionDigitCount;
            int wholeMantissaDigits = (int)Math.Min(_precision, Math.Max(0, _precision + _exponent));
            int fractionMantissaDigits = _precision - wholeMantissaDigits;

            var wholeDigits = wholeMantissaDigits > 0 ? digits[..wholeMantissaDigits] : "0".AsSpan();
            int wholeZeros = (int)Math.Max(0, _exponent);
            var fractionDigits = digits[wholeMantissaDigits..];
            int fractionLeadingZeros = _exponent < 0 ? (int)(-_exponent - fractionMantissaDigits) : 0;
            int fractionTrailingZeros = (int)(fractionDigitCount - fractionLeadingZeros - fractionMantissaDigits);

            int position = 0;

            foreach (char c in GetPattern())
            {
                switch (c)
                {
                    case '#':
                        position += WriteWhole(destination[position..], wholeDigits, wholeZeros);

                        if (fractionDigitCount > 0)
                        {
                            string decimalSeparator = DecimalSeparator;
                            decimalSeparator.AsSpan().CopyTo(destination[position..]);
                            position += decimalSeparator.Length;

                            destination.Slice(position, fractionLeadingZeros).Fill('0');
                            position += fractionLeadingZeros;

                            fractionDigits.CopyTo(destination[position..]);
                            position += fractionDigits.Length;

                            destination.Slice(position, fractionTrailingZeros).Fill('0');
                            position += fractionTrailingZeros;
                        }

                        break;
                    case '$':
                        Symbol.AsSpan().CopyTo(destination[position..]);
                        position += Symbol.Length;
                        break;
                    case '-':
                        _info.NegativeSign.AsSpan().CopyTo(destination[position..]);
                        position += _info.NegativeSign.Length;
                        break;
                    default:
                        destination[position++] = c;
                        break;
                }
            }

            Debug.Assert(position == destination.Length, "output length does not match the computed length");
        }

        /// <summary>
        /// Writes the whole part: the given digits followed by the given number of zeros, with group separators if the style has them. Returns the number of
        /// characters written.
        /// </summary>
        private int WriteWhole(Span<char> destination, ReadOnlySpan<char> digits, int zeros)
        {
            int digitCount = digits.Length + zeros;
            Debug.Assert(digitCount == WholeDigitCount, "unexpected whole digit count");

            var groupSizes = _groupSizes;
            int separatorCount = groupSizes is null ? 0 : (int)CountGroupSeparators(digitCount, groupSizes);

            if (separatorCount is 0)
            {
                digits.CopyTo(destination);
                destination.Slice(digits.Length, zeros).Fill('0');
                return digitCount;
            }

            // Groups are written from the last digit backwards since their sizes are counted from there.

            string separator = GroupSeparator;
            int length = digitCount + (separatorCount * separator.Length);
            int position = length;
            int remaining = digitCount;
            int groupIndex = 0;
            int groupSize = groupSizes![0];

            while (true)
            {
                if (groupSize > 0 && groupIndex == groupSizes.Length - 1 && remaining - digits.Length >= 2 * groupSize)
                {
                    // The trailing zeros of a huge whole part repeat the same group of zeros and its separator over and over, so the block is written by
                    // doubling a single copy. Every group in the block must be followed by a separator, so it ends before the first digit.

                    int groups = Math.Min((remaining - digits.Length) / groupSize, (remaining - 1) / groupSize);
                    int unitLength = separator.Length + groupSize;
                    int blockLength = groups * unitLength;
                    var block = destination.Slice(position - blockLength, blockLength);

                    separator.AsSpan().CopyTo(block);
                    block.Slice(separator.Length, groupSize).Fill('0');

                    for (int filled = unitLength; filled < blockLength;)
                    {
                        int count = Math.Min(filled, blockLength - filled);
                        block[..count].CopyTo(block[filled..]);
                        filled += count;
                    }

                    position -= blockLength;
                    remaining -= groups * groupSize;
                }

                int take = groupSize > 0 ? Math.Min(groupSize, remaining) : remaining;
                position -= take;
                remaining -= take;

                // Digits at or after the end of the given digits are trailing zeros.
                var group = destination.Slice(position, take);
                int fromDigits = Math.Max(0, Math.Min(remaining + take, digits.Length) - remaining);

                if (fromDigits > 0)
                    digits.Slice(remaining, fromDigits).CopyTo(group);

                group[fromDigits..].Fill('0');

                if (remaining is 0)
                    break;

                position -= separator.Length;
                separator.AsSpan().CopyTo(destination[position..]);

                if (groupIndex < groupSizes.Length - 1)
                    groupSize = groupSizes[++groupIndex];
            }

            Debug.Assert(position is 0, "group separator count does not match the written groups");
            return length;
        }
    }
}
