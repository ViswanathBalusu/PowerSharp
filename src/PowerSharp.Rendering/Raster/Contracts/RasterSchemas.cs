// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>What the schemas of the JSON of raster output say beyond the types: texts, ranges and defaults (T25.18.02, FR-RAS-400, FR-AIX-090).</summary>
internal static class RasterSchemas
{
    /// <summary>The name of the schema of <see cref="RasterOptions"/>.</summary>
    internal const string RasterOptionsName = "raster-options";

    /// <summary>The name of the schema of <see cref="TiffOptions"/>.</summary>
    internal const string TiffOptionsName = "tiff-options";

    /// <summary>The name of the schema of <see cref="RasterImageInfo"/>.</summary>
    internal const string ImageInfoName = "raster-image-info";

    private static readonly RasterOptions s_raster = new();
    private static readonly TiffOptions s_tiff = new();

    // The limit of the default options, which a host can lower or raise.
    private static readonly string s_side = string.Create(CultureInfo.InvariantCulture, $"\"minimum\": 1, \"maximum\": {RasterLimits.Default.MaxRenderDimension}");

    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        ArgumentNullException.ThrowIfNull(constraints);
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
            For<RasterOptionsContract>("width", "The width in pixels. With no height it follows from the page.", s_side),
            For<RasterOptionsContract>("height", "The height in pixels. With no width it follows from the page.", s_side),
            For<RasterOptionsContract>("scale", "Pixels per point, used without a width and a height.", "\"exclusiveMinimum\": 0"),
            For<RasterOptionsContract>("dpi", "Dots per inch, used without a width, a height and a scale.", "\"exclusiveMinimum\": 0", Number(s_raster.Dpi)),
            For<RasterOptionsContract>("maxLongEdge", "The longest side in pixels; a larger image is made smaller.", s_side),
            For<RasterOptionsContract>("preserveAspectRatio", "Whether a width and a height are a box that the page fits in; otherwise the page is stretched.", null, Boolean(s_raster.PreserveAspectRatio)),
            For<RasterOptionsContract>("format", "The file format; the name of the file gives it when it is left out.", null, Name(s_raster.Format)),
            For<RasterOptionsContract>("pixelFormat", "The pixel format. A file format that does not hold it gets the nearest one.", null, Name(s_raster.PixelFormat)),
            For<RasterOptionsContract>("background", "What is behind the page. color needs backgroundColor.", null, Name(s_raster.Background)),
            For<RasterOptionsContract>("backgroundColor", "The color behind the page."),
            For<RasterOptionsContract>("antialias", "Whether edges are smoothed.", null, Boolean(s_raster.Antialias)),
            For<RasterOptionsContract>("interpolationOverride", "The interpolation for every image; each keeps its own when it is left out."),
            For<RasterOptionsContract>("blackWhite", "How 1-bit output is made black and white.", null, Name(s_raster.BlackWhite)),
            For<RasterOptionsContract>("indexedDither", "How the colors of indexed output are dithered.", null, Name(s_raster.IndexedDither)),
            For<RasterOptionsContract>("simulation", "The color vision to simulate.", null, Name(s_raster.Simulation)),
            For<RasterOptionsContract>("jpegQuality", "The quality of JPEG and lossy WebP. WebP keeps every pixel when it is left out; any value below 100 makes it lossy, also the default of JPEG.", "\"minimum\": 1, \"maximum\": 100", Number(s_raster.JpegQuality)),
            For<RasterOptionsContract>("pngCompression", "How much time PNG compression takes for a smaller file.", null, Name(s_raster.PngCompression)),
            For<RasterOptionsContract>("tiffCompression", "The compression of TIFF. The CCITT ones need the pixel format indexed1.", null, Name(s_raster.TiffCompression)),
            For<RasterOptionsContract>("backend", "What draws the page.", null, Name(s_raster.Backend)),
            For<RasterColorContract>("r", "Red.", "\"minimum\": 0, \"maximum\": 1"),
            For<RasterColorContract>("g", "Green.", "\"minimum\": 0, \"maximum\": 1"),
            For<RasterColorContract>("b", "Blue.", "\"minimum\": 0, \"maximum\": 1"),
            For<RasterColorContract>("a", "The opacity.", "\"minimum\": 0, \"maximum\": 1", "1"),
            For<TiffOptionsContract>("raster", "The size, background and dithering of the pages."),
            For<TiffOptionsContract>("render", "What is on the pages."),
            For<TiffOptionsContract>("compression", "The compression; default is the best one for the pixel format.", null, Name(s_tiff.Compression)),
            For<TiffOptionsContract>("pixelFormat", "The pixel format of every page.", null, Name(s_tiff.PixelFormat)),
            For<TiffOptionsContract>("blackWhite", "How 1-bit pages are made black and white.", null, Name(s_tiff.BlackWhite)),
            For<TiffOptionsContract>("writePageNames", "Whether each page has the title of its slide as its name.", null, Boolean(s_tiff.WritePageNames)),
            For<RasterImageInfo>("width", "The width in pixels.", "\"minimum\": 1"),
            For<RasterImageInfo>("height", "The height in pixels.", "\"minimum\": 1"),
            For<RasterImageInfo>("dpi", "The dots per inch at which the page has its own size.", "\"exclusiveMinimum\": 0"),
            For<RasterImageInfo>("format", "The file format that the image was asked for."),
            For<RasterImageInfo>("pixelFormat", "The pixel format of the image."),
            For<RasterImageInfo>("backend", "What drew the page."),
            For<RasterImageInfo>("presentationVersion", "The version of the presentation that the image shows, or 0 for an image without one.", "\"minimum\": 0"),
            ]));
    }

    private static SchemaConstraint For<T>(string property, string text, string? range = null, string? @default = null)
    {
        string json = "{ " + (range is null ? string.Empty : range + ", ") + (@default is null ? string.Empty : "\"default\": " + @default + ", ")
            + "\"description\": \"" + JsonEncodedText.Encode(text) + "\" }";
        return new SchemaConstraint(typeof(T), property, json);
    }

    private static string Name<T>(T value)
        where T : struct, Enum
    {
        return "\"" + JsonNamingPolicy.CamelCase.ConvertName(value.ToString()) + "\"";
    }

    private static string Number(float value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Boolean(bool value)
    {
        return value ? "true" : "false";
    }
}
