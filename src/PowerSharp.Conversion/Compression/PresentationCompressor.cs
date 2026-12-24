// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>Makes a presentation smaller without a change that is seen (spec 34 section 4.4).</summary>
/// <remarks>
/// The methods change the presentation that they get; save it to have a smaller file. The same presentation and options give the same result (FR-LOW-069). Subsets of fonts need
/// the font service at the save: <see cref="Converter"/> has it, and <c>Presentation.Save</c> gets it with <c>SaveOptions.Layout = RenderingLayoutServices.Default</c>.
/// </remarks>
/// <example>
/// <code>
/// using var deck = Presentation.Load("deck.pptx");
/// CompressionReport report = PresentationCompressor.Compress(deck);
/// Converter.Convert(deck, "small.pptx");
/// </code>
/// </example>
public static class PresentationCompressor
{
    /// <summary>Runs the steps of the options: unused masters, unused layouts, unused images and media, images, fonts (FR-LOW-060).</summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the compression. The steps that were complete stay done.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentException">An option is not valid.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static CompressionReport Compress(Presentation presentation, CompressionOptions? options = null, CancellationToken ct = default)
    {
        return Run(presentation, options, CompressionSteps.Default, ct);
    }

    /// <summary>Removes the masters whose layouts no slide uses. At least one master stays.</summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <param name="ignorePreserve">Whether masters go too that are marked to be preserved.</param>
    /// <returns>The number of masters removed.</returns>
    public static int RemoveUnusedMasters(Presentation presentation, bool ignorePreserve = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return StructureCleanup.RemoveMasters(presentation, ignorePreserve);
    }

    /// <summary>Removes the layouts that no slide uses and that are not marked to be preserved. At least one layout of each master stays.</summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <returns>The number of layouts removed.</returns>
    public static int RemoveUnusedLayouts(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return StructureCleanup.RemoveLayouts(presentation);
    }

    /// <summary>Leaves only the characters that the presentation uses in its embedded fonts. A font that forbids subsets or cannot be read stays whole.</summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <returns>What was done.</returns>
    public static FontCompressionReport SubsetEmbeddedFonts(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return FontSubsetStep.Run(presentation, DiagnosticsSinks.Null);
    }

    /// <summary>
    /// Gives images that have more pixels than they need where they are shown fewer pixels, and removes what every use crops away. An image changes only when it gets smaller; vector
    /// images, animations and the raster fallbacks of SVG images stay as they are.
    /// </summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the compression; nothing is changed then.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentException">An option is not valid.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static ImageCompressionReport CompressImages(Presentation presentation, ImageCompressionOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= new ImageCompressionOptions();
        options.Validate();
        return ImageRecompressor.Run(presentation, options, DiagnosticsSinks.Null, ct);
    }

    /// <summary>Removes images and media that nothing uses.</summary>
    /// <param name="presentation">The presentation, which is changed.</param>
    /// <returns>The number of images and media removed.</returns>
    public static int RemoveUnusedMedia(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return StructureCleanup.RemoveMedia(presentation);
    }

    /// <summary>Runs the steps, which a test replaces.</summary>
    internal static CompressionReport Run(Presentation presentation, CompressionOptions? options, CompressionSteps steps, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= new CompressionOptions();
        options.Validate();
        IDiagnosticsSink sink = options.Diagnostics ?? DiagnosticsSinks.Null;
        ct.ThrowIfCancellationRequested();
        int masters = options.RemoveUnusedMasters ? steps.RemoveMasters(presentation, options.IgnorePreserve) : 0;
        int layouts = options.RemoveUnusedLayouts ? steps.RemoveLayouts(presentation) : 0;
        int media = 0;
        (long before, long after) = (0, 0);
        if (options.RemoveUnusedMedia)
        {
            before = StructureCleanup.MediaBytes(presentation);
            media = steps.RemoveMedia(presentation);
            after = StructureCleanup.MediaBytes(presentation);
        }

        ct.ThrowIfCancellationRequested();
        ImageCompressionReport images = options.CompressImages
            ? steps.CompressImages(presentation, options.Images ?? new ImageCompressionOptions(), sink, ct)
            : new ImageCompressionReport([], 0, 0);
        ct.ThrowIfCancellationRequested();
        FontCompressionReport fonts = options.SubsetFonts ? steps.SubsetFonts(presentation, sink) : new FontCompressionReport(0, 0, 0, 0);
        return new CompressionReport(masters, layouts, media, before, after, images, fonts);
    }
}

/// <summary>The steps of a compression.</summary>
internal sealed record CompressionSteps(
    Func<Presentation, bool, int> RemoveMasters,
    Func<Presentation, int> RemoveLayouts,
    Func<Presentation, int> RemoveMedia,
    Func<Presentation, ImageCompressionOptions, IDiagnosticsSink, CancellationToken, ImageCompressionReport> CompressImages,
    Func<Presentation, IDiagnosticsSink, FontCompressionReport> SubsetFonts)
{
    public static CompressionSteps Default { get; } = new(
        StructureCleanup.RemoveMasters, StructureCleanup.RemoveLayouts, StructureCleanup.RemoveMedia, ImageRecompressor.Run, FontSubsetStep.Run);
}
