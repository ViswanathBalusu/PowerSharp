// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class InvariantFormat
{
    /// <summary>
    /// The length of the longest text of a <see cref="double"/> for <see cref="DoubleField.XsdDouble"/> and
    /// <see cref="DoubleField.XsdFloat"/>: a sign, "0.", six zeros and 17 digits.
    /// </summary>
    internal const int MaxDoubleLength = 26;

    /// <summary>
    /// The length of the longest text of a <see cref="double"/> for <see cref="DoubleField.XsdDecimal"/>: a sign, "0.",
    /// 323 zeros and the digit of 5E-324.
    /// </summary>
    internal const int MaxDoubleFixedLength = 327;

    /// <summary>
    /// The smallest decimal exponent written in fixed notation: values from 1E-7 up use it (spec 04 section 6.12).
    /// </summary>
    internal const int MinFixedExponent = -7;

    /// <summary>
    /// The largest decimal exponent written in fixed notation: values below 1E21 use it (spec 04 section 6.12).
    /// </summary>
    internal const int MaxFixedExponent = 20;

    /// <summary>Formats a <see cref="double"/> as UTF-16 text in the form of spec 04 section 6.12 for the given field type.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="field">The schema type of the field that receives the text.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="field"/> is not a defined <see cref="DoubleField"/>.</exception>
    /// <remarks>
    /// <para>
    /// The digits are the shortest that parse back to the same value (FR-CORE-302), computed by PowerSharp's own
    /// implementation of the published Ryū algorithm, so the text does not depend on the runtime or the culture.
    /// When several shortest digit strings round-trip, the one closest to the value is written.
    /// </para>
    /// <para>
    /// For <see cref="DoubleField.XsdDouble"/> and <see cref="DoubleField.XsdFloat"/>, a value whose decimal exponent
    /// (the power of ten of its first digit) is from −7 to 20 is written in fixed notation without trailing zeros and
    /// without a trailing point ("0.0000001", "123.5", "100000000000000000000"); any other value is written as
    /// "d.dddEx" with no plus sign and no zero padding ("1.5E-8", "1E21", "5E-324"). NaN and the infinities are
    /// written as "NaN", "INF" and "-INF" (FR-CORE-304). <see cref="DoubleField.XsdFloat"/> first rounds the value
    /// to the nearest <see cref="float"/>, so a value beyond the <see cref="float"/> range is written as "INF" or
    /// "-INF".
    /// </para>
    /// <para>
    /// For <see cref="DoubleField.XsdDecimal"/>, the same digits are always written in fixed notation
    /// (FR-CORE-303), up to 327 characters for 5E-324. NaN and the infinities have no <c>xsd:decimal</c> form and
    /// are written as "0", the default value; a writer for which that is not the field's default tests the value
    /// with <see cref="double.IsFinite(double)"/> first, and the writer reports PS0421 (FR-CORE-304).
    /// </para>
    /// <para>Zero and negative zero are written as "0" for every field type.</para>
    /// </remarks>
    public static bool TryFormat(double value, DoubleField field, Span<char> destination, out int written)
    {
        ValidateDoubleField(field);
        Span<byte> text = field == DoubleField.XsdDecimal ? stackalloc byte[MaxDoubleFixedLength] : stackalloc byte[MaxDoubleLength];
        int length = FormatDouble(value, field, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a <see cref="double"/> as UTF-8 text in the form of spec 04 section 6.12 for the given field type.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="field">The schema type of the field that receives the text.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="field"/> is not a defined <see cref="DoubleField"/>.</exception>
    /// <remarks>See <see cref="TryFormat(double, DoubleField, Span{char}, out int)"/> for the form of the text.</remarks>
    public static bool TryFormat(double value, DoubleField field, Span<byte> destination, out int written)
    {
        ValidateDoubleField(field);
        Span<byte> text = field == DoubleField.XsdDecimal ? stackalloc byte[MaxDoubleFixedLength] : stackalloc byte[MaxDoubleLength];
        int length = FormatDouble(value, field, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Writes the ASCII text of <paramref name="value"/> for <paramref name="field"/> to the start of <paramref name="buffer"/>.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="field">A defined field type.</param>
    /// <param name="buffer">
    /// A buffer of at least <see cref="MaxDoubleFixedLength"/> bytes for <see cref="DoubleField.XsdDecimal"/> and
    /// <see cref="MaxDoubleLength"/> bytes otherwise.
    /// </param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatDouble(double value, DoubleField field, Span<byte> buffer)
    {
        if (field == DoubleField.XsdFloat)
        {
            // Round to the nearest float first: the text must round-trip to the float that the field holds.
            float single = (float)value;
            if (!float.IsFinite(single))
            {
                return WriteNonFinite(float.IsNaN(single), single < 0, buffer);
            }

            if (single == 0)
            {
                buffer[0] = (byte)'0';
                return 1;
            }

            ulong singleDigits = ShortestDigits.FromSingle(single, out int singleExponent);
            return WriteDigitsWithLayout(singleDigits, singleExponent, single < 0, allowExponent: true, buffer);
        }

        if (!double.IsFinite(value))
        {
            if (field == DoubleField.XsdDecimal)
            {
                // xsd:decimal has no NaN or infinity: the default value is written (FR-CORE-304).
                buffer[0] = (byte)'0';
                return 1;
            }

            return WriteNonFinite(double.IsNaN(value), value < 0, buffer);
        }

        if (value == 0)
        {
            // Zero and negative zero (spec 04 section 6.12, step 2).
            buffer[0] = (byte)'0';
            return 1;
        }

        ulong digits = ShortestDigits.FromDouble(value, out int exponent);
        return WriteDigitsWithLayout(digits, exponent, value < 0, allowExponent: field == DoubleField.XsdDouble, buffer);
    }

    /// <summary>Writes "NaN", "INF" or "-INF".</summary>
    /// <param name="isNaN">Whether the value is NaN; the sign of a NaN is not written.</param>
    /// <param name="negative">Whether the value is negative infinity.</param>
    /// <param name="buffer">A buffer of at least four bytes.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteNonFinite(bool isNaN, bool negative, Span<byte> buffer)
    {
        if (isNaN)
        {
            "NaN"u8.CopyTo(buffer);
            return 3;
        }

        if (negative)
        {
            "-INF"u8.CopyTo(buffer);
            return 4;
        }

        "INF"u8.CopyTo(buffer);
        return 3;
    }

    /// <summary>
    /// Lays out the digits d (without trailing zeros) of the value d × 10^<paramref name="exponent"/> by the rules of
    /// spec 04 section 6.12, steps 4 and 5.
    /// </summary>
    /// <param name="digits">The significant digits as an integer, not ending in zero.</param>
    /// <param name="exponent">The power of ten of the last digit.</param>
    /// <param name="negative">Whether to write a minus sign.</param>
    /// <param name="allowExponent">Whether exponent notation may be used outside the fixed range.</param>
    /// <param name="buffer">The buffer, large enough for the text.</param>
    /// <returns>The number of bytes written.</returns>
    private static int WriteDigitsWithLayout(ulong digits, int exponent, bool negative, bool allowExponent, Span<byte> buffer)
    {
        int digitCount = CountDigits(digits);

        // The value is 0.d1…dn × 10^pointExponent: the decimal point sits pointExponent digits after the start.
        int pointExponent = exponent + digitCount;
        int position = 0;
        if (negative)
        {
            buffer[position++] = (byte)'-';
        }

        // The decimal exponent of the first digit is pointExponent − 1.
        int decimalExponent = pointExponent - 1;
        if (allowExponent && (decimalExponent < MinFixedExponent || decimalExponent > MaxFixedExponent))
        {
            // "d1.d2…dnEx" with x = pointExponent − 1, no plus sign and no zero padding.
            if (digitCount == 1)
            {
                buffer[position++] = (byte)('0' + (int)digits);
            }
            else
            {
                WriteDigits(digits, buffer.Slice(position + 1, digitCount));
                buffer[position] = buffer[position + 1];
                buffer[position + 1] = (byte)'.';
                position += digitCount + 1;
            }

            buffer[position++] = (byte)'E';
            uint magnitude = (uint)decimalExponent;
            if (decimalExponent < 0)
            {
                buffer[position++] = (byte)'-';
                magnitude = (uint)-decimalExponent;
            }

            int exponentDigits = CountDigits(magnitude);
            WriteDigits(magnitude, buffer.Slice(position, exponentDigits));
            return position + exponentDigits;
        }

        if (pointExponent <= 0)
        {
            // "0.00…0d1…dn".
            buffer[position++] = (byte)'0';
            buffer[position++] = (byte)'.';
            int zeros = -pointExponent;
            buffer.Slice(position, zeros).Fill((byte)'0');
            position += zeros;
            WriteDigits(digits, buffer.Slice(position, digitCount));
            return position + digitCount;
        }

        WriteDigits(digits, buffer.Slice(position, digitCount));
        if (pointExponent < digitCount)
        {
            // "d1…dk.dk+1…dn": move the fraction digits one place right to make room for the point.
            Span<byte> fraction = buffer.Slice(position + pointExponent, digitCount - pointExponent);
            fraction.CopyTo(buffer.Slice(position + pointExponent + 1));
            buffer[position + pointExponent] = (byte)'.';
            return position + digitCount + 1;
        }

        // "d1…dn00…0": an integer.
        int trailingZeros = pointExponent - digitCount;
        buffer.Slice(position + digitCount, trailingZeros).Fill((byte)'0');
        return position + pointExponent;
    }

    /// <summary>Throws when <paramref name="field"/> is not a defined <see cref="DoubleField"/>.</summary>
    /// <param name="field">The field type to check.</param>
    private static void ValidateDoubleField(DoubleField field)
    {
        if ((uint)field > (uint)DoubleField.XsdDecimal)
        {
            throw new ArgumentOutOfRangeException(nameof(field), field, "The field type is not a defined DoubleField value.");
        }
    }
}
