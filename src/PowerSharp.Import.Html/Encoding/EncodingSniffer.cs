// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using TextEncoding = System.Text.Encoding;

namespace PowerSharp.Import.Html;

/// <summary>Where the encoding of an HTML byte stream came from.</summary>
internal enum EncodingSource
{
    /// <summary>A byte order mark at the start of the stream (UTF-8, UTF-16LE or UTF-16BE); the BOM is skipped when decoding.</summary>
    Bom = 0,

    /// <summary>The prescan of the first 1,024 bytes found a <c>meta</c> element that declares the encoding, or an XML declaration that does.</summary>
    Prescan = 1,

    /// <summary>The fallback encoding of the import options (UTF-8 when none is set), because neither a BOM nor the prescan chose an encoding.</summary>
    Fallback = 2,
}

/// <summary>The encoding that the sniffing algorithm chose for a byte stream.</summary>
/// <param name="Kind">The encoding. <c>x-user-defined</c> is reported as <c>windows-1252</c>, which is what HTML 13.2.3.4 substitutes for it.</param>
/// <param name="Source">Where the choice came from.</param>
/// <param name="BomLength">The number of leading bytes that are a byte order mark and are not part of the text: 3, 2, or 0.</param>
/// <param name="Decoder">The decoder, or <see langword="null"/> for <see cref="WhatwgEncoding.Replacement"/>, whose output is one U+FFFD for any non-empty input.</param>
internal readonly record struct EncodingChoice(WhatwgEncoding Kind, EncodingSource Source, int BomLength, TextEncoding? Decoder);

/// <summary>The text of a decoded HTML byte stream and how its encoding was chosen.</summary>
/// <param name="Text">The decoded text: invalid sequences are U+FFFD and U+0000 characters are removed.</param>
/// <param name="Kind">The encoding that decoded it.</param>
/// <param name="Source">Where the choice of the encoding came from.</param>
internal readonly record struct HtmlDecodeResult(string Text, WhatwgEncoding Kind, EncodingSource Source);

/// <summary>
/// Chooses the character encoding of HTML bytes and decodes them (spec 31 FR-IMP-340, FR-IMP-341): the encoding sniffing algorithm of WHATWG HTML 13.2.3.2
/// with its prescan, the "extracting a character encoding from a meta element" algorithm, and the "decode" algorithm of the Encoding Standard.
/// </summary>
/// <remarks>
/// <para>
/// The order is a byte order mark (certain), then the prescan of the first 1,024 bytes for <c>&lt;meta charset&gt;</c> or
/// <c>&lt;meta http-equiv="Content-Type" content="...charset=..."&gt;</c> and, when the prescan runs out of bytes, for the <c>encoding</c> pseudo-attribute of
/// an XML declaration, then the fallback encoding. A label that the table of the Encoding Standard does not know, and an encoding that .NET has no decoder for,
/// are skipped by the prescan and fall through to the fallback encoding with <c>PS3133</c>; so does an unknown label of the fallback option itself, which
/// then reads UTF-8. The labels <c>utf-16</c>, <c>utf-16le</c> and <c>utf-16be</c> in a <c>meta</c> element or an XML declaration select UTF-8, as the
/// standard says, because a document that is declared in ASCII-compatible bytes cannot be UTF-16; the same labels as the fallback option do decode UTF-16.
/// The encodings of the <c>replacement</c> labels decode any non-empty input to a single U+FFFD, as the standard says.
/// </para>
/// <para>
/// The decoded text has no U+0000: the characters are removed after decoding (FR-IMP-341), and the limit <c>MaxInputChars</c> is checked against the number of
/// characters before they are removed and before the text is allocated. The methods are pure functions of their input and do not depend on the culture.
/// </para>
/// </remarks>
internal static class EncodingSniffer
{
    /// <summary>The number of bytes that the prescan reads (HTML 13.2.3.2 recommends the first 1,024).</summary>
    internal const int PrescanLength = 1024;

    private const byte Tab = 0x09;
    private const byte LineFeed = 0x0A;
    private const byte FormFeed = 0x0C;
    private const byte CarriageReturn = 0x0D;
    private const byte Space = 0x20;
    private const byte Slash = 0x2F;
    private const byte LessThan = 0x3C;
    private const byte EqualsSign = 0x3D;
    private const byte Greater = 0x3E;
    private const int CharsetWordLength = 7;

