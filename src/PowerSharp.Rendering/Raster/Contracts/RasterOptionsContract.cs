// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json.Serialization;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>
/// The JSON form of <see cref="RasterOptions"/> (FR-RAS-400). A member that is missing keeps its default, and members with their default are not written.
/// <see cref="RasterOptions.BackendOptions"/> holds objects of the calling program and has no member here.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RasterOptionsContract
{
    public int? Width { get; set; }

    public int? Height { get; set; }

    public float? Scale { get; set; }

    public float? Dpi { get; set; }

    public int? MaxLongEdge { get; set; }

    public bool? PreserveAspectRatio { get; set; }

    public RasterFormat? Format { get; set; }

    public RasterPixelFormat? PixelFormat { get; set; }

    public RasterBackground? Background { get; set; }

    public RasterColorContract? BackgroundColor { get; set; }

    public bool? Antialias { get; set; }

    public ImageInterpolation? InterpolationOverride { get; set; }

    public BlackWhiteConversion? BlackWhite { get; set; }

    public DitherKind? IndexedDither { get; set; }

    public VisionSimulation? Simulation { get; set; }

    public int? JpegQuality { get; set; }

    public CompressionLevel? PngCompression { get; set; }

    public TiffOutputCompression? TiffCompression { get; set; }

    public RasterBackendKind? Backend { get; set; }

    /// <summary>Makes the contract of options.</summary>
    /// <param name="options">The options.</param>
    /// <param name="defaults">What a missing member means.</param>
    internal static RasterOptionsContract From(RasterOptions options, RasterOptions defaults)
    {
        return new RasterOptionsContract
        {
            Width = options.Width,
            Height = options.Height,
            Scale = options.Scale,
            Dpi = ContractValues.Set(options.Dpi, defaults.Dpi),
            MaxLongEdge = options.MaxLongEdge,
            PreserveAspectRatio = ContractValues.Set(options.PreserveAspectRatio, defaults.PreserveAspectRatio),

            // The path of a file gives the format unless it was set, also to its default.
            Format = options.IsFormatSet && !(defaults.IsFormatSet && defaults.Format == options.Format) ? options.Format : null,
            PixelFormat = ContractValues.Set(options.PixelFormat, defaults.PixelFormat),
            Background = ContractValues.Set(options.Background, defaults.Background),
            BackgroundColor = options.BackgroundColor is { } color ? new RasterColorContract { R = color.R, G = color.G, B = color.B, A = color.A } : null,
            Antialias = ContractValues.Set(options.Antialias, defaults.Antialias),
            InterpolationOverride = options.InterpolationOverride,
            BlackWhite = ContractValues.Set(options.BlackWhite, defaults.BlackWhite),
            IndexedDither = ContractValues.Set(options.IndexedDither, defaults.IndexedDither),
            Simulation = ContractValues.Set(options.Simulation, defaults.Simulation),

            // A quality that was set makes WebP lossy, also when it is the default of JPEG.
            JpegQuality = options.IsJpegQualitySet && !(defaults.IsJpegQualitySet && defaults.JpegQuality == options.JpegQuality) ? options.JpegQuality : null,
            PngCompression = ContractValues.Set(options.PngCompression, defaults.PngCompression),
            TiffCompression = ContractValues.Set(options.TiffCompression, defaults.TiffCompression),
            Backend = ContractValues.Set(options.Backend, defaults.Backend),
        };
    }

    /// <summary>Makes the options of the contract.</summary>
    /// <param name="defaults">What a missing member means.</param>
    internal RasterOptions ToOptions(RasterOptions defaults)
    {
        RasterOptions options = defaults with
        {
            Width = Width ?? defaults.Width,
            Height = Height ?? defaults.Height,
            Scale = Scale ?? defaults.Scale,
            Dpi = Dpi ?? defaults.Dpi,
            MaxLongEdge = MaxLongEdge ?? defaults.MaxLongEdge,
            PreserveAspectRatio = PreserveAspectRatio ?? defaults.PreserveAspectRatio,
            PixelFormat = PixelFormat ?? defaults.PixelFormat,
            Background = Background ?? defaults.Background,
            BackgroundColor = BackgroundColor is { } color ? new ColorF(color.R, color.G, color.B, color.A ?? 1) : defaults.BackgroundColor,
            Antialias = Antialias ?? defaults.Antialias,
            InterpolationOverride = InterpolationOverride ?? defaults.InterpolationOverride,
            BlackWhite = BlackWhite ?? defaults.BlackWhite,
            IndexedDither = IndexedDither ?? defaults.IndexedDither,
            Simulation = Simulation ?? defaults.Simulation,
            PngCompression = PngCompression ?? defaults.PngCompression,
            TiffCompression = TiffCompression ?? defaults.TiffCompression,
            Backend = Backend ?? defaults.Backend,
        };
        options = Format is { } format ? options with { Format = format } : options;
        return JpegQuality is { } quality ? options with { JpegQuality = quality } : options;
    }
}

/// <summary>A color with components from 0 to 1.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RasterColorContract
{
    [JsonRequired]
    public float R { get; set; }

    [JsonRequired]
    public float G { get; set; }

    [JsonRequired]
    public float B { get; set; }

    /// <summary>Gets or sets the opacity; a color without one is opaque.</summary>
    public float? A { get; set; }
}

internal static class ContractValues
{
    /// <summary>Gets a value to write, or <see langword="null"/> for the default.</summary>
    internal static T? Set<T>(T value, T @default)
        where T : struct
    {
        return System.Collections.Generic.EqualityComparer<T>.Default.Equals(value, @default) ? null : value;
    }
}
