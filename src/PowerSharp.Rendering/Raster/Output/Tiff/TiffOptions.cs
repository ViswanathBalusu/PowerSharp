// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.Rendering.Raster.Contracts;

namespace PowerSharp.Rendering.Raster;

/// <summary>How a presentation is saved as a multi-page TIFF file (spec 25 section 3.3, T25.07.05).</summary>
/// <remarks>
/// The file follows TIFF 6.0: one image file directory for each page, with its size, its resolution in dots per inch and its page number. The record is immutable; change a copy with a
/// <c>with</c> expression.
/// </remarks>
public sealed record TiffOptions
{
    /// <summary>
    /// Gets the size, background and backend of the pages. The default is 96 dots per inch. Its format, pixel format, compression and
    /// black-and-white conversion are not used: the properties of this record decide them.
    /// </summary>
    public RasterOptions Raster { get; init; } = new() { Format = RasterFormat.Tiff, Dpi = 96f };

    /// <summary>Gets how the pages are built: the page layout, hidden slides and fonts. The default is one page for each visible slide.</summary>
    public RenderOptions Render { get; init; } = new();

    /// <summary>Gets the compression. <see cref="TiffOutputCompression.Default"/> is CCITT Group 4 for 1-bit pages and LZW for the others.</summary>
    public TiffOutputCompression Compression { get; init; } = TiffOutputCompression.Default;

    /// <summary>Gets the pixel format. The default is <see cref="RasterPixelFormat.Rgb24"/>. A CCITT compression makes the pages <see cref="RasterPixelFormat.Indexed1"/> whatever this says, which <c>PS2507</c> reports.</summary>
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgb24;

    /// <summary>Gets the conversion to black and white of 1-bit pages. The default is <see cref="BlackWhiteConversion.Auto"/>, which chooses for each page.</summary>
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;

    /// <summary>Gets a value that tells whether each page carries the title of its slide as its name (the <c>PageName</c> tag). The default is <see langword="true"/>.</summary>
    public bool WritePageNames { get; init; } = true;

    /// <summary>Reads options from JSON with camelCase names; a missing member keeps its default and unknown members are refused (FR-RAS-400).</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not JSON of such options.</exception>
    public static TiffOptions FromJson(string json)
    {
        return RasterJson.Read(json, RasterJsonContext.Default.TiffOptionsContract, static contract => contract.ToOptions());
    }

    /// <summary>Returns the options as compact JSON without the members that have their default; equal options give the same text.</summary>
    /// <remarks>Of <see cref="Render"/> the page layout, the hidden slides, the color mode and ink are written. Its other members, such as fonts, resolvers and overlays, and <see cref="RasterOptions.BackendOptions"/> belong to the calling program.</remarks>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(TiffOptionsContract.From(this), RasterJsonContext.Default.TiffOptionsContract);
    }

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