    private static ReadOnlySpan<byte> Utf16LeXmlStart => [0x3C, 0x00, 0x3F, 0x00, 0x78, 0x00];

    private static ReadOnlySpan<byte> Utf16BeXmlStart => [0x00, 0x3C, 0x00, 0x3F, 0x00, 0x78];

    /// <summary>Chooses the encoding of a byte stream.</summary>
    /// <param name="bytes">The bytes of the document, or at least the first 1,024 of them.</param>
    /// <param name="fallbackLabel">The <c>FallbackEncoding</c> option: a WHATWG label, or <see langword="null"/> for UTF-8.</param>
    /// <param name="diagnostics">Receives <c>PS3133</c> when a label is unknown or its encoding cannot be decoded and the fallback is used; may be <see langword="null"/>.</param>
    /// <returns>The choice, with a decoder that replaces invalid input with U+FFFD.</returns>
    internal static EncodingChoice Sniff(ReadOnlySpan<byte> bytes, string? fallbackLabel, ImportDiagnosticAggregator? diagnostics = null)
    {
        if (TryReadBom(bytes, out WhatwgEncoding bom, out int bomLength) && TryUse(bom, EncodingSource.Bom, bomLength, out EncodingChoice bomChoice))
        {
            return bomChoice;
        }

        bool prescanFailed = false;
        if (TryPrescan(bytes, out WhatwgEncoding declared, out bool sawUnknown))
        {
            if (TryUse(declared, EncodingSource.Prescan, 0, out EncodingChoice declaredChoice))
            {
                return declaredChoice;
            }

            prescanFailed = true;
        }

        if (prescanFailed || sawUnknown)
        {
            diagnostics?.Report(DiagnosticDescriptors.HtmlEncodingFallback);
        }

        if (fallbackLabel is not null)
        {
            if (EncodingLabels.TryGetEncoding(fallbackLabel, out WhatwgEncoding fallback) && TryUse(fallback, EncodingSource.Fallback, 0, out EncodingChoice fallbackChoice))
            {
                return fallbackChoice;
            }

            diagnostics?.Report(DiagnosticDescriptors.HtmlEncodingFallback);
        }

        TryUse(WhatwgEncoding.Utf8, EncodingSource.Fallback, 0, out EncodingChoice utf8);
        return utf8;
    }

    /// <summary>Chooses the encoding of a byte stream and decodes it: the "decode" algorithm of the Encoding Standard with the removal of U+0000.</summary>
    /// <param name="bytes">The bytes of the document.</param>
    /// <param name="fallbackLabel">The <c>FallbackEncoding</c> option: a WHATWG label, or <see langword="null"/> for UTF-8.</param>
    /// <param name="limits">The limits of the import; <c>MaxInputChars</c> bounds the decoded text.</param>
    /// <param name="guard">The guard that checks the limit and the cancellation signals.</param>
    /// <param name="diagnostics">Receives <c>PS3133</c> when the fallback encoding replaces an unusable one; may be <see langword="null"/>.</param>
    /// <returns>The text and the encoding that decoded it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The decoded text has more characters than <c>MaxInputChars</c>; nothing was allocated for it.</exception>
    internal static HtmlDecodeResult Decode(ReadOnlySpan<byte> bytes, string? fallbackLabel, HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        EncodingChoice choice = Sniff(bytes, fallbackLabel, diagnostics);
        ReadOnlySpan<byte> body = bytes[choice.BomLength..];
        if (choice.Decoder is not { } decoder)
        {
            guard.ThrowIfCancellationRequested();
            return new HtmlDecodeResult(body.IsEmpty ? string.Empty : "\uFFFD", choice.Kind, choice.Source);
        }

        int count = decoder.GetCharCount(body);
        guard.Check(limits[HtmlLimitKind.MaxInputChars], count);
        if (count == 0)
        {
            return new HtmlDecodeResult(string.Empty, choice.Kind, choice.Source);
        }

        char[] buffer = ArrayPool<char>.Shared.Rent(count);
        try
        {
            int written = decoder.GetChars(body, buffer);
            int length = Compact(buffer.AsSpan(0, written), EncodingLabels.MapsUnassignedToPrivateUse(choice.Kind));
            return new HtmlDecodeResult(new string(buffer, 0, length), choice.Kind, choice.Source);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /// <summary>Sniffs the byte order mark: EF BB BF is UTF-8, FE FF is UTF-16BE and FF FE is UTF-16LE (Encoding Standard, "BOM sniff").</summary>
    /// <param name="bytes">The bytes of the document.</param>
    /// <param name="encoding">The encoding of the mark.</param>
    /// <param name="length">The length of the mark in bytes.</param>
    /// <returns><see langword="true"/> when the stream starts with a mark.</returns>
    internal static bool TryReadBom(ReadOnlySpan<byte> bytes, out WhatwgEncoding encoding, out int length)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = WhatwgEncoding.Utf8;
            length = 3;
            return true;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = WhatwgEncoding.Utf16BE;
            length = 2;
            return true;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = WhatwgEncoding.Utf16LE;
            length = 2;
            return true;
        }

        encoding = WhatwgEncoding.Utf8;
        length = 0;
        return false;
    }

