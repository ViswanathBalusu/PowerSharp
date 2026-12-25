// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>The mode that a page is converted with.</summary>
/// <param name="Mode">The mode.</param>
/// <param name="FallbackReason">Why it is not the mode of the options, for <see cref="ImportedUnitReport.FallbackReason"/>.</param>
internal readonly record struct ChosenMode(PdfImportMode Mode, string? FallbackReason = null)
{
    /// <summary>Gets how similar the slide is to the page, for <see cref="ImportedUnitReport.FidelityScore"/>; <see langword="null"/> without a probe.</summary>
    public double? Fidelity { get; init; }
}

/// <summary>Chooses another mode for pages that the editable mode cannot convert well (spec 31 FR-IMP-278); <see cref="AutoModeSelector"/> chooses for the mode Auto.</summary>
internal static class ModeFallbacks
{
    /// <summary>The reason of a page with more shapes than a slide may have.</summary>
    public const string ShapeLimit = "shapeLimit";

    /// <summary>Chooses the mode of a page in the editable mode.</summary>
    /// <param name="shapes">The number of shapes that the page needs.</param>
    /// <param name="most">The most shapes of a slide.</param>
    /// <param name="hasRasterizer">Whether pages can be drawn.</param>
    /// <param name="guard">Receives PS3114.</param>
    /// <returns>The mode. The caller keeps to <paramref name="most"/> shapes when it stays editable (PS3119).</returns>
    public static ChosenMode Choose(int shapes, int most, bool hasRasterizer, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        if (shapes <= most || !hasRasterizer)
        {
            return new ChosenMode(PdfImportMode.Editable);
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfPageFallback);
        return new ChosenMode(PdfImportMode.PictureWithText, ShapeLimit);
    }

    /// <summary>Gets the name of a mode in a report.</summary>
    /// <param name="mode">The mode of a page.</param>
    /// <returns>The name.</returns>
    public static string GetToken(PdfImportMode mode)
    {
        return mode switch
        {
            PdfImportMode.Picture => "picture",
            PdfImportMode.PictureWithText => "pictureWithText",
            _ => "editable",
        };
    }
}
