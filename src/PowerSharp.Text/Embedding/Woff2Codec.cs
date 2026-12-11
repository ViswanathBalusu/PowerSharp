// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Converts between WOFF 2.0 web fonts and standard sfnt fonts (W3C WOFF File Format 2.0; chapter 12 sections 3.6 and 6.18.1,
/// FR-LYT-352).
/// </summary>
/// <remarks>
/// <para>
/// Decoding reads the header, the table directory, the collection directory and the Brotli stream, rebuilds the transformed
/// <c>glyf</c>, <c>loca</c> and <c>hmtx</c> tables, and writes a single sfnt font (or a <c>ttcf</c> collection) with tables in tag
/// order and fresh checksums. The decompressed and rebuilt sizes are limited by <c>Font.MaxDecompressedSize</c>: at most 256 MiB and at
/// most 100 times the compressed size. <c>FontFace.Load</c> decodes WOFF 2.0 data itself, so a caller only needs this class for the
/// sfnt bytes.
/// </para>
/// <para>
/// Encoding writes every table with the null transform and compresses them in one Brotli stream (<see cref="Encode"/>); see
/// <see cref="Woff2EncodeOptions"/> for the quality.
/// </para>
/// </remarks>
public static class Woff2Codec
{
    /// <summary>Decodes WOFF 2.0 data to a standard sfnt font, or to a font collection when the WOFF 2.0 flavor is <c>ttcf</c>.</summary>
    /// <param name="woff2">The WOFF 2.0 data.</param>
    /// <returns>The bytes of the sfnt font or collection.</returns>
    /// <exception cref="UnsupportedFormatException">The data does not start with the WOFF 2.0 signature <c>wOF2</c> (PS1201).</exception>
    /// <exception cref="CorruptDocumentException">The data is malformed, larger than <c>Font.MaxFileSize</c>, or decompresses to more than <c>Font.MaxDecompressedSize</c> (PS1201).</exception>
    public static byte[] Decode(ReadOnlySpan<byte> woff2)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);
        FontFaults.RequireFileSize(reporter, null, woff2.Length);
        return Woff2Decoder.Decode(woff2, reporter, null);
    }

    /// <summary>
    /// Encodes a standard sfnt font, or a font collection, as WOFF 2.0 (FR-LYT-353): every table with the null transform, all tables in
    /// one Brotli stream. <see cref="Decode(ReadOnlySpan{byte})"/> returns the same tables, so that encoding then decoding gives the
    /// input font (a <c>DSIG</c> table is left out, and the checksums and padding are those of a canonically written font).
    /// </summary>
    /// <param name="sfnt">The font: a TrueType or OpenType font, or a collection.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="Woff2EncodeOptions.Default"/> (Brotli quality 11).</param>
    /// <returns>The WOFF 2.0 file; the same input and quality always give the same bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Woff2EncodeOptions.Quality"/> is not from 0 to 11.</exception>
    /// <exception cref="CorruptDocumentException">The data is not a usable sfnt font, or it is larger than <c>Font.MaxFileSize</c> or its tables than <c>Font.MaxDecompressedSize</c> (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The data is in another font format, such as WOFF (PS1201, reported first).</exception>
    public static byte[] Encode(ReadOnlySpan<byte> sfnt, Woff2EncodeOptions? options = null)
    {
        options ??= Woff2EncodeOptions.Default;
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        return Woff2Encoder.Encode(sfnt, options.Quality, reporter);
    }
}
