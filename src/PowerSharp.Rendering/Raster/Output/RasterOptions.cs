// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Contracts;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// How a page is rendered to an image: output size, resolution, format, background and colour post-processing (spec 25 section 3.3,
/// FR-RAS-280, T25.09.01).
/// </summary>
/// <remarks>
/// <para>
/// The size of the image is resolved in this order: <see cref="Width"/> and <see cref="Height"/>, one of them with the other from the aspect ratio of the page, <see cref="Scale"/>, and
/// <see cref="Dpi"/>. <see cref="MaxLongEdge"/> then reduces both sides, and each side is rounded to a whole pixel of at least 1. A size above
/// <see cref="RasterLimits.MaxRenderDimension"/> is reduced, which <c>PS2501</c> reports; one above <see cref="RasterLimits.MaxRenderPixels"/> is reduced or refused as the limit says.
/// </para>
/// <para>
/// Colours are blended as the W3C Recommendation Compositing and Blending Level 1 defines it, in sRGB. The vision simulation, the flattening of alpha and the conversion to
/// <see cref="PixelFormat"/> come after the page is drawn, in this order, and are the same for every backend (FR-RAS-305).
/// </para>
/// <para>The record is immutable; change a copy with a <c>with</c> expression.</para>
/// </remarks>
public sealed record RasterOptions
{
    private static readonly RasterOptions s_defaults = new();

    /// <summary>Gets the width in pixels, above 0, or <see langword="null"/> (the default) when it follows from the other options.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels, above 0, or <see langword="null"/> (the default) when it follows from the other options.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the pixels per point (1/72 inch), above 0, used when neither width nor height is given; <see langword="null"/> (the default) to use <see cref="Dpi"/>.</summary>
    public float? Scale { get; init; }

    /// <summary>Gets the resolution in dots per inch, above 0, used when no size or scale is given. The default is 96, which makes 4/3 pixels of a point.</summary>
    public float Dpi { get; init; } = 96f;

    /// <summary>Gets the largest number of pixels of the longer side, above 0, or <see langword="null"/> (the default) for no such cap. It only reduces an image and keeps its proportions.</summary>
    public int? MaxLongEdge { get; init; }

    /// <summary>Gets a value that tells whether the page keeps its aspect ratio when both width and height are given: it is then fitted inside them. The default is <see langword="true"/>; otherwise the page is stretched.</summary>
    public bool PreserveAspectRatio { get; init; } = true;

    /// <summary>
    /// Gets the file format. The default is PNG; <see cref="RenderedImage.Save(string)"/> takes the format from the extension of the path
    /// unless this property was set.
    /// </summary>
    public RasterFormat Format
    {
        get;
        init
        {
            field = value;
            IsFormatSet = true;
        }
    } = RasterFormat.Png;

    /// <summary>Gets the pixel format. The default is <see cref="RasterPixelFormat.Rgba32"/>. A file format that cannot hold it gets the nearest one that it can, which <c>PS2508</c> reports, or <c>PS2505</c> when alpha is lost.</summary>
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgba32;

    /// <summary>Gets what the page is drawn over. The default is <see cref="RasterBackground.Page"/>. An output without alpha is flattened onto the background colour, white when there is none.</summary>
    public RasterBackground Background { get; init; } = RasterBackground.Page;

    /// <summary>Gets the background colour, or <see langword="null"/> (the default); required when <see cref="Background"/> is <see cref="RasterBackground.Color"/>.</summary>
    public ColorF? BackgroundColor { get; init; }

    /// <summary>Gets a value that tells whether edges are antialiased. The default is <see langword="true"/>.</summary>
    public bool Antialias { get; init; } = true;

    /// <summary>Gets the interpolation that replaces that of every image, or <see langword="null"/> (the default) to keep each one's own.</summary>
    public ImageInterpolation? InterpolationOverride { get; init; }

    /// <summary>Gets the conversion to black and white of 1-bit output. The default is <see cref="BlackWhiteConversion.Auto"/>, which chooses by the content of the page.</summary>
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;

    /// <summary>Gets the dithering of <see cref="RasterPixelFormat.Indexed4"/> and <see cref="RasterPixelFormat.Indexed8"/> output. The default is <see cref="DitherKind.FloydSteinberg"/>.</summary>
    public DitherKind IndexedDither { get; init; } = DitherKind.FloydSteinberg;

    /// <summary>Gets the vision simulation. The default is <see cref="VisionSimulation.None"/>.</summary>
    public VisionSimulation Simulation { get; init; } = VisionSimulation.None;

    /// <summary>
    /// Gets the quality of JPEG and of lossy WebP, 1 to 100. The default is 90, which is for JPEG only: WebP keeps every pixel unless this property was set to a
    /// value below 100.
    /// </summary>
    /// <remarks>JPEG (ITU-T T.81) has no alpha channel, so transparent pixels are flattened, which <c>PS2505</c> reports. From a quality of 90 on, colour keeps the full resolution (4:4:4); below, it has half of it in both directions (4:2:0).</remarks>
    public int JpegQuality
    {
        get;
        init
        {
            field = value;
            IsJpegQualitySet = true;
        }
    } = 90;

