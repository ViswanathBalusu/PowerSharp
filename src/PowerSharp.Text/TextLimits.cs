// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text;

/// <summary>
/// The limits of fonts, shaping and layout with the defaults of spec 12 section 8.2, and the arithmetic and reporting that every
/// enforcement site shares (FR-LYT-430, FR-LYT-434, FR-LYT-153): font parsers, decoders, discovery, shaping and layout read their
/// numbers here and nowhere else, so the documented and the enforced values cannot diverge.
/// </summary>
/// <remarks>
/// <para>
/// The limit catalog of chapter 05 (<c>eng/limits/limits.json</c>) cannot list these limits yet: their dotted names
/// (<c>Font.MaxFileSize</c>) break its identifier rule, and <c>Font.MaxFileSize</c> (512 MiB) overlaps <c>MaxFontBytes</c> (64 MiB, the
/// size of an embedded font). The spec scan baseline records the gap (<c>chapter 12, Missing</c>). Until the catalog registers them,
/// <see cref="All"/> is the registration of this assembly: the identifier, the default and the unit of every limit, under the names that
/// chapter 12 gives. The values are the <c>Server</c> values that chapter 12 states, and nothing configures them.
/// </para>
/// <para>
/// A font parser or decoder that meets a violation makes only the file or face unusable: it reports PS1201 and throws
/// <see cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException"/>, which the loader of faces catches, so the presentation
/// goes on without that face (FR-LYT-430). Shaping that exceeds an operation or buffer limit reports PS1220 and falls back to unshaped
/// text (FR-LYT-153). Font discovery skips what it must not enter or read (<see cref="Fonts.Discovery.DirectoryTraversalGuard"/>).
/// </para>
/// </remarks>
internal static class TextLimits
{
    private const long Mebibyte = 1024L * 1024;

    /// <summary>The largest font file in bytes, <c>Font.MaxFileSize</c>: 512 MiB.</summary>
    internal const long MaxFileSize = 512 * Mebibyte;

    /// <summary>The most font files that discovery examines, <c>Font.MaxFilesScanned</c>: 20,000.</summary>
    internal const int MaxFilesScanned = 20_000;

    /// <summary>The deepest directory nesting that discovery enters, <c>Font.MaxDirectoryDepth</c>: 32 below the folder it was given.</summary>
    internal const int MaxDirectoryDepth = 32;

    /// <summary>The most tables of one font, <c>Font.MaxTables</c>: 512.</summary>
    internal const int MaxTables = 512;

    /// <summary>The deepest nesting of composite glyphs, <c>Font.MaxCompositeDepth</c>: 16.</summary>
    internal const int MaxCompositeDepth = 16;

    /// <summary>The most components that one glyph loads, <c>Font.MaxCompositeComponents</c>: 1,024.</summary>
    internal const int MaxCompositeComponents = 1024;

    /// <summary>The most operations that the charstring of one glyph runs, <c>Font.MaxCharstringOperations</c>: 65,536.</summary>
    internal const int MaxCharstringOperations = 65_536;

    /// <summary>The most bytes that a decoder produces, <c>Font.MaxDecompressedSize</c>: 256 MiB (and see <see cref="MaxDecompressionRatio"/>).</summary>
    internal const long MaxDecompressedSize = 256 * Mebibyte;

    /// <summary>The most times the compressed size that a decoder produces: 100, the second part of <c>Font.MaxDecompressedSize</c>.</summary>
    internal const int MaxDecompressionRatio = 100;

    /// <summary>The deepest nesting of contextual lookups, <c>Shaping.MaxNestingLevel</c>: 64.</summary>
    internal const int ShapingMaxNestingLevel = 64;

    /// <summary>The operations per input character that shaping may run, <c>Shaping.MaxOperationsFactor</c>: 1,024.</summary>
    internal const int ShapingMaxOperationsFactor = 1024;