    /// <summary>
    /// The algorithm "prescan a byte stream to determine its encoding" of WHATWG HTML 13.2.3.2 over the first 1,024 bytes, including its "get an XML encoding"
    /// step when the scan runs out of bytes.
    /// </summary>
    /// <param name="bytes">The bytes of the document; only the first 1,024 are read.</param>
    /// <param name="encoding">The declared encoding: never UTF-16 (which the algorithm turns into UTF-8, except for the UTF-16 XML declaration prefix) and never x-user-defined (windows-1252).</param>
    /// <param name="sawUnknownLabel"><see langword="true"/> when a declaration named a label that the Encoding Standard does not know.</param>
    /// <returns><see langword="true"/> when the prescan found an encoding.</returns>
    internal static bool TryPrescan(ReadOnlySpan<byte> bytes, out WhatwgEncoding encoding, out bool sawUnknownLabel)
    {
        encoding = WhatwgEncoding.Utf8;
        sawUnknownLabel = false;
        ReadOnlySpan<byte> data = bytes.Length > PrescanLength ? bytes[..PrescanLength] : bytes;
        if (data.StartsWith(Utf16LeXmlStart))
        {
            encoding = WhatwgEncoding.Utf16LE;
            return true;
        }

        if (data.StartsWith(Utf16BeXmlStart))
        {
            encoding = WhatwgEncoding.Utf16BE;
            return true;
        }

        int position = 0;
        while (position < data.Length)
        {
            if (data[position] == LessThan)
            {
                ScanResult result = ScanMarkup(data, ref position, ref sawUnknownLabel, out encoding);
                if (result == ScanResult.Found)
                {
                    return true;
                }

                if (result == ScanResult.Exhausted)
                {
                    break;
                }
            }

            position++;
        }

        return TryGetXmlEncoding(data, ref sawUnknownLabel, out encoding);
    }

    // The loop of the prescan for the byte '<' at position; on return position is the byte that "next byte" moves past.
    private static ScanResult ScanMarkup(ReadOnlySpan<byte> data, ref int position, ref bool sawUnknownLabel, out WhatwgEncoding encoding)
    {
        encoding = WhatwgEncoding.Utf8;
        ReadOnlySpan<byte> rest = data[position..];
        if (rest.StartsWith("<!--"u8))
        {
            // The first '>' that follows two '-' and comes after the '<'; the dashes may be those of the opening.
            for (int i = position + 4; i < data.Length; i++)
            {
                if (data[i] == Greater && data[i - 1] == (byte)'-' && data[i - 2] == (byte)'-')
                {
                    position = i;
                    return ScanResult.NotFound;
                }
            }

            return ScanResult.Exhausted;
        }

        if (rest.Length > 5 && IsMetaStart(rest))
        {
            position += 5;
            return ScanMeta(data, ref position, ref sawUnknownLabel, out encoding);
        }

        int letter = 1;
        if (rest.Length > letter && rest[letter] == Slash)
        {
            letter++;
        }

        if (rest.Length > letter && IsAsciiLetter(rest[letter]))
        {
            int stop = IndexOfTagNameEnd(data, position);
            if (stop < 0)
            {
                return ScanResult.Exhausted;
            }

            position = stop;
            while (true)
            {
                AttributeResult attribute = GetAttribute(data, ref position, out _, out _);
                if (attribute == AttributeResult.Exhausted)
                {
                    return ScanResult.Exhausted;
                }

                if (attribute == AttributeResult.None)
                {
                    return ScanResult.NotFound;
                }
            }
        }

        if (rest.Length > 1 && rest[1] is (byte)'!' or Slash or (byte)'?')
        {
            int end = rest.IndexOf(Greater);
            if (end < 0)
            {
                return ScanResult.Exhausted;
            }

            position += end;
        }

        return ScanResult.NotFound;
    }

