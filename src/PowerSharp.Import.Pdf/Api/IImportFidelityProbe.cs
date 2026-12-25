// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf;

/// <summary>
/// Compares an imported slide with its page for <see cref="ImportedUnitReport.FidelityScore"/> (spec 31 FR-IMP-282). <c>PowerSharp.Conversion</c> has one that draws the slide with the
/// renderer of PowerSharp.
/// </summary>
public interface IImportFidelityProbe
{
    /// <summary>Compares a slide with its page.</summary>
    /// <param name="slide">The slide, which is complete. The probe does not change it.</param>
    /// <param name="pagePng">The part of the page that the slide shows, as an opaque PNG file.</param>
    /// <param name="area">Where this part is on the slide, in points from the top left corner.</param>
    /// <param name="ct">Cancels the comparison with the import.</param>
    /// <returns>The structural similarity (SSIM), 1 for equal pictures; <see langword="null"/> when they cannot be compared.</returns>
    double? Measure(Slide slide, ReadOnlyMemory<byte> pagePng, RectangleF area, CancellationToken ct);
}
