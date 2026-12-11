// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Primitives.Resources;

/// <summary>The outcome of <see cref="DataUri.TryDecode"/>.</summary>
public enum DataUriStatus
{
    /// <summary>The data URI is well formed and its content is within the limit.</summary>
    Decoded,

    /// <summary>The text is not a data URI (RFC 2397): the resolution service reports PS0534.</summary>
    Malformed,

    /// <summary>The decoded content would exceed the byte limit: the resolution service reports PS0532.</summary>
    TooLarge,
}

/// <summary>
/// The content of a decoded <c>data:</c> URI (RFC 2397, FR-DIA-236): the bytes and what the URI said about them. Instances are
/// immutable and thread-safe. To hand the bytes to the rest of the pipeline use <see cref="ResourceContent.FromBytes"/> with
/// <see cref="Bytes"/> and <see cref="MediaType"/>.
/// </summary>
public sealed class DataUriContent
{
    private readonly byte[] _bytes;

    internal DataUriContent(string mediaType, string? charset, byte[] bytes)
    {
        MediaType = mediaType;
        Charset = charset;
        _bytes = bytes;
    }

    /// <summary>
    /// Gets the media type without parameters, in lower case, for example <c>image/png</c>; <c>text/plain</c> when the URI names
    /// none (RFC 2397 section 2).
    /// </summary>
    public string MediaType { get; }

    /// <summary>
    /// Gets the value of the <c>charset</c> parameter as written, or <c>US-ASCII</c> when the URI gives no media type at all (the
    /// default of RFC 2397), or <see langword="null"/> when a media type is given without a charset.
    /// </summary>
    public string? Charset { get; }

    /// <summary>Gets the decoded bytes; the memory is read-only and may be empty.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;
}

/// <summary>
/// Decoder of <c>data:</c> URIs (RFC 2397, spec 05 FR-DIA-236): <c>data:[&lt;mediatype&gt;][;base64],&lt;data&gt;</c>, with base64 or
/// percent-encoded data, within a byte limit that is checked before the content is allocated. The decoder never calls a resolver
/// and never touches the file system or the network. All members are thread-safe.
/// </summary>
/// <remarks>
/// The decoder follows the habits of browsers where RFC 2397 is silent, because documents are written for them: tabs and line
/// breaks are ignored anywhere, white space inside base64 data is ignored, base64 data may lack its padding, a fragment (from
/// <c>#</c>) is not part of the data, and non-ASCII characters in percent-encoded data stand for their UTF-8 bytes. Other control
/// characters, a bad percent escape, a character outside the base64 alphabet and an invalid type or subtype are malformed; a media type parameter that is not written as <c>name=value</c> is ignored.
/// </remarks>
public static class DataUri
{
    private const string Scheme = "data:";

    /// <summary>Tells whether a target is written as a data URI: its scheme is <c>data</c>, in any letter case.</summary>
    /// <param name="reference">The target as written; leading white space is ignored.</param>
    /// <returns><see langword="true"/> when the text starts with <c>data:</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool IsDataUri(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return reference.AsSpan().TrimStart(" \t\r\n\f").StartsWith(Scheme, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Decodes a data URI.</summary>
    /// <param name="reference">The data URI as written; leading and trailing white space is ignored.</param>
    /// <param name="maxBytes">The most decoded bytes that are accepted; it is not negative.</param>
    /// <param name="content">The decoded content when the result is <see cref="DataUriStatus.Decoded"/>, otherwise <see langword="null"/>.</param>
    /// <returns>
    /// <see cref="DataUriStatus.Decoded"/>, <see cref="DataUriStatus.Malformed"/> (not a data URI, or a part of it is invalid), or
    /// <see cref="DataUriStatus.TooLarge"/> (the decoded size would exceed <paramref name="maxBytes"/>; nothing of that size is allocated).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    public static DataUriStatus TryDecode(string reference, long maxBytes, out DataUriContent? content)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        content = null;
        string text = reference.Trim(' ', '\t', '\r', '\n', '\f');
        if (!text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return DataUriStatus.Malformed;
        }