    // A '<meta' that is followed by white space or a slash; rest starts at the '<' and has more than five bytes.
    private static bool IsMetaStart(ReadOnlySpan<byte> rest)
    {
        return rest[1] is (byte)'M' or (byte)'m'
            && rest[2] is (byte)'E' or (byte)'e'
            && rest[3] is (byte)'T' or (byte)'t'
            && rest[4] is (byte)'A' or (byte)'a'
            && (IsWhitespace(rest[5]) || rest[5] == Slash);
    }

    private static int IndexOfTagNameEnd(ReadOnlySpan<byte> data, int start)
    {
        for (int i = start; i < data.Length; i++)
        {
            if (IsWhitespace(data[i]) || data[i] == Greater)
            {
                return i;
            }
        }

        return -1;
    }

    // The attributes of a meta element, then the rules of "processing" of the prescan algorithm.
    private static ScanResult ScanMeta(ReadOnlySpan<byte> data, ref int position, ref bool sawUnknownLabel, out WhatwgEncoding encoding)
    {
        encoding = WhatwgEncoding.Utf8;
        List<string>? seen = null;
        bool gotPragma = false;
        bool? needPragma = null;
        CharsetState state = CharsetState.Null;
        WhatwgEncoding charset = WhatwgEncoding.Utf8;
        while (true)
        {
            AttributeResult attribute = GetAttribute(data, ref position, out ReadOnlySpan<byte> nameBytes, out ReadOnlySpan<byte> valueBytes);
            if (attribute == AttributeResult.Exhausted)
            {
                return ScanResult.Exhausted;
            }

            if (attribute == AttributeResult.None)
            {
                break;
            }

            string name = LowerLatin1(nameBytes);
            seen ??= [];
            if (seen.Contains(name))
            {
                continue;
            }

            seen.Add(name);
            switch (name)
            {
                case "http-equiv":
                    if (LowerLatin1(valueBytes) == "content-type")
                    {
                        gotPragma = true;
                    }

                    break;
                case "content":
                    MetaExtract extract = ExtractCharsetFromContent(LowerLatin1(valueBytes), out WhatwgEncoding fromContent);
                    if (extract == MetaExtract.Unknown)
                    {
                        sawUnknownLabel = true;
                    }
                    else if (extract == MetaExtract.Found && state == CharsetState.Null)
                    {
                        charset = fromContent;
                        state = CharsetState.Found;
                        needPragma = true;
                    }

                    break;
                case "charset":
                    if (EncodingLabels.TryGetEncoding(LowerLatin1(valueBytes), out WhatwgEncoding fromAttribute))
                    {
                        charset = fromAttribute;
                        state = CharsetState.Found;
                    }
                    else
                    {
                        state = CharsetState.Failure;
                        sawUnknownLabel = true;
                    }

                    needPragma = false;
                    break;
                default:
                    break;
            }
        }

        if (needPragma is null || (needPragma == true && !gotPragma) || state != CharsetState.Found)
        {
            return ScanResult.NotFound;
        }

        encoding = AdjustDeclared(charset);
        return ScanResult.Found;
    }

