// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Text;

namespace PowerSharp.Mcp.Auth;

/// <summary>Base64url as RFC 7515 section 2 has it: without padding, white space or line breaks, which the decoder of .NET would allow.</summary>
internal static class JoseText
{
    internal static byte[]? Decode(ReadOnlySpan<char> text)
    {
        foreach (char item in text)
        {
            if (!char.IsAsciiLetterOrDigit(item) && item is not ('-' or '_'))
            {
                return null;
            }
        }

        byte[] bytes = new byte[Base64Url.GetMaxDecodedLength(text.Length)];
        return Base64Url.TryDecodeFromChars(text, bytes, out int written) ? bytes[..written] : null;
    }

    internal static byte[]? Decode(string? text)
    {
        return text is null ? null : Decode(text.AsSpan());
    }
}
