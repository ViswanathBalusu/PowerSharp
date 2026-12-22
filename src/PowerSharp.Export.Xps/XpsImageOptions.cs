// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Xps;

/// <summary>The image options of an XPS export (spec 28 section 3.3). They apply to images and raster islands, which this version does not write yet.</summary>
public sealed record XpsImageOptions
{
    /// <summary>Gets the JPEG quality, 1 to 100.</summary>
    public int JpegQuality { get; init; } = 95;

    /// <summary>Gets a value indicating whether JPEG images are copied as they are.</summary>
    public bool PassThroughJpeg { get; init; } = true;

    /// <summary>Gets the resolution in DPI that images are reduced to, 36 to 2400; <see langword="null"/> keeps them.</summary>
    public float? SufficientResolution { get; init; } = 300f;

    /// <summary>Gets a value indicating whether metafiles are written as PNG.</summary>
    public bool MetafilesAsPng { get; init; }

    /// <summary>Gets the resolution of rasterized metafiles, 72 to 1200 DPI.</summary>
    public float MetafileRasterDpi { get; init; } = 300f;

    /// <summary>Gets the resolution of raster islands, 72 to 1200 DPI.</summary>
    public float RasterIslandDpi { get; init; } = 300f;

    /// <summary>Checks the ranges.</summary>
    /// <exception cref="System.ArgumentException">A property is outside its range.</exception>
    public void Validate()
    {
        XpsExportOptions.Require(JpegQuality is >= 1 and <= 100, nameof(JpegQuality), "The JPEG quality is 1 to 100.");
        XpsExportOptions.Require(SufficientResolution is null or (>= 36f and <= 2400f), nameof(SufficientResolution), "The resolution is 36 to 2400 DPI.");
        XpsExportOptions.Require(MetafileRasterDpi is >= 72f and <= 1200f, nameof(MetafileRasterDpi), "The resolution is 72 to 1200 DPI.");
        XpsExportOptions.Require(RasterIslandDpi is >= 72f and <= 1200f, nameof(RasterIslandDpi), "The resolution is 72 to 1200 DPI.");
    }
}