    /// <summary>
    /// The algorithm "extracting a character encoding from a meta element" of WHATWG HTML 2.5.3: finds <c>charset=</c> in the value of a <c>content</c>
    /// attribute and looks up the label that follows.
    /// </summary>
    /// <param name="content">The attribute value.</param>
    /// <param name="encoding">The encoding of the label.</param>
    /// <returns>Whether an encoding was found, a label was found that the standard does not know, or nothing was found.</returns>
    internal static MetaExtract ExtractCharsetFromContent(ReadOnlySpan<char> content, out WhatwgEncoding encoding)
    {
        encoding = WhatwgEncoding.Utf8;
        int position = 0;
        while (true)
        {
            int index = IndexOfCharset(content, position);
            if (index < 0)
            {
                return MetaExtract.Nothing;
            }

            int next = SkipWhitespace(content, index + CharsetWordLength);
            if (next >= content.Length || content[next] != '=')
            {
                position = next;
                continue;
            }

            next = SkipWhitespace(content, next + 1);
            if (next >= content.Length)
            {
                return MetaExtract.Nothing;
            }

            char first = content[next];
            ReadOnlySpan<char> label;
            if (first is '"' or '\'')
            {
                int close = content[(next + 1)..].IndexOf(first);
                if (close < 0)
                {
                    return MetaExtract.Nothing;
                }

                label = content.Slice(next + 1, close);
            }
            else
            {
                int end = next;
                while (end < content.Length && !EncodingLabels.IsAsciiWhitespace(content[end]) && content[end] != ';')
                {
                    end++;
                }

                label = content[next..end];
            }

            if (EncodingLabels.TryGetEncoding(label, out encoding))
            {
                return MetaExtract.Found;
            }

            return MetaExtract.Unknown;
        }
    }

    // The attribute reader of the prescan ("get an attribute"). The name and the value are the raw bytes; the algorithm lowercases ASCII letters, which the caller does.
    private static AttributeResult GetAttribute(ReadOnlySpan<byte> data, ref int position, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value)
    {
        name = default;
        value = default;
        while (true)
        {
            if (position >= data.Length)
            {
                return AttributeResult.Exhausted;
            }

            byte b = data[position];
            if (IsWhitespace(b) || b == Slash)
            {
                position++;
                continue;
            }

            if (b == Greater)
            {
                return AttributeResult.None;
            }

            break;
        }

        int nameStart = position;
        while (true)
        {
            if (position >= data.Length)
            {
                return AttributeResult.Exhausted;
            }

            byte b = data[position];
            if (b == EqualsSign && position > nameStart)
            {
                name = data[nameStart..position];
                position++;
                break;
            }

            if (IsWhitespace(b))
            {
                name = data[nameStart..position];
                while (true)
                {
                    if (position >= data.Length)
                    {
                        return AttributeResult.Exhausted;
                    }

                    if (!IsWhitespace(data[position]))
                    {
                        break;
                    }

                    position++;
                }

                if (data[position] != EqualsSign)
                {
                    return AttributeResult.Found;
                }

                position++;
                break;
            }

            if (b == Slash || b == Greater)
            {
                name = data[nameStart..position];
                return AttributeResult.Found;
            }

            position++;
        }

        while (true)
        {
            if (position >= data.Length)
            {
                return AttributeResult.Exhausted;
            }

            if (!IsWhitespace(data[position]))
            {
                break;
            }

            position++;
        }

        byte quote = data[position];
        if (quote is (byte)'"' or (byte)'\'')
        {
            int start = position + 1;
            int close = data[start..].IndexOf(quote);
            if (close < 0)
            {
                return AttributeResult.Exhausted;
            }

            value = data.Slice(start, close);
            position = start + close + 1;
            return AttributeResult.Found;
        }

        if (quote == Greater)
        {
            return AttributeResult.Found;
        }

        int valueStart = position;
        position++;
        while (true)
        {
            if (position >= data.Length)
            {
                return AttributeResult.Exhausted;
            }

            byte b = data[position];
            if (IsWhitespace(b) || b == Greater)
            {
                value = data[valueStart..position];
                return AttributeResult.Found;
            }

            position++;
        }
    }

