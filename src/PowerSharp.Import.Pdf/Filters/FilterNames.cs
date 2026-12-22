// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>The standard filters of ISO 32000-2 table 6.</summary>
internal enum PdfFilterKind : byte
{
    /// <summary>A name that the standard does not define.</summary>
    Unknown = 0,

    /// <summary><c>ASCIIHexDecode</c> (<c>AHx</c>).</summary>
    AsciiHex,

    /// <summary><c>ASCII85Decode</c> (<c>A85</c>).</summary>
    Ascii85,

    /// <summary><c>LZWDecode</c> (<c>LZW</c>).</summary>
    Lzw,

    /// <summary><c>FlateDecode</c> (<c>Fl</c>).</summary>
    Flate,

    /// <summary><c>RunLengthDecode</c> (<c>RL</c>).</summary>
    RunLength,

    /// <summary><c>CCITTFaxDecode</c> (<c>CCF</c>).</summary>
    CcittFax,

    /// <summary><c>DCTDecode</c> (<c>DCT</c>).</summary>
    Dct,

    /// <summary><c>JPXDecode</c>.</summary>
    Jpx,

    /// <summary><c>JBIG2Decode</c>.</summary>
    Jbig2,

    /// <summary><c>Crypt</c>.</summary>
    Crypt,
}

/// <summary>
/// Resolves filter names (spec 31 FR-IMP-060): the full names of ISO 32000-2 table 6 and the abbreviations of table 92. The standard allows the
/// abbreviations in inline images only; they are accepted everywhere, because no full name can be confused with one.
/// </summary>
internal static class FilterNames
{
    // A name can be as long as MaxStringBytes; a diagnostic shows the start of it.
    private const int MaxDisplayLength = 64;

    /// <summary>Resolves a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The filter, or <see cref="PdfFilterKind.Unknown"/>.</returns>
    public static PdfFilterKind Resolve(PdfName name)
    {
        return name.Text switch
        {
            "ASCIIHexDecode" or "AHx" => PdfFilterKind.AsciiHex,
            "ASCII85Decode" or "A85" => PdfFilterKind.Ascii85,
            "LZWDecode" or "LZW" => PdfFilterKind.Lzw,
            "FlateDecode" or "Fl" => PdfFilterKind.Flate,
            "RunLengthDecode" or "RL" => PdfFilterKind.RunLength,
            "CCITTFaxDecode" or "CCF" => PdfFilterKind.CcittFax,
            "DCTDecode" or "DCT" => PdfFilterKind.Dct,
            "JPXDecode" => PdfFilterKind.Jpx,
            "JBIG2Decode" => PdfFilterKind.Jbig2,
            "Crypt" => PdfFilterKind.Crypt,
            _ => PdfFilterKind.Unknown,
        };
    }

    /// <summary>Tells whether a filter decodes an image: its result has a width, a height and components, not only bytes.</summary>
    /// <param name="kind">The filter.</param>
    /// <returns><see langword="true"/> for CCITT, DCT, JPX and JBIG2.</returns>
    public static bool IsImageFilter(PdfFilterKind kind)
    {
        return kind is PdfFilterKind.CcittFax or PdfFilterKind.Dct or PdfFilterKind.Jpx or PdfFilterKind.Jbig2;
    }

    /// <summary>Gets the text that names a filter in a diagnostic: at most 64 characters, with control characters replaced.</summary>
    /// <param name="value">The entry of the filter array.</param>
    /// <returns>The text.</returns>
    public static string Display(PdfObject value)
    {
        if (value is not PdfName name)
        {
            return value.Kind.ToString();
        }

        string text = name.Text;
        int length = text.Length <= MaxDisplayLength ? text.Length : MaxDisplayLength;
        if (length < text.Length && char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return string.Create(length, text, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = char.IsControl(source[i]) ? '?' : source[i];
            }
        });
    }
}