    /// <summary>The least operations that shaping may always run, whatever the length of the input: 16,384 (the floor of <c>Shaping.MaxOperationsFactor</c>).</summary>
    internal const long ShapingMinOperations = 16_384;

    /// <summary>The glyphs per input character that a shaping buffer may hold, <c>Shaping.MaxBufferFactor</c>: 32.</summary>
    internal const int ShapingMaxBufferFactor = 32;

    /// <summary>The most lines of one text body, <c>Layout.MaxLinesPerBody</c>: 100,000.</summary>
    internal const int MaxLinesPerBody = 100_000;

    /// <summary>The deepest nesting of paints of a colour glyph, <c>Layout.MaxColorGlyphDepth</c>: 32.</summary>
    internal const int MaxColorGlyphDepth = 32;

    /// <summary>The most paints of a colour glyph, <c>Layout.MaxColorGlyphPaints</c>: 16,384. A paint counts each time that it is reached.</summary>
    internal const int MaxColorGlyphPaints = 16_384;

    private static readonly TextLimit[] s_all =
    [
        new(new LimitId("Font.MaxFileSize"), MaxFileSize, "bytes"),
        new(new LimitId("Font.MaxFilesScanned"), MaxFilesScanned, "files"),
        new(new LimitId("Font.MaxDirectoryDepth"), MaxDirectoryDepth, "directory levels"),
        new(new LimitId("Font.MaxTables"), MaxTables, "tables per font"),
        new(new LimitId("Font.MaxCompositeDepth"), MaxCompositeDepth, "nested composite glyphs"),
        new(new LimitId("Font.MaxCompositeComponents"), MaxCompositeComponents, "components per glyph"),
        new(new LimitId("Font.MaxCharstringOperations"), MaxCharstringOperations, "operations per glyph"),
        new(new LimitId("Font.MaxDecompressedSize"), MaxDecompressedSize, "bytes"),
        new(new LimitId("Shaping.MaxNestingLevel"), ShapingMaxNestingLevel, "nested contextual lookups"),
        new(new LimitId("Shaping.MaxOperationsFactor"), ShapingMaxOperationsFactor, "operations per input character"),
        new(new LimitId("Shaping.MaxBufferFactor"), ShapingMaxBufferFactor, "glyphs per input character"),
        new(new LimitId("Layout.MaxLinesPerBody"), MaxLinesPerBody, "lines"),
        new(new LimitId("Layout.MaxColorGlyphDepth"), MaxColorGlyphDepth, "nested paints"),
        new(new LimitId("Layout.MaxColorGlyphPaints"), MaxColorGlyphPaints, "paints per glyph"),
    ];

    /// <summary>Gets the identifier of <c>Font.MaxFileSize</c>.</summary>
    internal static LimitId FontMaxFileSizeId => s_all[0].Id;

    /// <summary>Gets the identifier of <c>Font.MaxFilesScanned</c>.</summary>
    internal static LimitId FontMaxFilesScannedId => s_all[1].Id;

    /// <summary>Gets the identifier of <c>Font.MaxDirectoryDepth</c>.</summary>
    internal static LimitId FontMaxDirectoryDepthId => s_all[2].Id;

    /// <summary>Gets the identifier of <c>Font.MaxDecompressedSize</c>.</summary>
    internal static LimitId FontMaxDecompressedSizeId => s_all[7].Id;

    /// <summary>Gets the identifier of <c>Layout.MaxLinesPerBody</c>.</summary>
    internal static LimitId LayoutMaxLinesPerBodyId => s_all[11].Id;

    /// <summary>Gets every limit of chapter 12 section 8.2 in the order of the table, with its default.</summary>
    internal static IReadOnlyList<TextLimit> All => s_all;