    // The algorithm "get an XML encoding" that the prescan applies when it runs out of bytes.
    private static bool TryGetXmlEncoding(ReadOnlySpan<byte> data, ref bool sawUnknownLabel, out WhatwgEncoding encoding)
    {
        encoding = WhatwgEncoding.Utf8;
        if (!data.StartsWith("<?xml"u8))
        {
            return false;
        }

        int declarationEnd = data.IndexOf(Greater);
        if (declarationEnd < 0)
        {
            return false;
        }

        int index = data[..declarationEnd].IndexOf("encoding"u8);
        if (index < 0)
        {
            return false;
        }

        int position = index + 8;
        while (position < data.Length && data[position] <= Space)
        {
            position++;
        }

        if (position >= data.Length || data[position] != EqualsSign)
        {
            return false;
        }

        position++;
        while (position < data.Length && data[position] <= Space)
        {
            position++;
        }

        if (position >= data.Length || data[position] is not ((byte)'"' or (byte)'\''))
        {
            return false;
        }

        byte quote = data[position];
        position++;
        int close = data[position..].IndexOf(quote);
        if (close < 0)
        {
            return false;
        }

        ReadOnlySpan<byte> potential = data.Slice(position, close);
        foreach (byte b in potential)
        {
            if (b <= Space)
            {
                return false;
            }
        }

        if (potential.Length > 64 || !EncodingLabels.TryGetEncoding(LowerLatin1(potential), out WhatwgEncoding found))
        {
            sawUnknownLabel = true;
            return false;
        }

        encoding = found is WhatwgEncoding.Utf16BE or WhatwgEncoding.Utf16LE ? WhatwgEncoding.Utf8 : found;
        return true;
    }

    // The substitutions that the prescan makes for a declared encoding: UTF-16 is UTF-8 and x-user-defined is windows-1252.
    private static WhatwgEncoding AdjustDeclared(WhatwgEncoding encoding)
    {
        return encoding switch
        {
            WhatwgEncoding.Utf16BE or WhatwgEncoding.Utf16LE => WhatwgEncoding.Utf8,
            WhatwgEncoding.XUserDefined => WhatwgEncoding.Windows1252,
            _ => encoding,
        };
    }

    private static bool TryUse(WhatwgEncoding encoding, EncodingSource source, int bomLength, out EncodingChoice choice)
    {
        WhatwgEncoding kind = encoding == WhatwgEncoding.XUserDefined ? WhatwgEncoding.Windows1252 : encoding;
        TextEncoding? decoder = EncodingLabels.CreateDecoder(kind);
        if (decoder is null && kind != WhatwgEncoding.Replacement)
        {
            choice = default;
            return false;
        }

        choice = new EncodingChoice(kind, source, bomLength, decoder);
        return true;
    }

    // Removes U+0000 and, for the legacy single-byte encodings, turns the private-use characters that .NET assigns to unassigned bytes into U+FFFD.
    private static int Compact(Span<char> chars, bool replacePrivateUse)
    {
        int written = 0;
        foreach (char c in chars)
        {
            if (c == '\0')
            {
                continue;
            }

            chars[written++] = replacePrivateUse && c is >= '\uF700' and < '\uF8FF' ? '\uFFFD' : c;
        }

        return written;
    }

    private static int IndexOfCharset(ReadOnlySpan<char> text, int start)
    {
        for (int i = start; i + CharsetWordLength <= text.Length; i++)
        {
            if (text.Slice(i, CharsetWordLength).Equals("charset", StringComparison.OrdinalIgnoreCase)
                && AllAscii(text.Slice(i, CharsetWordLength)))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool AllAscii(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (c > 0x7F)
            {
                return false;
            }
        }

        return true;
    }

    private static int SkipWhitespace(ReadOnlySpan<char> text, int start)
    {
        int i = start;
        while (i < text.Length && EncodingLabels.IsAsciiWhitespace(text[i]))
        {
            i++;
        }

        return i;
    }

    private static bool IsWhitespace(byte b)
    {
        return b is Tab or LineFeed or FormFeed or CarriageReturn or Space;
    }

    private static bool IsAsciiLetter(byte b)
    {
        return b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';
    }

    // The bytes as characters of the same value, with ASCII upper-case letters lowered.
    private static string LowerLatin1(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        char[] chars = new char[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            chars[i] = b is >= (byte)'A' and <= (byte)'Z' ? (char)(b + 0x20) : (char)b;
        }

        return new string(chars);
    }

    private enum ScanResult
    {
        NotFound,
        Found,
        Exhausted,
    }

    private enum AttributeResult
    {
        Found,
        None,
        Exhausted,
    }

    private enum CharsetState
    {
        Null,
        Failure,
        Found,
    }

    /// <summary>The outcome of <see cref="ExtractCharsetFromContent"/>.</summary>
    internal enum MetaExtract
    {
        /// <summary>The value has no usable <c>charset=</c> declaration.</summary>
        Nothing,

        /// <summary>The value declares a label that the Encoding Standard does not know.</summary>
        Unknown,

        /// <summary>The value declares a known encoding.</summary>
        Found,
    }
}