        ReadOnlySpan<char> rest = text.AsSpan(Scheme.Length);
        int hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            rest = rest[..hash];
        }

        int comma = rest.IndexOf(',');
        if (comma < 0 || !TryParseHeader(rest[..comma], out string? mediaType, out string? charset, out bool base64))
        {
            return DataUriStatus.Malformed;
        }

        ReadOnlySpan<char> payload = rest[(comma + 1)..];
        byte[]? bytes;
        DataUriStatus status = base64
            ? DecodeBase64(payload, maxBytes, out bytes)
            : DecodePercent(payload, maxBytes, out bytes);
        if (status == DataUriStatus.Decoded)
        {
            content = new DataUriContent(mediaType!, charset, bytes!);
        }

        return status;
    }

    // ------------------------------------------------------------------ the part before the comma

    // [ type "/" subtype ] *( ";" attribute "=" value ) [ ";base64" ]
    private static bool TryParseHeader(ReadOnlySpan<char> header, out string? mediaType, out string? charset, out bool base64)
    {
        mediaType = null;
        charset = null;
        base64 = false;

        string text = RemoveLineBreaks(header).Trim(' ', '\t', '\r', '\n', '\f');
        if (text.Length == 0)
        {
            mediaType = "text/plain";
            charset = "US-ASCII";
            return true;
        }

        string[] parts = text.Split(';');
        int parameterCount = parts.Length;
        if (parameterCount > 1 && IsBase64Marker(parts[^1]))
        {
            base64 = true;
            parameterCount--;
        }

        string type = parts[0].Trim(' ', '\t');
        if (type.Length == 0)
        {
            mediaType = "text/plain";
        }
        else if (IsTypeAndSubtype(type))
        {
            mediaType = ToAsciiLower(type);
        }
        else
        {
            return false;
        }

        for (int i = 1; i < parameterCount; i++)
        {
            // A parameter that is not "name=value" (the "utf8" of data:image/svg+xml;utf8,... is common) is ignored: only the type
            // and the charset matter to the library, and browsers ignore such parameters as well.
            string parameter = parts[i].Trim(' ', '\t');
            int equals = parameter.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            string name = parameter[..equals].TrimEnd(' ', '\t');
            if (!IsToken(name) || !TryReadParameterValue(parameter[(equals + 1)..].TrimStart(' ', '\t'), out string? value))
            {
                continue;
            }

            if (string.Equals(name, "charset", StringComparison.OrdinalIgnoreCase))
            {
                charset = value;
            }
        }

        if (type.Length == 0 && charset is null)
        {
            charset = "US-ASCII";
        }

        return true;
    }

    private static bool IsBase64Marker(string part)
    {
        return string.Equals(part.Trim(' ', '\t'), "base64", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTypeAndSubtype(string text)
    {
        int slash = text.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && slash < text.Length - 1 && IsToken(text.AsSpan(0, slash)) && IsToken(text.AsSpan(slash + 1));
    }

    private static bool TryReadParameterValue(string text, out string? value)
    {
        value = null;
        if (text.Length >= 2 && text[0] == '"')
        {
            if (text[^1] != '"')
            {
                return false;
            }

            StringBuilder builder = new(text.Length);
            for (int i = 1; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length - 1)
                {
                    c = text[++i];
                }
                else if (c == '"')
                {
                    return false;
                }

                builder.Append(c);
            }

            value = builder.ToString();
            return true;
        }

        if (!IsToken(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    // token = 1*tchar (RFC 9110 section 5.6.2)
    private static bool IsToken(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        foreach (char c in text)
        {
            bool tchar = char.IsAsciiLetterOrDigit(c) || c is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';
            if (!tchar)
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------ percent-encoded data

    private static DataUriStatus DecodePercent(ReadOnlySpan<char> payload, long maxBytes, out byte[]? bytes)
    {
        bytes = null;

        // The first pass validates and counts, so that nothing is allocated for content over the limit.
        long count = 0;
        for (int i = 0; i < payload.Length; i++)
        {
            char c = payload[i];
            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (c == '%')
            {
                if (i + 2 >= payload.Length || !char.IsAsciiHexDigit(payload[i + 1]) || !char.IsAsciiHexDigit(payload[i + 2]))
                {
                    return DataUriStatus.Malformed;
                }

                i += 2;
                count++;
            }
            else if (c < 0x20 || c == 0x7F)
            {
                return DataUriStatus.Malformed;
            }
            else if (c < 0x80)
            {
                count++;
            }
            else
            {
                if (Rune.DecodeFromUtf16(payload[i..], out Rune rune, out int consumed) != OperationStatus.Done)
                {
                    return DataUriStatus.Malformed;
                }

                i += consumed - 1;
                count += rune.Utf8SequenceLength;
            }

            if (count > maxBytes)
            {
                return DataUriStatus.TooLarge;
            }
        }

        byte[] result = new byte[count];
        int written = 0;
        for (int i = 0; i < payload.Length; i++)
        {
            char c = payload[i];
            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (c == '%')
            {
                result[written++] = (byte)((HexValue(payload[i + 1]) << 4) | HexValue(payload[i + 2]));
                i += 2;
            }
            else if (c < 0x80)
            {
                result[written++] = (byte)c;
            }
            else
            {
                _ = Rune.DecodeFromUtf16(payload[i..], out Rune rune, out int consumed);
                written += rune.EncodeToUtf8(result.AsSpan(written));
                i += consumed - 1;
            }
        }

        bytes = result;
        return DataUriStatus.Decoded;
    }

    // ------------------------------------------------------------------ base64 data

    private static DataUriStatus DecodeBase64(ReadOnlySpan<char> payload, long maxBytes, out byte[]? bytes)
    {
        bytes = null;

        long significant = 0;
        int padding = 0;
        int position = 0;
        while (true)
        {
            int unit = ReadUnit(payload, ref position);
            if (unit == EndOfData)
            {
                break;
            }

            if (unit == BadUnit)
            {
                return DataUriStatus.Malformed;
            }

            if (unit is ' ' or '\f' or '\t' or '\r' or '\n')
            {
                continue;
            }

            if (unit == '=')
            {
                padding++;
            }
            else if (padding > 0 || Base64Value(unit) < 0)
            {
                return DataUriStatus.Malformed;
            }
            else
            {
                significant++;
            }
        }

        long remainder = significant % 4;
        if (padding > 2 || remainder == 1 || (padding > 0 && (significant + padding) % 4 != 0))
        {
            return DataUriStatus.Malformed;
        }

        long length = (significant / 4 * 3) + (remainder == 0 ? 0 : remainder - 1);
        if (length > maxBytes)
        {
            return DataUriStatus.TooLarge;
        }

        byte[] result = new byte[length];
        int written = 0;
        int accumulator = 0;
        int bits = 0;
        position = 0;
        while (true)
        {
            int unit = ReadUnit(payload, ref position);
            if (unit == EndOfData)
            {
                break;
            }

            int value = Base64Value(unit);
            if (value < 0)
            {
                continue;
            }

            accumulator = (accumulator << 6) | value;
            bits += 6;
            if (bits >= 8)
            {
                bits -= 8;
                result[written++] = (byte)((accumulator >> bits) & 0xFF);
            }
        }

        bytes = result;
        return DataUriStatus.Decoded;
    }

    private const int EndOfData = -1;

    private const int BadUnit = -2;

    // The next character of base64 data after percent decoding, which may be white space or "=": a code point, EndOfData or BadUnit.
    // Tabs and line breaks that are written literally are skipped here, as everywhere in a data URI.
    private static int ReadUnit(ReadOnlySpan<char> payload, ref int position)
    {
        while (position < payload.Length)
        {
            char c = payload[position++];
            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (c == '%')
            {
                if (position + 1 >= payload.Length || !char.IsAsciiHexDigit(payload[position]) || !char.IsAsciiHexDigit(payload[position + 1]))
                {
                    return BadUnit;
                }

                int value = (HexValue(payload[position]) << 4) | HexValue(payload[position + 1]);
                position += 2;
                return value;
            }

            return c;
        }

        return EndOfData;
    }

    private static int Base64Value(int c)
    {
        return c switch
        {
            >= 'A' and <= 'Z' => c - 'A',
            >= 'a' and <= 'z' => c - 'a' + 26,
            >= '0' and <= '9' => c - '0' + 52,
            '+' => 62,
            '/' => 63,
            _ => -1,
        };
    }

    // ------------------------------------------------------------------ helpers

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    private static string RemoveLineBreaks(ReadOnlySpan<char> text)
    {
        StringBuilder builder = new(text.Length);
        foreach (char c in text)
        {
            if (c is not ('\t' or '\r' or '\n'))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string ToAsciiLower(string text)
    {
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
        });
    }
}