    /// <summary>
    /// Gets the most bytes that a decoder may produce from compressed data of a length: <see cref="MaxDecompressedSize"/>, and at most
    /// <see cref="MaxDecompressionRatio"/> times the compressed length (FR-LYT-352, FR-LYT-430).
    /// </summary>
    /// <param name="compressedLength">The length of the compressed data in bytes; a negative value counts as zero.</param>
    /// <returns>The limit in bytes.</returns>
    internal static long MaxDecompressedBytes(long compressedLength)
    {
        if (compressedLength <= 0)
        {
            return 0;
        }

        long byRatio = compressedLength > MaxDecompressedSize / MaxDecompressionRatio ? MaxDecompressedSize : compressedLength * MaxDecompressionRatio;
        return Math.Min(MaxDecompressedSize, byRatio);
    }

    /// <summary>
    /// Requires that a decoder may produce a stated number of bytes before it allocates anything (FR-LYT-430, FR-LYT-352): reports PS1201
    /// and throws when <paramref name="declaredSize"/> is above <see cref="MaxDecompressedBytes"/> of the compressed length.
    /// </summary>
    /// <param name="reporter">The reporter that receives PS1201.</param>
    /// <param name="partName">The name of the font file, or <see langword="null"/>.</param>
    /// <param name="compressedLength">The length of the compressed data in bytes.</param>
    /// <param name="declaredSize">The uncompressed size that the data states or that the decoder has produced so far.</param>
    /// <exception cref="CorruptDocumentException">The size is above the limit (PS1201, reported first).</exception>
    internal static void RequireDecompressedSize(DiagnosticsReporter reporter, string? partName, long compressedLength, long declaredSize)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (declaredSize > MaxDecompressedBytes(compressedLength))
        {
            FontFaults.ThrowUnusable(
                reporter,
                partName,
                null,
                "The font would expand to more than Font.MaxDecompressedSize (256 MiB) or more than 100 times its compressed size.");
        }
    }

    /// <summary>Gets the most operations that shaping may run for an input: <see cref="ShapingMaxOperationsFactor"/> per character, and at least <see cref="ShapingMinOperations"/> (FR-LYT-153).</summary>
    /// <param name="characters">The number of characters (UTF-16 code units) of the input; a negative value counts as zero.</param>
    /// <returns>The limit.</returns>
    internal static long MaxShapingOperations(int characters)
    {
        return Math.Max(ShapingMinOperations, (long)Math.Max(characters, 0) * ShapingMaxOperationsFactor);
    }

    /// <summary>Gets the most glyphs that a shaping buffer may hold for an input: <see cref="ShapingMaxBufferFactor"/> per character (FR-LYT-153).</summary>
    /// <param name="characters">The number of characters (UTF-16 code units) of the input; a negative value counts as zero.</param>
    /// <returns>The limit.</returns>
    internal static long MaxShapingGlyphs(int characters)
    {
        return (long)Math.Max(characters, 0) * ShapingMaxBufferFactor;
    }

    /// <summary>
    /// Reports PS1220: shaping exceeded its operation or buffer limit, and the text is shaped without layout features. One report is
    /// delivered per place and kind of limit.
    /// </summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="location">Where the text is, or <see langword="null"/>.</param>
    /// <param name="bufferLimit"><see langword="true"/> when the buffer limit was exceeded, <see langword="false"/> for the operation limit.</param>
    internal static void ReportShapingLimitExceeded(DiagnosticsReporter reporter, DiagnosticLocation? location, bool bufferLimit)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ShapingOperationLimitExceeded;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        reporter.Report(descriptor, location, deduplicationKey: bufferLimit ? "Shaping.MaxBufferFactor" : "Shaping.MaxOperationsFactor");
    }
}

/// <summary>One limit of chapter 12 section 8.2: its identifier, its default and the unit of the value.</summary>
/// <param name="Id">The identifier, the dotted name of the chapter such as <c>Font.MaxTables</c>.</param>
/// <param name="Default">The default value.</param>
/// <param name="Unit">The unit of the value.</param>
internal readonly record struct TextLimit(LimitId Id, long Default, string Unit);
