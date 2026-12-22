// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Images;

/// <summary>The raster picture of an SVG image for applications without SVG support (spec 14 section 6.2.5, FR-IMG-092), drawn by the managed backend on a transparent background.</summary>
internal static class SvgFallbackRenderer
{
    private const int MaxSide = 4096;

    /// <summary>Reads an SVG image.</summary>
    /// <param name="data">The bytes, plain or compressed.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The document.</returns>
    internal static SvgDocument Load(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        return SvgDocument.Load(data.Span, new SvgLoadOptions(), cancellationToken);
    }

    /// <summary>Draws an SVG image at a size in pixels.</summary>
    /// <param name="data">The SVG image.</param>
    /// <param name="pixelWidth">The width, 1 to 4096.</param>
    /// <param name="pixelHeight">The height, 1 to 4096.</param>
    /// <param name="fonts">The fonts of text, or <see langword="null"/> for those of the system.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>A PNG image.</returns>
    internal static byte[] Render(ReadOnlyMemory<byte> data, int pixelWidth, int pixelHeight, IFontProvider? fonts, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelWidth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelWidth, MaxSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixelHeight, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelHeight, MaxSide);
        using RasterImage drawn = Draw(data, pixelWidth, pixelHeight, fonts, cancellationToken);
        using RasterImage straight = PixelConverter.Convert(drawn, PixelFormat.Rgba32);
        using var output = new MemoryStream();
        straight.Encode(output, new PngEncoderOptions(), cancellationToken);
        return output.ToArray();
    }

    /// <summary>Draws an SVG image at a size in pixels, as premultiplied pixels.</summary>
    /// <param name="data">The SVG image.</param>
    /// <param name="pixelWidth">The width.</param>
    /// <param name="pixelHeight">The height.</param>
    /// <param name="fonts">The fonts of text, or <see langword="null"/> for those of the system.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The picture, which the caller disposes.</returns>
    internal static RasterImage Draw(ReadOnlyMemory<byte> data, int pixelWidth, int pixelHeight, IFontProvider? fonts, CancellationToken cancellationToken)
    {
        SvgDocument document = Load(data, cancellationToken);
        VectorImage vector = document.Interpret(new SvgInterpretOptions { Fonts = fonts ?? PowerSharpTextDefaults.FontProvider }, cancellationToken);
        return new ManagedRasterBackend().Rasterize(vector.Content, new PixelSize(pixelWidth, pixelHeight), cancellationToken);
    }
}
