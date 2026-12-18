// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Web.Html;

/// <summary>
/// The escaping of every context in which a web exporter writes text that comes from a document (spec 30 section 6.4, FR-WEB-004): HTML text,
/// double-quoted attribute values, URL attribute values, CSS strings and identifiers, and JSON inside <c>&lt;script type="application/json"&gt;</c>.
/// Nothing that comes from a document is written to a page except through one of these methods.
/// </summary>
/// <remarks>
/// <para>
/// <b>Text and attribute values.</b> <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> are written as <c>&amp;amp;</c>, <c>&amp;lt;</c> and <c>&amp;gt;</c>; in an
/// attribute value <c>"</c> is written as <c>&amp;quot;</c> too (attributes are always double-quoted, so <c>'</c> stays as it is). A carriage
/// return, alone or before a line feed, becomes a line feed, which is what an HTML parser makes of it, so the output reads back the same on every
/// platform. A character that HTML does not allow in a document is replaced by U+FFFD, the replacement character: the controls other than
/// tab and line feed (including NUL and the C1 controls U+0080 to U+009F), the noncharacters (U+FDD0 to U+FDEF, U+FFFE, U+FFFF and the same two of each
/// plane) and a surrogate that has no partner. Nothing is reported for a replacement; the character cannot be represented, and the text around it
/// is unchanged.
/// </para>
/// <para>
/// <b>URLs.</b> <see cref="AppendUrl"/> percent-encodes every character outside the URI character set of RFC 3986 (unreserved, reserved and the
/// <c>%</c> of a valid escape), so space, controls, <c>"</c>, <c>&lt;</c>, <c>&gt;</c>, backslash, backtick, braces, <c>|</c>, <c>^</c> and every
/// non-ASCII character leave as <c>%XX</c> (non-ASCII as UTF-8, RFC 3987 section 3.1), and then escapes <c>&amp;</c> for the attribute. A <c>%</c>
/// that does not start a valid escape becomes <c>%25</c>. This is the encoding step only: <b>it does not decide whether a scheme is allowed</b>
/// (FR-WEB-005); the URL policy does that first, and a URL that it refused never reaches this class. The encoding does defeat the tricks that hide
/// a scheme from a filter: a tab, a line feed or a control inside the scheme, or white space before it, which browsers ignore, become percent
/// escapes, so the browser reads a relative reference where a filter that looked at the raw text saw <c>java<i>tab</i>script:</c>.
/// </para>
/// <para>
/// <b>CSS.</b> A string or an identifier is escaped as <c>\</c>, the code point in lowercase hexadecimal and one space (CSS Syntax 3 section 4.3.7)
/// for every character that is not an ASCII letter or digit, <c>-</c>, <c>_</c> or a non-ASCII letter or digit, so the result holds no
/// quote, backslash, parenthesis, semicolon, brace, angle bracket or line break that the text could use to leave its string or declaration. An
/// identifier that starts with a digit, or with <c>-</c> and a digit, or is just <c>-</c>, is escaped at that position too.
/// </para>
/// <para>
/// <b>JSON.</b> <see cref="AppendJsonString"/> writes a string as RFC 8259 JSON with <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 as
/// <c>\u</c> escapes, so the text can neither close the script element (<c>&lt;/script</c>), open a comment (<c>&lt;!--</c>) nor end a line in
/// the script data. The other controls, DEL, the C1 controls, the noncharacters and a surrogate that has no partner are <c>\u</c> escapes as
/// well (the last as <c>\ufffd</c>), so the output is plain ASCII wherever it matters and every code point survives. <see cref="HardenJson"/>
/// does the same to a JSON text that was produced elsewhere: in valid JSON the five characters occur only inside string literals, where their
/// <c>\u</c> escape means the same, so the result parses to the same value and cannot contain <c>&lt;</c> at all.
/// </para>
/// <para>All methods are culture-invariant, deterministic and allocate only for their result. A <see langword="null"/> text is the empty text.</para>
/// </remarks>
internal static class HtmlEscaper
{
    private const char Replacement = '\uFFFD';

    private const string HexDigits = "0123456789abcdef";

    private const string UpperHexDigits = "0123456789ABCDEF";

    // ------------------------------------------------------------------ HTML text and attribute values

