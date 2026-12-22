// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Svg;

/// <summary>The image of a slide that an HTML export writes (spec 29 section 3.3, IR-SVG-005): SVG or a raster image.</summary>
#pragma warning disable CS0436 // every library compiles the attribute, and this one also sees the internals of PowerSharp
[ModelHierarchy]
#pragma warning restore CS0436
public abstract record SlideImageFormat
{
    private protected SlideImageFormat()
    {
    }

    /// <summary>Gets an SVG slide image.</summary>
    /// <param name="options">The options; <see langword="null"/> for <see cref="SvgExportOptions.Default"/>.</param>
    /// <returns>The format.</returns>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    public static SlideImageFormat Svg(SvgExportOptions? options = null)
    {
        SvgExportOptions effective = options ?? SvgExportOptions.Default;
        effective.Validate();
        return new SvgImage(effective);
    }

    /// <summary>Gets a raster slide image.</summary>
    /// <param name="scale">The scale of the slide size, 0.1 to 10.</param>
    /// <param name="format">The raster format.</param>
    /// <returns>The format.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scale is outside its range or the format is not defined.</exception>
    public static SlideImageFormat Bitmap(float scale = 1f, RasterFormat format = RasterFormat.Png)
    {
        if (!(scale >= 0.1f && scale <= 10f))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is 0.1 to 10.");
        }

        if (!Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The raster format is not defined.");
        }

        return new BitmapImage(scale, format);
    }

    /// <summary>An SVG slide image.</summary>
    public sealed record SvgImage : SlideImageFormat
    {
        internal SvgImage(SvgExportOptions options)
        {
            Options = options;
        }

        /// <summary>Gets the options of the SVG export.</summary>
        public SvgExportOptions Options { get; }
    }

    /// <summary>A raster slide image.</summary>
    public sealed record BitmapImage : SlideImageFormat
    {
        internal BitmapImage(float scale, RasterFormat format)
        {
            Scale = scale;
            Format = format;
        }

        /// <summary>Gets the scale of the slide size.</summary>
        public float Scale { get; }

        /// <summary>Gets the raster format.</summary>
        public RasterFormat Format { get; }
    }
}
