// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const string UpperHexDigits = "0123456789ABCDEF";

    /// <summary>Parses an <c>ST_HexColorRGB</c> value, an <c>xsd:hexBinary</c> of three bytes (FR-CORE-280).</summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored; whitespace inside makes the text invalid.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: exactly six ASCII hexadecimal digits in either case, for example "4472C4" or "4472c4". There is no leading '#'.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0417): anything else, including "4472C" (five digits), "#4472C4", "4472C4FF", "FFF" and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace (FR-CORE-240).</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<Rgb24> ParseHexColorRgb(ReadOnlySpan<char> s)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<Rgb24>.Invalid(ValueDiagnosticCodes.InvalidHexColor);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Rgb24>.Empty();
        }

        if (Rgb24.TryParseHex(text, out Rgb24 value))
        {
            return ValueParseResult<Rgb24>.Ok(value);
        }

        return ValueParseResult<Rgb24>.Invalid(ValueDiagnosticCodes.InvalidHexColor);
    }

    /// <summary>Writes an <c>ST_HexColorRGB</c> value as six uppercase hexadecimal digits, the form writers emit (FR-CORE-280).</summary>
    /// <param name="value">The color.</param>
    /// <param name="destination">The span that receives the six characters. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written: 6, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the digits.</returns>
    public static bool TryFormatHexColorRgb(Rgb24 value, Span<char> destination, out int written)
    {
        if (destination.Length < 6)
        {
            written = 0;
            return false;
        }

        destination[0] = UpperHexDigits[value.R >> 4];
        destination[1] = UpperHexDigits[value.R & 0xF];
        destination[2] = UpperHexDigits[value.G >> 4];
        destination[3] = UpperHexDigits[value.G & 0xF];
        destination[4] = UpperHexDigits[value.B >> 4];
        destination[5] = UpperHexDigits[value.B & 0xF];
        written = 6;
        return true;
    }

    /// <summary>Writes an <c>ST_HexColorRGB</c> value as six uppercase hexadecimal digits in UTF-8 (FR-CORE-280).</summary>
    /// <param name="value">The color.</param>
    /// <param name="destination">The span that receives the six bytes. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written: 6, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the digits.</returns>
    public static bool TryFormatHexColorRgb(Rgb24 value, Span<byte> destination, out int written)
    {
        if (destination.Length < 6)
        {
            written = 0;
            return false;
        }

        destination[0] = (byte)UpperHexDigits[value.R >> 4];
        destination[1] = (byte)UpperHexDigits[value.R & 0xF];
        destination[2] = (byte)UpperHexDigits[value.G >> 4];
        destination[3] = (byte)UpperHexDigits[value.G & 0xF];
        destination[4] = (byte)UpperHexDigits[value.B >> 4];
        destination[5] = (byte)UpperHexDigits[value.B & 0xF];
        written = 6;
        return true;
    }
}
