// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf;

/// <summary>How pages, and the marks that no shape can show, become pictures (spec 31 section 7).</summary>
/// <param name="Dpi">The resolution in pixels for each inch of the slide.</param>
/// <param name="Format">The file format of pictures of whole pages. Pictures of single marks are always PNG, because they are transparent.</param>
/// <param name="JpegQuality">The quality of JPEG from 1 to 100.</param>
/// <param name="MaxPixels">The most pixels of a picture; a larger one gets a lower resolution.</param>
public sealed record PagePictureOptions(int Dpi = 150, PagePictureFormat Format = PagePictureFormat.Png, int JpegQuality = 85, long MaxPixels = 16_000_000)
{
    private const int MaxDpi = 2400;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option has a value that it cannot have.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Dpi, 1, nameof(Dpi));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Dpi, MaxDpi, nameof(Dpi));
        PdfImportOptions.RequireDefined(Format, nameof(Format));
        ArgumentOutOfRangeException.ThrowIfLessThan(JpegQuality, 1, nameof(JpegQuality));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(JpegQuality, 100, nameof(JpegQuality));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxPixels, 1, nameof(MaxPixels));
    }
}
