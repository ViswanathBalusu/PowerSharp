// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>
/// A picture of a person as a model gets it: drawn new within the vision budget, never larger than it is, upright, and on white. So a model gets one of two known formats, and
/// nothing else that was in the file, such as the place where a photo was taken.
/// </summary>
internal static class AttachedImage
{
    private const string Jpeg = "image/jpeg";
    private const string Svg = "image/svg+xml";

    private static readonly Rgba32 s_paper = new(255, 255, 255, 255);

    /// <summary>Draws a picture for a model.</summary>
    /// <returns>The picture, or <see langword="null"/> when it is a drawing without a size.</returns>
    /// <exception cref="PowerSharpException">The picture cannot be read within the limits.</exception>
    internal static DataContent? Render(ReadOnlyMemory<byte> data, string mediaType, PresentationSessionOptions session, CancellationToken cancellationToken)
    {
        var limits = ImageLimits.From(session.Limits);
        using RasterImage? drawn = mediaType == Svg ? Draw(data, limits, cancellationToken) : Decode(data, limits, cancellationToken);
        if (drawn is null)
        {
            return null;
        }

        // Row by row into a new image: one that is made from another keeps its metadata.
        using var flat = RasterImage.Create(drawn.Width, drawn.Height, PixelFormat.Rgb24);
        for (int y = 0; y < flat.Height; y++)
        {
            AlphaFlatten.FlattenRow(drawn.GetRowSpan(y), drawn.PixelFormat, flat.GetRowSpan(y), PixelFormat.Rgb24, flat.Width, s_paper);
        }

        using var output = new MemoryStream();
        bool isPhoto = mediaType == Jpeg;
        flat.Encode(output, isPhoto ? new JpegEncoderOptions() : new PngEncoderOptions(), cancellationToken);
        return new DataContent(output.ToArray(), isPhoto ? Jpeg : "image/png");
    }

    /// <summary>Fits a size into the vision budget.</summary>
    internal static PixelSize Fit(double width, double height, bool canGrow)
    {
        var budget = new VisionRenderOptions();
        double scale = Math.Min(budget.MaxLongEdge / Math.Max(width, height), Math.Sqrt(budget.MaxPixels / (width * height)));
        if (!canGrow)
        {
            scale = Math.Min(scale, 1);
        }

        // The small addition keeps a whole number that the division made a little smaller.
        return new PixelSize(Side(width * scale), Side(height * scale));

        static int Side(double pixels)
        {
            return Math.Max(1, (int)(pixels + 1e-6));
        }
    }

    private static RasterImage Decode(ReadOnlyMemory<byte> data, ImageLimits limits, CancellationToken cancellationToken)
    {
        // Oriented before it is measured, because a turned photo has its long edge the other way.
        using var image = RasterImage.Decode(
            data.Span, new DecodeOptions { Limits = limits, ApplyOrientation = true, PreferredFormat = PixelFormat.Rgba32, TargetSize = Target() }, cancellationToken);
        PixelSize size = Fit(image.Width, image.Height, canGrow: false);
        return Resampler.Resample(image, size.Width, size.Height);
    }

    // A large JPEG is decoded at a part of its size.
    private static Size2I Target()
    {
        int edge = new VisionRenderOptions().MaxLongEdge;
        return new Size2I(edge, edge);
    }

    private static RasterImage? Draw(ReadOnlyMemory<byte> data, ImageLimits limits, CancellationToken cancellationToken)
    {
        VectorImage vector = SvgDocument.Load(data.Span, new SvgLoadOptions { Limits = limits }, cancellationToken).Interpret(new SvgInterpretOptions { Limits = limits }, cancellationToken);
        if (!(vector.Size.Width > 0 && vector.Size.Height > 0))
        {
            return null;
        }

        return new ManagedRasterBackend().Rasterize(vector.Content, Fit(vector.Size.Width, vector.Size.Height, canGrow: true), cancellationToken);
    }
}
