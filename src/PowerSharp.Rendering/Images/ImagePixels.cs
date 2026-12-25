// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Images;

/// <summary>Reads the pixels of an image to measure it: a raster image is decoded, a vector image is drawn at a size that the caller chooses.</summary>
internal static class ImagePixels
{
    /// <summary>Reads the first frame of an image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="vectorSize">Gives the size in pixels at which a vector image is drawn, from its width divided by its height.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The pixels; the caller disposes them.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The image cannot be decoded.</exception>
    internal static RasterImage Read(PresentationImage image, Func<double, PixelSize> vectorSize, CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        switch (ImageSniffer.DetectFormat(data.Span))
        {
            case ImageFormat.Svg:
                PixelSize size = vectorSize(Aspect(image));
                return SvgFallbackRenderer.Draw(data, size.Width, size.Height, fonts: null, cancellationToken);
            case ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict:
                VectorImage vector = MetafileInterpreter.Interpret(data.Span, new MetafileOptions(), cancellationToken);
                return new ManagedRasterBackend().Rasterize(vector.Content, vectorSize(Aspect(image)), cancellationToken);
            default:
                return RasterImage.Decode(data.Span, new DecodeOptions(), cancellationToken);
        }
    }

    /// <summary>Gets the size with a given long side for an aspect ratio.</summary>
    /// <param name="aspect">The width divided by the height.</param>
    /// <param name="side">The long side in pixels.</param>
    /// <returns>The size, at least one pixel each way.</returns>
    internal static PixelSize WithLongSide(double aspect, int side)
    {
        return aspect >= 1
            ? new PixelSize(side, Math.Clamp((int)Math.Round(side / aspect), 1, side))
            : new PixelSize(Math.Clamp((int)Math.Round(side * aspect), 1, side), side);
    }

    private static double Aspect(PresentationImage image)
    {
        return image.NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0 ? (double)size.Width.Emu / size.Height.Emu : 1;
    }
}
