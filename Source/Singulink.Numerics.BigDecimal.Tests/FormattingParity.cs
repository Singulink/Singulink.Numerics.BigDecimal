using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Helpers for comparing every formatting entry point (<see cref="BigDecimal.ToString(string?, IFormatProvider?)"/>, <see
/// cref="BigDecimal.TryFormat(Span{char}, out int, ReadOnlySpan{char}, IFormatProvider?)"/> and the UTF-8 <c>TryFormat</c> on .NET) with an expected string
/// that comes from an independent oracle such as <see cref="decimal"/> formatting.
/// </summary>
internal static class FormattingParity
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// Creates a value and the <see cref="decimal"/> with the same value from a mantissa and an exponent. Both are built from the parts (the decimal from its
    /// bits) so that neither depends on the conversions of the library, and the value is normalized first so that the "G" output of the decimal matches.
    /// </summary>
    public static (BigDecimal Value, decimal Decimal) Create(BigInteger mantissa, int exponent)
    {
        var (m, e) = Oracle.Normalize(mantissa, exponent);
        var coefficient = BigInteger.Abs(m) * Oracle.Pow10(Math.Max(0, e));

        if (coefficient > DecimalOracle.MaxCoefficient || -e > DecimalOracle.MaxScale)
            throw new ArgumentException($"{m}E{e} is not exactly representable as a decimal.");

        return (new BigDecimal(m, e), DecimalOracle.Create(coefficient, m.Sign < 0, Math.Max(0, -e)));
    }

    /// <summary>
    /// Checks that all the formatting entry points write the expected string: <c>ToString</c>, <c>TryFormat</c> into an oversized, an exactly sized, a one
    /// character too small and an empty destination, and on .NET the UTF-8 <c>TryFormat</c> with the same destination sizes counted in bytes.
    /// </summary>
    public static void Check(Oracle.Failures failures, BigDecimal value, string format, NumberFormatInfo info, string expected, string context)
    {
        string actual = value.ToString(format, info);
        failures.Check(actual == expected, () => $"{context}: '{format}' of {value.ToString("R", Invariant)}: expected '{Escape(expected)}', actual '{Escape(actual)}'");

        char[] chars = new char[expected.Length + 8];
        bool success = value.TryFormat(chars, out int written, format.AsSpan(), info);
        failures.Check(success && new string(chars, 0, written) == expected, () => $"{context}: oversized TryFormat '{format}' of {value.ToString("R", Invariant)}");

        chars = new char[expected.Length];
        success = value.TryFormat(chars, out written, format.AsSpan(), info);
        failures.Check(success && written == expected.Length && new string(chars) == expected, () => $"{context}: exact TryFormat '{format}' of {value.ToString("R", Invariant)}");

        success = value.TryFormat(new char[expected.Length - 1], out written, format.AsSpan(), info);
        failures.Check(!success && written is 0, () => $"{context}: one too small TryFormat '{format}' of {value.ToString("R", Invariant)}");

        success = value.TryFormat(Span<char>.Empty, out written, format.AsSpan(), info);
        failures.Check(!success && written is 0, () => $"{context}: empty TryFormat '{format}' of {value.ToString("R", Invariant)}");

#if NET
        IUtf8SpanFormattable utf8 = value;
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);

        byte[] bytes = new byte[expectedBytes.Length];
        success = utf8.TryFormat(bytes, out written, format.AsSpan(), info);
        failures.Check(success && written == expectedBytes.Length && bytes.AsSpan().SequenceEqual(expectedBytes), () => $"{context}: exact UTF-8 TryFormat '{format}' of {value.ToString("R", Invariant)}");

        success = utf8.TryFormat(new byte[expectedBytes.Length - 1], out written, format.AsSpan(), info);
        failures.Check(!success && written is 0, () => $"{context}: one too small UTF-8 TryFormat '{format}' of {value.ToString("R", Invariant)}");

        success = utf8.TryFormat(Span<byte>.Empty, out written, format.AsSpan(), info);
        failures.Check(!success && written is 0, () => $"{context}: empty UTF-8 TryFormat '{format}' of {value.ToString("R", Invariant)}");
#endif
    }

    /// <summary>
    /// Checks all the formatting entry points against <see cref="decimal"/> formatting of the same value (with the zero padding of its exponent removed, see
    /// <see cref="ToBigDecimalExponent"/>).
    /// </summary>
    public static void CheckAgainstDecimal(Oracle.Failures failures, BigInteger mantissa, int exponent, string format, NumberFormatInfo info, string context)
    {
        var (value, d) = Create(mantissa, exponent);
        Check(failures, value, format, info, FormatLikeBigDecimal(d, format, info), context);
    }

    /// <summary>
    /// Formats a value of a standard numeric type (<see cref="decimal"/>, <see cref="double"/>...) and converts the output to what <see cref="BigDecimal"/>
    /// writes for the same value, see <see cref="ToBigDecimalExponent"/>.
    /// </summary>
    public static string FormatLikeBigDecimal(IFormattable value, string format, NumberFormatInfo info)
    {
        return ToBigDecimalExponent(value.ToString(format, info), value, format, info);
    }

    /// <summary>
    /// Removes the zero padding of the scientific notation exponent from the output of a standard numeric type: the standard types write at least three
    /// exponent digits for "E" and at least two for "G", while <see cref="BigDecimal"/> writes a sign and only the digits the exponent needs. Output without
    /// an exponent is returned unchanged.
    /// </summary>
    /// <param name="output">The output of <paramref name="value"/> formatted with <paramref name="format"/> and <paramref name="info"/>.</param>
    /// <param name="value">The value that was formatted.</param>
    /// <param name="format">The format that was used.</param>
    /// <param name="info">The format info that was used.</param>
    /// <remarks>
    /// The exponent is not searched for in <paramref name="output"/>, since the signs, symbols and separators can contain digits and the letter E. Instead
    /// the value is formatted again with the invariant culture: whether scientific notation is used, the exponent character, the sign of the exponent and its
    /// padded digits don't depend on the format info, and the invariant output contains no other "E" or "e" (its signs are "+" and "-" and its NaN and
    /// infinity symbols have no "e"). The exponent is always the end of the output, so <paramref name="output"/> must end with the exponent character, the
    /// exponent sign of <paramref name="info"/> and the same padded digits, which is checked.
    /// </remarks>
    public static string ToBigDecimalExponent(string output, IFormattable value, string format, NumberFormatInfo info)
    {
        string invariant = value.ToString(format, Invariant);
        int index = invariant.LastIndexOfAny(['E', 'e']);

        if (index < 0)
            return output;

        char exponentChar = invariant[index];
        char invariantSign = invariant[index + 1];
        string paddedDigits = invariant.Substring(index + 2);

        if (invariantSign is not ('+' or '-') || paddedDigits.Length is 0 || paddedDigits.Any(c => c is < '0' or > '9'))
            throw new InvalidOperationException($"Unexpected exponent in the invariant output '{invariant}' of '{format}'.");

        string sign = invariantSign is '-' ? info.NegativeSign : info.PositiveSign;
        string paddedExponent = exponentChar + sign + paddedDigits;

        if (!output.EndsWith(paddedExponent, StringComparison.Ordinal))
            throw new InvalidOperationException($"The output '{Escape(output)}' of '{format}' does not end with the exponent '{Escape(paddedExponent)}'.");

        string digits = paddedDigits.TrimStart('0');

        if (digits.Length is 0)
            digits = "0";

        return output.Substring(0, output.Length - paddedExponent.Length) + exponentChar + sign + digits;
    }

    /// <summary>
    /// Writes the characters outside of printable ASCII as \u escapes so that failure messages show bidi marks and special spaces.
    /// </summary>
    public static string Escape(string s)
    {
        var builder = new StringBuilder(s.Length);

        foreach (char c in s)
        {
            if (c is >= ' ' and <= '~')
                builder.Append(c);
            else
                builder.Append("\\u").Append(((int)c).ToString("X4", Invariant));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Creates a copy of the format info with the given settings applied, or <see langword="null"/> if the runtime does not support one of them (the setters
    /// of the pattern properties throw <see cref="ArgumentOutOfRangeException"/> for indices the runtime does not have).
    /// </summary>
    public static NumberFormatInfo? TryCreate(NumberFormatInfo template, Action<NumberFormatInfo> configure)
    {
        var info = (NumberFormatInfo)template.Clone();

        try
        {
            configure(info);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }

        return info;
    }
}
