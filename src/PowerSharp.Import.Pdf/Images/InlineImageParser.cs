// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>An inline image.</summary>
/// <param name="Dictionary">Its entries, with the keys and the names of the color spaces written out.</param>
/// <param name="Offset">The offset of its data in the content stream.</param>
/// <param name="Length">The length of its data.</param>
internal sealed record InlineImage(PdfDictionary Dictionary, int Offset, int Length);

/// <summary>
/// Reads inline images: <c>BI</c>, the entries, <c>ID</c>, the data and <c>EI</c> (ISO 32000-2 section 8.9.7, spec 31 FR-IMP-161).
/// </summary>
/// <remarks>
/// <para>
/// The data ends where its length says: <c>/L</c> or <c>/Length</c> (PDF 2.0), the size of the samples when there is no filter, or the end marker of the
/// first filter when it is ASCIIHex, ASCII85 or RunLength. A length counts only when <c>EI</c> follows. Otherwise the end is searched: an <c>EI</c> with white
/// space before it and white space, a delimiter or the end after it, followed by text that reads as operands and an operator.
/// </para>
/// <para>Data without an end extends to the end of the content (PS3104).</para>
/// </remarks>
internal static class InlineImageParser
{
    // The bytes after EI that are looked at to tell an operator from image data.
    private const int LookAhead = 64;

    // White space that may stand between the data and EI when the length is known.
    private const int MaxGap = 16;

    private static readonly Dictionary<string, string> s_keys = new(StringComparer.Ordinal)
    {
        ["BPC"] = "BitsPerComponent",
        ["CS"] = "ColorSpace",
        ["D"] = "Decode",
        ["DP"] = "DecodeParms",
        ["F"] = "Filter",
        ["H"] = "Height",
        ["IM"] = "ImageMask",
        ["I"] = "Interpolate",
        ["L"] = "Length",
        ["W"] = "Width",
    };

    /// <summary>Reads an image.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="position">The offset after <c>BI</c>.</param>
    /// <param name="names">The name table of the document.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="end">The offset after <c>EI</c>.</param>
    /// <returns>The image, or <see langword="null"/> when there is no <c>ID</c>.</returns>
    public static InlineImage? Read(ReadOnlySpan<byte> content, int position, PdfNameTable names, LimitGuard guard, PdfImportLimits limits, out int end)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(guard);
        List<KeyValuePair<PdfName, PdfObject>> entries = [];
        var lexer = new PdfLexer(content, guard.Aggregator);
        lexer.Seek(position);
        while (true)
        {
            guard.Tick();
            PdfToken token = lexer.Next();
            if (token.Kind == PdfTokenKind.Keyword && lexer.GetContent(token).SequenceEqual("ID"u8))
            {
                break;
            }

            if (token.Kind != PdfTokenKind.Name)
            {
                if (token.Kind == PdfTokenKind.EndOfInput || (token.Kind == PdfTokenKind.Keyword && Operators.Find(lexer.GetContent(token)) is not null))
                {
                    // Not an image after all: the operator is read again.
                    guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                    end = token.Start;
                    return null;
                }

                guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                continue;
            }

            PdfName key = Expand(names.Intern(lexer.GetContent(token)), names);
            PdfToken next = lexer.Peek();
            if (next.Kind == PdfTokenKind.Keyword && lexer.GetContent(next).SequenceEqual("ID"u8))
            {
                guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                continue;
            }

            var parser = new PdfObjectParser(content, names, guard, limits);
            parser.Seek(lexer.Position);
            PdfObject value = parser.ReadObject();
            lexer.Seek(parser.Position);
            entries.Add(new KeyValuePair<PdfName, PdfObject>(key, key.Equals("ColorSpace"u8) ? ExpandSpace(value, names) : value));
        }

        int start = SkipSeparator(content, lexer.Position);
        var dictionary = new PdfDictionary(entries.ToArray());
        if (KnownLength(content[start..], dictionary, guard) is { } length && TryEnd(content, start + length, out end))
        {
            return new InlineImage(dictionary, start, length);
        }

