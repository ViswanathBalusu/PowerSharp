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
public sealed record RasterOptions
{
    private static readonly RasterOptions s_defaults = new();

    /// <summary>Gets the width in pixels.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the pixels per point, used when neither width nor height is given.</summary>
    public float? Scale { get; init; }

    /// <summary>Gets the dots per inch, used when no size or scale is given.</summary>
    public float Dpi { get; init; } = 96f;

    /// <summary>Gets the largest number of pixels of the longer side.</summary>
    public int? MaxLongEdge { get; init; }

    /// <summary>Gets a value that tells whether the page keeps its aspect ratio when both width and height are given.</summary>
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

    /// <summary>Gets the pixel format.</summary>
    public RasterPixelFormat PixelFormat { get; init; } = RasterPixelFormat.Rgba32;

    /// <summary>Gets what the page is drawn over.</summary>
    public RasterBackground Background { get; init; } = RasterBackground.Page;

    /// <summary>Gets the background colour; required when <see cref="Background"/> is <see cref="RasterBackground.Color"/>.</summary>
    public ColorF? BackgroundColor { get; init; }

    /// <summary>Gets a value that tells whether edges are antialiased.</summary>
    public bool Antialias { get; init; } = true;

    /// <summary>Gets the interpolation that replaces that of every image, or <see langword="null"/> to keep each one's own.</summary>
    public ImageInterpolation? InterpolationOverride { get; init; }

    /// <summary>Gets the conversion to black and white of 1-bit output.</summary>
    public BlackWhiteConversion BlackWhite { get; init; } = BlackWhiteConversion.Auto;

    /// <summary>Gets the dithering of indexed output.</summary>
    public DitherKind IndexedDither { get; init; } = DitherKind.FloydSteinberg;

    /// <summary>Gets the vision simulation.</summary>
    public VisionSimulation Simulation { get; init; } = VisionSimulation.None;

    /// <summary>
    /// Gets the quality of JPEG and of lossy WebP, 1 to 100. The default is 90, which is for JPEG only: WebP keeps every pixel unless this property was set to a
    /// value below 100.
    /// </summary>
    public int JpegQuality
    {
        get;
        init
        {
            field = value;
            IsJpegQualitySet = true;
        }
    } = 90;

    /// <summary>Gets the PNG compression level.</summary>
    public CompressionLevel PngCompression { get; init; } = CompressionLevel.Optimal;

    /// <summary>Gets the TIFF compression.</summary>
    public TiffOutputCompression TiffCompression { get; init; } = TiffOutputCompression.Default;

    /// <summary>Gets the raster backend.</summary>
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
