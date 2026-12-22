// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The code pages of the character sets of [MS-WMF] section 2.1.1.5 (FR-IMG-401, spec 14 section 6.7.6).</summary>
internal static class CharsetEncoding
{
    internal const byte Symbol = 2;

    private const int DefaultCodePage = 1252;

    /// <summary>Gets the code page of a character set; one without a code page of its own, such as the default set, has 1252.</summary>
    internal static int CodePage(byte charset)
    {
        return charset switch
        {
            128 => 932,
            129 => 949,
            134 => 936,
            136 => 950,
            161 => 1253,
            162 => 1254,
            177 => 1255,
            178 => 1256,
            186 => 1257,
            204 => 1251,
            222 => 874,
            238 => 1250,
            255 => 437,
            _ => DefaultCodePage,
        };
    }

    /// <summary>
    /// Decodes the text of an ANSI record. A symbol font keeps the byte values. The spacing array, which has an entry per byte, is
    /// reduced to one entry per character.
    /// </summary>
    internal static string Decode(ReadOnlySpan<byte> bytes, byte charset, ref float[]? dx, ref float[]? dy)
    {
        if (charset == Symbol)
        {
            return Encoding.Latin1.GetString(bytes);
        }

        // Every code page in the table is part of the shared framework.
        Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(CodePage(charset)) ?? Encoding.Latin1;
        string text = encoding.GetString(bytes);
        if (text.Length == bytes.Length || (dx is null && dy is null))
        {
            return text;
        }

        float[]? x = dx is null ? null : new float[text.Length];
        float[]? y = dy is null ? null : new float[text.Length];
        Decoder decoder = encoding.GetDecoder();
        Span<char> chars = stackalloc char[8];
        int at = 0;
        for (int i = 0; i < bytes.Length && at < text.Length; i++)
        {
            int count = decoder.GetChars(bytes.Slice(i, 1), chars, i == bytes.Length - 1);
            if (x is not null)
            {
                x[at] += dx![i];
            }

            if (y is not null)
            {
                y[at] += dy![i];
            }

            at += count;
        }

        dx = x;
        dy = y;
        return text;
    }
}