    /// <summary>Escapes a text for HTML text content.</summary>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The escaped text.</returns>
    public static string EscapeText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length + 16);
        AppendText(sb, text);
        return sb.ToString();
    }

    /// <summary>Escapes a text for a double-quoted attribute value.</summary>
    /// <param name="value">The value, or <see langword="null"/> for none.</param>
    /// <returns>The escaped value, without the quotes.</returns>
    public static string EscapeAttribute(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(value.Length + 16);
        AppendAttribute(sb, value);
        return sb.ToString();
    }

    /// <summary>Appends a text, escaped for HTML text content.</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="text">The text.</param>
    public static void AppendText(StringBuilder builder, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(builder);
        AppendMarkup(builder, text, attribute: false);
    }

    /// <summary>Appends a value, escaped for a double-quoted attribute.</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="value">The value.</param>
    public static void AppendAttribute(StringBuilder builder, ReadOnlySpan<char> value)
    {
        ArgumentNullException.ThrowIfNull(builder);
        AppendMarkup(builder, value, attribute: true);
    }

    private static void AppendMarkup(StringBuilder builder, ReadOnlySpan<char> text, bool attribute)
    {
        int run = 0;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            string? replacement = null;
            int length = 1;
            if (c < 0x80)
            {
                switch (c)
                {
                    case '&':
                        replacement = "&amp;";
                        break;
                    case '<':
                        replacement = "&lt;";
                        break;
                    case '>':
                        replacement = "&gt;";
                        break;
                    case '"' when attribute:
                        replacement = "&quot;";
                        break;
                    case '\r':
                        replacement = "\n";
                        if (i + 1 < text.Length && text[i + 1] == '\n')
                        {
                            length = 2;
                        }

                        break;
                    default:
                        if ((c < 0x20 && c != '\t' && c != '\n') || c == 0x7F)
                        {
                            replacement = "\uFFFD";
                        }

                        break;
                }
            }
            else if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    length = 2;
                    if (IsNonCharacter(char.ConvertToUtf32(c, text[i + 1])))
                    {
                        replacement = "\uFFFD";
                    }
                }
                else
                {
                    replacement = "\uFFFD";
                }
            }
            else if (c < 0xA0 || IsNonCharacter(c))
            {
                replacement = "\uFFFD";
            }

            if (replacement is null)
            {
                i += length;
                continue;
            }

            builder.Append(text[run..i]).Append(replacement);
            i += length;
            run = i;
        }

        builder.Append(text[run..]);
    }

    // ------------------------------------------------------------------ URLs

    /// <summary>
    /// Percent-encodes a URL and escapes it for a double-quoted attribute. The scheme must have been checked by the URL policy before (see the
    /// remarks of the class).
    /// </summary>
    /// <param name="url">The URL, or <see langword="null"/> for none.</param>
    /// <returns>The encoded and escaped URL, without the quotes.</returns>
    public static string EscapeUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(url.Length + 16);
        AppendUrl(sb, url);
        return sb.ToString();
    }

    /// <summary>Percent-encodes a path segment: everything except the unreserved characters of RFC 3986 (<c>A-Z a-z 0-9 - . _ ~</c>) becomes <c>%XX</c>, including <c>/</c> and <c>%</c>.</summary>
    /// <param name="segment">The segment text.</param>
    /// <returns>The encoded segment; it holds only unreserved characters and escapes.</returns>
    public static string EncodePathSegment(string? segment)
    {
        if (string.IsNullOrEmpty(segment))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(segment.Length + 8);
        ReadOnlySpan<char> text = segment;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x80)
            {
                if (IsUnreserved(c))
                {
                    sb.Append(c);
                }
                else
                {
                    AppendPercentByte(sb, (byte)c);
                }
            }
            else
            {
                AppendPercentRune(sb, text, ref i);
            }
        }

        return sb.ToString();
    }

    /// <summary>Appends a URL, percent-encoded and escaped for a double-quoted attribute.</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="url">The URL.</param>
    public static void AppendUrl(StringBuilder builder, ReadOnlySpan<char> url)
    {
        ArgumentNullException.ThrowIfNull(builder);
        for (int i = 0; i < url.Length; i++)
        {
            char c = url[i];
            if (c >= 0x80)
            {
                AppendPercentRune(builder, url, ref i);
            }
            else if (c == '%')
            {
                // A valid escape stays; any other percent sign is data and is itself escaped.
                bool valid = i + 2 < url.Length && char.IsAsciiHexDigit(url[i + 1]) && char.IsAsciiHexDigit(url[i + 2]);
                builder.Append(valid ? "%" : "%25");
            }
            else if (c == '&')
            {
                builder.Append("&amp;");
            }
            else if (IsUnreserved(c) || IsReserved(c))
            {
                builder.Append(c);
            }
            else
            {
                AppendPercentByte(builder, (byte)c);
            }
        }
    }

    private static bool IsUnreserved(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
    }

    private static bool IsReserved(char c)
    {
        return c is ':' or '/' or '?' or '#' or '[' or ']' or '@' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    }

    private static void AppendPercentByte(StringBuilder builder, byte value)
    {
        builder.Append('%').Append(UpperHexDigits[value >> 4]).Append(UpperHexDigits[value & 0xF]);
    }

    // Appends the UTF-8 bytes of the scalar value at text[index] as escapes, and moves the index to the last unit that it used. A surrogate
    // without a partner and a noncharacter become U+FFFD.
    private static void AppendPercentRune(StringBuilder builder, ReadOnlySpan<char> text, ref int index)
    {
        char c = text[index];
        int scalar;
        if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            scalar = char.ConvertToUtf32(c, text[index + 1]);
            index++;
        }
        else if (char.IsSurrogate(c))
        {
            scalar = Replacement;
        }
        else
        {
            scalar = c;
        }

        if (IsNonCharacter(scalar))
        {
            scalar = Replacement;
        }

        Span<byte> bytes = stackalloc byte[4];
        int count = new Rune(scalar).EncodeToUtf8(bytes);
        for (int k = 0; k < count; k++)
        {
            AppendPercentByte(builder, bytes[k]);
        }
    }

    // ------------------------------------------------------------------ CSS

    /// <summary>Escapes a text for use inside a quoted CSS string (the quotes are not added).</summary>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The escaped text.</returns>
    public static string EscapeCssString(string? text)
    {
        var sb = new StringBuilder();
        AppendCss(sb, text, identifier: false);
        return sb.ToString();
    }

    /// <summary>Escapes a text as a quoted CSS string, <c>"..."</c>.</summary>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The string with its double quotes.</returns>
    public static string CssString(string? text)
    {
        var sb = new StringBuilder("\"");
        AppendCss(sb, text, identifier: false);
        return sb.Append('"').ToString();
    }

    /// <summary>Escapes a text as a CSS identifier.</summary>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The escaped identifier.</returns>
    public static string EscapeCssIdentifier(string? text)
    {
        var sb = new StringBuilder();
        AppendCss(sb, text, identifier: true);
        return sb.ToString();
    }

    /// <summary>Appends a text escaped for a CSS string or identifier.</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <param name="identifier"><see langword="true"/> for an identifier (which must not start with a digit), <see langword="false"/> for the inside of a string.</param>
    public static void AppendCss(StringBuilder builder, string? text, bool identifier)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        ReadOnlySpan<char> span = text;
        int position = 0;
        char first = span[0];
        for (int i = 0; i < span.Length; i++, position++)
        {
            char c = span[i];
            if (char.IsAsciiLetter(c) || c is '_')
            {
                builder.Append(c);
            }
            else if (char.IsAsciiDigit(c))
            {
                // An identifier must not start with a digit, nor with '-' and a digit.
                if (identifier && (position == 0 || (position == 1 && first == '-')))
                {
                    AppendCssEscape(builder, c);
                }
                else
                {
                    builder.Append(c);
                }
            }
            else if (c == '-')
            {
                // A lone '-' is not an identifier.
                if (identifier && span.Length == 1)
                {
                    builder.Append("\\-");
                }
                else
                {
                    builder.Append(c);
                }
            }
            else if (c < 0x80)
            {
                AppendCssEscape(builder, c);
            }
            else
            {
                int scalar;
                if (char.IsHighSurrogate(c) && i + 1 < span.Length && char.IsLowSurrogate(span[i + 1]))
                {
                    scalar = char.ConvertToUtf32(c, span[i + 1]);
                    i++;
                }
                else
                {
                    scalar = char.IsSurrogate(c) ? Replacement : c;
                }

                if (!IsNonCharacter(scalar) && Rune.IsLetterOrDigit(new Rune(scalar)))
                {
                    builder.Append(char.ConvertFromUtf32(scalar));
                }
                else
                {
                    AppendCssEscape(builder, IsNonCharacter(scalar) ? Replacement : scalar);
                }
            }
        }
    }

    private static void AppendCssEscape(StringBuilder builder, int codePoint)
    {
        // NUL is not a code point that CSS keeps; it reads as U+FFFD.
        int value = codePoint == 0 ? Replacement : codePoint;
        builder.Append('\\').Append(value.ToString("x", CultureInfo.InvariantCulture)).Append(' ');
    }

    // ------------------------------------------------------------------ JSON in a script element

    /// <summary>Writes a string as a JSON string literal that is safe inside a script element, with its double quotes.</summary>
    /// <param name="text">The text, or <see langword="null"/> for the empty string.</param>
    /// <returns>The JSON string literal.</returns>
    public static string JsonString(string? text)
    {
        var sb = new StringBuilder((text?.Length ?? 0) + 2);
        AppendJsonString(sb, text);
        return sb.ToString();
    }

    /// <summary>Appends a string as a JSON string literal that is safe inside a script element, with its double quotes.</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="text">The text, or <see langword="null"/> for the empty string.</param>
    public static void AppendJsonString(StringBuilder builder, string? text)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append('"');
        ReadOnlySpan<char> span = text;
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (c < 0x20 || c == '<' || c == '>' || c == '&' || (c >= 0x7F && c < 0xA0) || c is '\u2028' or '\u2029' || IsNonCharacter(c))
                    {
                        AppendUnicodeEscape(builder, c);
                    }
                    else if (char.IsSurrogate(c))
                    {
                        if (char.IsHighSurrogate(c) && i + 1 < span.Length && char.IsLowSurrogate(span[i + 1]))
                        {
                            if (IsNonCharacter(char.ConvertToUtf32(c, span[i + 1])))
                            {
                                // Escaped as the pair, so the value is kept and the document holds no noncharacter.
                                AppendUnicodeEscape(builder, c);
                                AppendUnicodeEscape(builder, span[i + 1]);
                            }
                            else
                            {
                                builder.Append(c).Append(span[i + 1]);
                            }

                            i++;
                        }
                        else
                        {
                            AppendUnicodeEscape(builder, Replacement);
                        }
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
    }

    /// <summary>
    /// Makes a JSON text safe inside a script element: <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 become <c>\u</c> escapes. The text
    /// must be valid JSON; in valid JSON those characters occur only inside string literals, where the escape means the same.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The JSON text without any of the five characters.</returns>
    public static string HardenJson(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(json.Length + 16);
        int run = 0;
        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];
            if (c is '<' or '>' or '&' or '\u2028' or '\u2029')
            {
                sb.Append(json, run, i - run);
                AppendUnicodeEscape(sb, c);
                run = i + 1;
            }
        }

        return run == 0 ? json : sb.Append(json, run, json.Length - run).ToString();
    }

    /// <summary>The UTF-8 form of <see cref="HardenJson"/>: the bytes of <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 become the six bytes of their <c>\u</c> escape.</summary>
    /// <param name="utf8Json">The UTF-8 JSON text.</param>
    /// <returns>A new array without any of the five characters.</returns>
    public static byte[] HardenJsonUtf8(ReadOnlySpan<byte> utf8Json)
    {
        var result = new System.IO.MemoryStream(utf8Json.Length + 16);
        int run = 0;
        for (int i = 0; i < utf8Json.Length; i++)
        {
            byte b = utf8Json[i];
            string? escape = null;
            int length = 1;
            if (b == (byte)'<')
            {
                escape = "\\u003c";
            }
            else if (b == (byte)'>')
            {
                escape = "\\u003e";
            }
            else if (b == (byte)'&')
            {
                escape = "\\u0026";
            }
            else if (b == 0xE2 && i + 2 < utf8Json.Length && utf8Json[i + 1] == 0x80 && utf8Json[i + 2] is 0xA8 or 0xA9)
            {
                escape = utf8Json[i + 2] == 0xA8 ? "\\u2028" : "\\u2029";
                length = 3;
            }

            if (escape is null)
            {
                continue;
            }

            result.Write(utf8Json[run..i]);
            foreach (char e in escape)
            {
                result.WriteByte((byte)e);
            }

            i += length - 1;
            run = i + 1;
        }

        result.Write(utf8Json[run..]);
        return result.ToArray();
    }

    private static void AppendUnicodeEscape(StringBuilder builder, char c)
    {
        builder.Append("\\u")
            .Append(HexDigits[(c >> 12) & 0xF])
            .Append(HexDigits[(c >> 8) & 0xF])
            .Append(HexDigits[(c >> 4) & 0xF])
            .Append(HexDigits[c & 0xF]);
    }

    private static bool IsNonCharacter(int scalar)
    {
        return (scalar >= 0xFDD0 && scalar <= 0xFDEF) || (scalar & 0xFFFE) == 0xFFFE;
    }
}