    /// <summary>Gets the effort of the deflate compression of PNG files (W3C PNG Specification, Third Edition). The default is <see cref="CompressionLevel.Optimal"/>; it changes the size of the file and never the pixels.</summary>
    public CompressionLevel PngCompression { get; init; } = CompressionLevel.Optimal;

    /// <summary>Gets the TIFF compression. The default is <see cref="TiffOutputCompression.Default"/>. A CCITT compression makes a 1-bit image, which <c>PS2507</c> reports.</summary>
    public TiffOutputCompression TiffCompression { get; init; } = TiffOutputCompression.Default;

    /// <summary>Gets the raster backend. The default is <see cref="RasterBackendKind.Auto"/>, which is the managed one unless <see cref="RasterBackendOptions.Backends"/> has the factory of the native one.</summary>
    public RasterBackendKind Backend { get; init; } = RasterBackendKind.Auto;

    /// <summary>
    /// Gets the limits, diagnostics and backends of the render, or <see langword="null"/> for <see cref="RasterBackendOptions.Default"/>. It holds
    /// objects of the calling program and is not part of the JSON form.
    /// </summary>
    [JsonIgnore]
    public RasterBackendOptions? BackendOptions { get; init; }

    // The part of the page to render, in points; null is the whole page. Crops for vision models use it (FR-AIX-173).
    internal RectangleF? Region { get; init; }

    /// <summary>Gets a value that tells whether <see cref="Format"/> was assigned, here or in the options that this is a copy of.</summary>
    internal bool IsFormatSet { get; private init; }

    /// <summary>Gets a value that tells whether <see cref="JpegQuality"/> was assigned, here or in the options that this is a copy of (FR-RAS-328).</summary>
    internal bool IsJpegQualitySet { get; private init; }

    /// <summary>Reads options from JSON with camelCase names; a missing member keeps its default and unknown members are refused (FR-RAS-400).</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not JSON of such options.</exception>
    public static RasterOptions FromJson(string json)
    {
        return RasterJson.Read(json, RasterJsonContext.Default.RasterOptionsContract, static contract => contract.ToOptions(s_defaults));
    }

    /// <summary>Returns the options as compact JSON without the members that have their default; equal options give the same text.</summary>
    /// <remarks><see cref="BackendOptions"/> holds objects of the calling program and is left out.</remarks>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(RasterOptionsContract.From(this, s_defaults), RasterJsonContext.Default.RasterOptionsContract);
    }

    /// <summary>Checks the values.</summary>
    /// <exception cref="ArgumentException">A value is invalid; the parameter name is that of the property.</exception>
    public void Validate()
    {
        RequirePositive(Width, nameof(Width));
        RequirePositive(Height, nameof(Height));
        RequirePositive(MaxLongEdge, nameof(MaxLongEdge));
        if (Scale is { } scale)
        {
            RequirePositive(scale, nameof(Scale));
        }

        RequirePositive(Dpi, nameof(Dpi));
        if (JpegQuality is < 1 or > 100)
        {
            throw new ArgumentException(FormattableString.Invariant($"The value must be 1 to 100, but is {JpegQuality}."), nameof(JpegQuality));
        }

        RequireDefined(Format, nameof(Format));
        RequireDefined(PixelFormat, nameof(PixelFormat));
        RequireDefined(Background, nameof(Background));
        RequireDefined(InterpolationOverride ?? ImageInterpolation.Bilinear, nameof(InterpolationOverride));
        RequireDefined(BlackWhite, nameof(BlackWhite));
        RequireDefined(IndexedDither, nameof(IndexedDither));
        RequireDefined(Simulation, nameof(Simulation));
        RequireDefined(PngCompression, nameof(PngCompression));
        RequireDefined(TiffCompression, nameof(TiffCompression));
        RequireDefined(Backend, nameof(Backend));
        if (Background == RasterBackground.Color && BackgroundColor is null)
        {
            throw new ArgumentException("A colour background needs a background colour.", nameof(BackgroundColor));
        }

        BackendOptions?.Validate();
    }

    private static void RequirePositive(int? value, string name)
    {
        if (value is { } number && number <= 0)
        {
            throw new ArgumentException(FormattableString.Invariant($"The value must be positive, but is {number}."), name);
        }
    }

    private static void RequirePositive(float value, string name)
    {
        // Written so that NaN fails: every comparison with NaN is false.
        if (!(value > 0f && value < float.PositiveInfinity))
        {
            throw new ArgumentException(FormattableString.Invariant($"The value must be positive and finite, but is {value}."), name);
        }
    }

    private static void RequireDefined<T>(T value, string name)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentException("The value is not defined.", name);
        }
    }
}
