// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Export.Svg.Text;

/// <summary>
/// Makes the font files of a document (T29.08.03, FR-SVG-064 to FR-SVG-066): the subset of a face for the characters that are written with it, or
/// the complete font when its license does not allow subsetting, as WOFF2 or WOFF.
/// </summary>
internal static class SvgFontEmbedder
{
    // The highest Brotli quality takes seconds for a complete font of several megabytes and gains a few percent there.
    private const int LargeProgram = 1 << 20;
    private const int LargeProgramQuality = 5;

    /// <summary>The media type of a WOFF2 file (RFC 8081).</summary>
    public const string Woff2MediaType = "font/woff2";

    /// <summary>The media type of a WOFF file (RFC 8081).</summary>
    public const string WoffMediaType = "font/woff";

    /// <summary>Tells whether the license bits of a face allow a copy in an SVG document.</summary>
    /// <param name="face">The face.</param>
    /// <returns><see langword="false"/> for a font that is restricted or whose bitmaps only may be embedded.</returns>
    public static bool MayEmbed(PowerSharp.Text.Fonts.FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Svg).CanEmbed;
    }

    /// <summary>Builds the font file of a face for the characters that were written with it.</summary>
    /// <param name="font">The face and its characters.</param>
    /// <param name="woff2"><see langword="true"/> for WOFF2, <see langword="false"/> for WOFF.</param>
    /// <param name="reporter">Receives the findings of the font engine, or <see langword="null"/>.</param>
    /// <returns>The bytes of the file.</returns>
    /// <exception cref="InvalidOperationException">The license of the font does not allow embedding.</exception>
    public static byte[] Build(SvgFontFace font, bool woff2, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(font);
        return SvgSubsetCache.For(font.Face).GetOrAdd(font, woff2, reporter);
    }

    /// <summary>Cuts and compresses the subset of a font; <see cref="Build"/> asks the cache first.</summary>
    internal static byte[] BuildNew(SvgFontFace font, bool woff2, DiagnosticsReporter? reporter)
    {

        // Without a cluster of several characters nothing is shaped in the browser, and a font without layout tables cannot form a ligature that the layout did not.
        var request = new SubsetRequest(font.CodePoints, LayoutClosure: font.NeedsLayout, KeepLayoutTables: font.NeedsLayout, Names: SubsetNameTable.Minimal);
        FontSubset subset = EmbeddingPolicy.Embed(font.Face, request, EmbeddingTarget.Svg, reporter)
            ?? throw new InvalidOperationException("The license of the font does not allow embedding, so no text is written with it.");
        ReadOnlySpan<byte> program = subset.FontProgram.Span;
        return woff2
            ? Woff2Codec.Encode(program, program.Length > LargeProgram ? new Woff2EncodeOptions { Quality = LargeProgramQuality } : null)
            : WoffCodec.Encode(program);
    }
}
