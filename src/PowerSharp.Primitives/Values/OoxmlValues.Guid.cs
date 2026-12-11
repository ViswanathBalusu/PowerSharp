// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const int GuidBodyLength = 36;

    private const int GuidBracedLength = 38;

    /// <summary>Parses an <c>ST_Guid</c> value, "{XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX}" (FR-CORE-281).</summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: the braced form of 8-4-4-4-12 hexadecimal digits in either case.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): the same digits without braces. The value is the one the braced form has.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0415): anything else, including a single brace, parentheses, digits without hyphens, a wrong group length and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<Guid> ParseGuid(ReadOnlySpan<char> s)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<Guid>.Invalid(ValueDiagnosticCodes.InvalidGuid);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Guid>.Empty();
        }

        bool braced = text.Length == GuidBracedLength;
        ReadOnlySpan<char> body;
        if (braced)
        {
            if (text[0] != '{' || text[GuidBracedLength - 1] != '}')
            {
                return ValueParseResult<Guid>.Invalid(ValueDiagnosticCodes.InvalidGuid);
            }

            body = text.Slice(1, GuidBodyLength);
        }
        else if (text.Length == GuidBodyLength)
        {
            body = text;
        }
        else
        {
            return ValueParseResult<Guid>.Invalid(ValueDiagnosticCodes.InvalidGuid);
        }

        if (!TryReadGuidBody(body, out Guid value))
        {
            return ValueParseResult<Guid>.Invalid(ValueDiagnosticCodes.InvalidGuid);
        }

        return braced
            ? ValueParseResult<Guid>.Ok(value)
            : new ValueParseResult<Guid>(value, ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
    }

    /// <summary>Writes an <c>ST_Guid</c> value in the form writers emit: uppercase digits in braces (FR-CORE-281).</summary>
    /// <param name="value">The GUID.</param>
    /// <param name="destination">The span that receives the 38 characters. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written: 38, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatGuid(Guid value, Span<char> destination, out int written)
    {
        if (destination.Length < GuidBracedLength)
        {
            written = 0;
            return false;
        }

        Span<byte> bytes = stackalloc byte[GuidBracedLength];
        WriteGuid(value, bytes);
        for (int i = 0; i < GuidBracedLength; i++)
        {
            destination[i] = (char)bytes[i];
        }

        written = GuidBracedLength;
        return true;
    }

    /// <summary>Writes an <c>ST_Guid</c> value in UTF-8 in the form writers emit: uppercase digits in braces (FR-CORE-281).</summary>
    /// <param name="value">The GUID.</param>
    /// <param name="destination">The span that receives the 38 bytes. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written: 38, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatGuid(Guid value, Span<byte> destination, out int written)
    {
        if (destination.Length < GuidBracedLength)
        {
            written = 0;
            return false;
        }

        WriteGuid(value, destination);
        written = GuidBracedLength;
        return true;
    }

    private static bool TryReadGuidBody(ReadOnlySpan<char> body, out Guid value)
    {
        value = default;
        for (int i = 0; i < GuidBodyLength; i++)
        {
            bool hyphen = i == 8 || i == 13 || i == 18 || i == 23;
            if (hyphen ? body[i] != '-' : !char.IsAsciiHexDigit(body[i]))
            {
                return false;
            }
        }

        uint a = ReadHexGroup(body.Slice(0, 8));
        ushort b = (ushort)ReadHexGroup(body.Slice(9, 4));
        ushort c = (ushort)ReadHexGroup(body.Slice(14, 4));
        uint d = ReadHexGroup(body.Slice(19, 4));
        uint e = ReadHexGroup(body.Slice(24, 4));
        uint f = ReadHexGroup(body.Slice(28, 8));
        value = new Guid(
            a,
            b,
            c,
            (byte)(d >> 8),
            (byte)d,
            (byte)(e >> 8),
            (byte)e,
            (byte)(f >> 24),
            (byte)(f >> 16),
            (byte)(f >> 8),
            (byte)f);
        return true;
    }

    private static uint ReadHexGroup(ReadOnlySpan<char> digits)
    {
        uint result = 0;
        for (int i = 0; i < digits.Length; i++)
        {
            char digit = digits[i];
            int nibble = digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
            result = (result << 4) | (uint)nibble;
        }

        return result;
    }

    private static void WriteGuid(Guid value, Span<byte> destination)
    {
        Span<byte> raw = stackalloc byte[16];
        value.TryWriteBytes(raw, bigEndian: true, out _);

        // With bigEndian the 16 bytes are in the order of the text form: Data1, Data2 and Data3 most significant
        // byte first, then the eight remaining bytes unchanged.
        int index = 0;
        destination[index++] = (byte)'{';
        for (int i = 0; i < 16; i++)
        {
            if (i == 4 || i == 6 || i == 8 || i == 10)
            {
                destination[index++] = (byte)'-';
            }

            destination[index++] = (byte)UpperHexDigits[raw[i] >> 4];
            destination[index++] = (byte)UpperHexDigits[raw[i] & 0xF];
        }

        destination[index] = (byte)'}';
    }
}
