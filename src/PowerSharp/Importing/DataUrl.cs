// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;

namespace PowerSharp.Formats;

/// <summary>What the <c>data:</c> URL processor made of an address.</summary>
internal enum DataUrlStatus
{
    /// <summary>The content was read.</summary>
    Decoded = 0,

    /// <summary>The address has no comma, or its Base64 text is wrong.</summary>
    Malformed = 1,

    /// <summary>The content has more bytes than allowed.</summary>
    TooLarge = 2,
}

/// <summary>
/// The <c>data:</c> URL processor of the WHATWG Fetch standard (FR-IMP-401): the content of an address that carries it. It is as lenient as a browser, unlike
/// <see cref="PowerSharp.Primitives.Resources.DataUri"/>, which reads the addresses of presentation files by RFC 2397.
/// </summary>
/// <remarks>
/// A percent sign without two hexadecimal digits stands for itself, a character outside ASCII for its UTF-8 bytes, Base64 text can have white space and miss its padding, and a type that
/// cannot be read is <c>text/plain;charset=US-ASCII</c>. The fragment of the address is no content. For content over the limit nothing is allocated but a rented copy of the address.
/// </remarks>
internal static class DataUrl
{
    private const string Prefix = "data:";
    private const string DefaultType = "text/plain;charset=US-ASCII";

    /// <summary>Tells whether an address has the scheme <c>data</c>.</summary>
    /// <param name="address">The address, without white space before it.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsDataUrl(ReadOnlySpan<char> address)
    {
        return address.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the content of an address.</summary>
    /// <param name="address">The address, after the URL parser removed the white space at its ends and the tabs and line breaks in it.</param>
    /// <param name="maxBytes">The largest content.</param>
    /// <param name="mediaType">The type: <c>type/subtype</c> in lower case and the parameters as written.</param>
    /// <param name="content">The content, empty when it was not read.</param>
    /// <returns>The result.</returns>
    internal static DataUrlStatus TryRead(ReadOnlySpan<char> address, long maxBytes, out string mediaType, out byte[] content)
    {
        mediaType = DefaultType;
        content = [];
        if (!IsDataUrl(address))
        {
            return DataUrlStatus.Malformed;
        }

        ReadOnlySpan<char> rest = address[Prefix.Length..];
        int fragment = rest.IndexOf('#');
        rest = fragment < 0 ? rest : rest[..fragment];
        int comma = rest.IndexOf(',');
        if (comma < 0)
        {
            return DataUrlStatus.Malformed;
        }

        ReadOnlySpan<char> type = rest[..comma].Trim(" \t\n\f\r");
        bool isBase64 = TryCutBase64(ref type);
        mediaType = ReadType(type);
        ReadOnlySpan<char> body = rest[(comma + 1)..];
        return isBase64 ? ReadBase64(body, maxBytes, out content) : ReadPercent(body, maxBytes, out content);
    }

    // A type that ends with ";", any number of spaces and "base64".
    private static bool TryCutBase64(ref ReadOnlySpan<char> type)
    {
        if (!type.EndsWith("base64", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> before = type[..^"base64".Length].TrimEnd(' ');
        if (before is not [.., ';'])
        {
            return false;
        }

        type = before[..^1];
        return true;
    }

    // "Parse a MIME type" of the MIME Sniffing standard, as far as the essence goes.
    private static string ReadType(ReadOnlySpan<char> text)
    {
        string full = text is [';', ..] ? string.Concat("text/plain", text) : text.ToString();
        int end = full.IndexOf(';', StringComparison.Ordinal);
        ReadOnlySpan<char> essence = (end < 0 ? full : full.AsSpan(0, end)).TrimEnd(" \t\n\f\r");
        int slash = essence.IndexOf('/');
        if (slash <= 0 || slash == essence.Length - 1 || !IsToken(essence[..slash]) || !IsToken(essence[(slash + 1)..]))
        {
            return DefaultType;
        }

        return string.Concat(essence.ToString().ToLowerInvariant(), end < 0 ? [] : full.AsSpan(end));
    }

    private static bool IsToken(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetterOrDigit(c) && !"!#$%&'*+-.^_`|~".Contains(c, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // "Percent-decode" of the URL standard. The URL parser writes characters outside ASCII as UTF-8.
    private static DataUrlStatus ReadPercent(ReadOnlySpan<char> body, long maxBytes, out byte[] content)
    {
        content = [];
        byte[] rented = ArrayPool<byte>.Shared.Rent(Math.Max(1, Encoding.UTF8.GetByteCount(body)));
        try
        {
            int read = Encoding.UTF8.GetBytes(body, rented);
            int written = 0;
            for (int i = 0; i < read; i++)
            {
                byte value = rented[i];
                if (value == '%' && i + 2 < read && char.IsAsciiHexDigit((char)rented[i + 1]) && char.IsAsciiHexDigit((char)rented[i + 2]))
                {
                    value = (byte)((HexValue(rented[i + 1]) << 4) | HexValue(rented[i + 2]));
                    i += 2;
                }

                rented[written++] = value;
            }

            if (written > maxBytes)
            {
                return DataUrlStatus.TooLarge;
            }

            content = rented.AsSpan(0, written).ToArray();
            return DataUrlStatus.Decoded;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // "Forgiving-base64 decode" of the Infra standard, on the text after percent-decoding.
    private static DataUrlStatus ReadBase64(ReadOnlySpan<char> body, long maxBytes, out byte[] content)
    {
        content = [];
        byte[] rented = ArrayPool<byte>.Shared.Rent(body.Length + 4);
        try
        {
            int length = 0;
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '%' && i + 2 < body.Length && char.IsAsciiHexDigit(body[i + 1]) && char.IsAsciiHexDigit(body[i + 2]))
                {
                    c = (char)((HexValue((byte)body[i + 1]) << 4) | HexValue((byte)body[i + 2]));
                    i += 2;
                }

                if (c is ' ' or '\t' or '\n' or '\f' or '\r')
                {
                    continue;
                }

                if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '='))
                {
                    return DataUrlStatus.Malformed;
                }

                rented[length++] = (byte)c;
            }

            // Padding counts only where it completes a group of four; a text without it is completed here.
            if (length % 4 == 0 && length > 0)
            {
                length -= rented[length - 1] != '=' ? 0 : rented[length - 2] == '=' ? 2 : 1;
            }

            if (length % 4 == 1 || rented.AsSpan(0, length).Contains((byte)'='))
            {
                return DataUrlStatus.Malformed;
            }

            int size = (length / 4 * 3) + (length % 4 == 0 ? 0 : (length % 4) - 1);
            if (size > maxBytes)
            {
                return DataUrlStatus.TooLarge;
            }

            content = new byte[size];
            uint bits = 0;
            int count = 0;
            int position = 0;
            foreach (byte digit in rented.AsSpan(0, length))
            {
                bits = (bits << 6) | (uint)DigitValue(digit);
                count += 6;
                if (count >= 8)
                {
                    count -= 8;
                    content[position++] = (byte)(bits >> count);
                }
            }

            return DataUrlStatus.Decoded;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static int DigitValue(byte digit)
    {
        return digit switch
        {
            >= (byte)'A' and <= (byte)'Z' => digit - 'A',
            >= (byte)'a' and <= (byte)'z' => digit - 'a' + 26,
            >= (byte)'0' and <= (byte)'9' => digit - '0' + 52,
            (byte)'+' => 62,
            _ => 63,
        };
    }

    private static int HexValue(byte digit)
    {
        return digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
    }
}