        return new InlineImage(dictionary, start, Search(content, start, guard, out end));
    }

    /// <summary>Gets the length of the samples of an image without filters.</summary>
    /// <param name="dictionary">The dictionary of the image.</param>
    /// <returns>The number of bytes, or <see langword="null"/> when the color space is a resource or an entry is missing.</returns>
    public static long? SampleBytes(PdfDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        if (dictionary.Get("Width"u8)?.AsInteger() is not { } width || dictionary.Get("Height"u8)?.AsInteger() is not { } height
            || width is < 0 or > int.MaxValue || height is < 0 or > int.MaxValue)
        {
            return null;
        }

        bool mask = dictionary.Get("ImageMask"u8)?.AsBoolean() == true;
        long bits = mask ? 1 : dictionary.Get("BitsPerComponent"u8)?.AsInteger() ?? 8;
        int components = mask ? 1 : Components(dictionary.Get("ColorSpace"u8));
        if (components == 0 || bits is not (1 or 2 or 4 or 8 or 16))
        {
            return null;
        }

        return checked(((width * components * bits) + 7) / 8) is var row && row <= long.MaxValue / Math.Max(1, height) ? row * height : null;
    }

    private static int Components(PdfObject? space)
    {
        return space switch
        {
            PdfName name when name.Equals("DeviceGray"u8) => 1,
            PdfName name when name.Equals("DeviceRGB"u8) => 3,
            PdfName name when name.Equals("DeviceCMYK"u8) => 4,
            PdfArray { Count: > 0 } array when array[0]!.AsName() is { } name && name.Equals("Indexed"u8) => 1,
            _ => 0,
        };
    }

    private static PdfName Expand(PdfName key, PdfNameTable names)
    {
        return s_keys.TryGetValue(key.Text, out string? full) ? names.InternDecoded(System.Text.Encoding.ASCII.GetBytes(full)) : key;
    }

    private static PdfObject ExpandSpace(PdfObject value, PdfNameTable names)
    {
        switch (value)
        {
            case PdfName name:
                return name.Text switch
                {
                    "G" => names.InternDecoded("DeviceGray"u8),
                    "RGB" => names.InternDecoded("DeviceRGB"u8),
                    "CMYK" => names.InternDecoded("DeviceCMYK"u8),
                    "I" => names.InternDecoded("Indexed"u8),
                    _ => name,
                };

            case PdfArray { Count: > 0 } array:
                // [/I /RGB 255 <...>]: the family and the base.
                PdfObject[] items = array.Items.ToArray();
                for (int i = 0; i < Math.Min(2, items.Length); i++)
                {
                    items[i] = items[i] is PdfName ? ExpandSpace(items[i], names) : items[i];
                }

                return PdfArray.FromOwnedArray(items);

            default:
                return value;
        }
    }

    // A single white-space character follows ID; CR LF is taken as one, which the standard leaves open.
    private static int SkipSeparator(ReadOnlySpan<byte> content, int position)
    {
        if (content[position..].StartsWith("\r\n"u8))
        {
            return position + 2;
        }

        return position < content.Length && PdfLexer.IsWhiteSpace(content[position]) ? position + 1 : position;
    }

    private static int? KnownLength(ReadOnlySpan<byte> data, PdfDictionary dictionary, LimitGuard guard)
    {
        if (dictionary.Get("Length"u8)?.AsInteger() is { } stated && stated >= 0 && stated <= data.Length)
        {
            return (int)stated;
        }

        PdfObject? filter = dictionary.Get("Filter"u8);
        if (filter is PdfArray list)
        {
            filter = list[0];
        }

        if (filter is null or PdfNull)
        {
            return SampleBytes(dictionary) is { } bytes && bytes <= data.Length ? (int)bytes : null;
        }

        int end = -1;
        switch (filter is PdfName name ? FilterNames.Resolve(name) : PdfFilterKind.Unknown)
        {
            case PdfFilterKind.AsciiHex:
                end = data.IndexOf((byte)'>') + 1;
                break;

            case PdfFilterKind.Ascii85:
                int marker = data.IndexOf("~>"u8);
                end = marker < 0 ? -1 : marker + 2;
                break;

            case PdfFilterKind.RunLength:
                int position = 0;
                while (position < data.Length && data[position] != 128)
                {
                    guard.Tick();
                    position += data[position] < 128 ? data[position] + 2 : 2;
                }

                end = position < data.Length ? position + 1 : -1;
                break;

            default:
                break;
        }

        return end > 0 ? end : null;
    }

    // Whether EI follows data that ends at an offset.
    private static bool TryEnd(ReadOnlySpan<byte> content, int position, out int end)
    {
        int cursor = position;
        while (cursor < content.Length && cursor - position < MaxGap && PdfLexer.IsWhiteSpace(content[cursor]))
        {
            cursor++;
        }

        end = cursor + 2;
        return IsEndMarker(content, cursor);
    }

    private static bool IsEndMarker(ReadOnlySpan<byte> content, int position)
    {
        return content[position..].StartsWith("EI"u8) && (position + 2 >= content.Length || !PdfLexer.IsRegular(content[position + 2]));
    }

    private static int Search(ReadOnlySpan<byte> content, int start, LimitGuard guard, out int end)
    {
        int unlikely = -1;
        int position = start;
        while (position < content.Length)
        {
            guard.Tick();
            int hit = content[position..].IndexOf("EI"u8);
            if (hit < 0)
            {
                break;
            }

            int marker = position + hit;
            position = marker + 1;
            bool separated = marker == start || PdfLexer.IsWhiteSpace(content[marker - 1]);
            if (!separated || !IsEndMarker(content, marker))
            {
                continue;
            }

            if (IsContent(content[(marker + 2)..]))
            {
                end = marker + 2;
                return Math.Max(0, marker - 1 - start);
            }

            unlikely = unlikely < 0 ? marker : unlikely;
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        if (unlikely >= 0)
        {
            end = unlikely + 2;
            return Math.Max(0, unlikely - 1 - start);
        }

        end = content.Length;
        return content.Length - start;
    }

    // Whether bytes read as content: text only, and the first keyword is an operator.
    private static bool IsContent(ReadOnlySpan<byte> following)
    {
        bool cut = following.Length > LookAhead;
        ReadOnlySpan<byte> window = cut ? following[..LookAhead] : following;
        var lexer = new PdfLexer(window);
        while (true)
        {
            PdfToken token = lexer.Next();
            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    // Only operands; more may follow the window.
                    return IsText(window);

                case PdfTokenKind.Keyword:
                    if (cut && token.End == window.Length)
                    {
                        return IsText(window);
                    }

                    ReadOnlySpan<byte> word = lexer.GetContent(token);
                    return Operators.Find(word) is not null && IsText(window[..token.Start]);

                case PdfTokenKind.Invalid:
                    return false;

                default:
                    break;
            }
        }
    }

    private static bool IsText(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            if (value is not (>= 0x20 and < 0x7F) && !PdfLexer.IsWhiteSpace(value))
            {
                return false;
            }
        }

        return true;
    }
}
