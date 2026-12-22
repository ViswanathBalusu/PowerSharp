// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster;

/// <summary>How a presentation is saved as a multi-page TIFF file (spec 25 section 3.3, T25.07.05).</summary>
/// <remarks>The record is immutable; change a copy with a <c>with</c> expression.</remarks>
public sealed record TiffOptions
{
    /// <summary>
    /// Gets the size, background and backend of the pages. The default is 96 dots per inch. Its format, pixel format, compression and
    /// black-and-white conversion are not used: the properties of this record decide them.
    /// </summary>
    public RasterOptions Raster { get; init; } = new() { Format = RasterFormat.Tiff, Dpi = 96f };

    /// <summary>Gets how the pages are built: the page layout, hidden slides and fonts.</summary>
    public RenderOptions Render { get; init; } = new();

    /// <summary>Gets the compression. <see cref="TiffOutputCompression.Default"/> is CCITT Group 4 for 1-bit pages and LZW for the others.</summary>
    public TiffOutputCompression Compression { get; init; } = TiffOutputCompression.Default;

    /// <summary>Gets the pixel format. A CCITT compression makes the pages <see cref="RasterPixelFormat.Indexed1"/> whatever this says, which <c>PS2507</c> reports.</summary>
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgb24;

    /// <summary>Gets the conversion to black and white of 1-bit pages.</summary>
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;

    /// <summary>Gets a value that tells whether each page carries the title of its slide as its name.</summary>
    public bool WritePageNames { get; init; } = true;

    /// <summary>Checks the options and gives the raster options of the pages.</summary>
    /// <exception cref="ArgumentException">An option is <see langword="null"/>, not defined or not valid.</exception>
    internal RasterOptions ToRasterOptions()
    {
        if (Raster is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(Raster));
        }

        if (Render is null)
        {
            throw new ArgumentException("The value must not be null.", nameof(Render));
        }

        RasterOptions raster = Raster with { Format = RasterFormat.Tiff, PixelFormat = PixelFormat, TiffCompression = Compression, BlackWhite = BlackWhite };
        raster.Validate();
        return raster;
    }
}
