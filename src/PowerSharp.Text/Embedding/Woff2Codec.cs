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
}
