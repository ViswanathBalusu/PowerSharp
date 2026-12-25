// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Images;

/// <summary>The image processing service of this package, over the codecs of <c>PowerSharp.Imaging</c> (spec 14 section 3.3, IR-IMG-007). Decoding stays within the default image limits.</summary>
/// <param name="fonts">The fonts of the text of SVG images, or <see langword="null"/> for those of the system.</param>
internal sealed class ImageProcessingService(IFontProvider? fonts = null) : IImageProcessingService, ICroppingDownsampler
{
    public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(svg);
        return SvgFallbackRenderer.Render(svg.ReadAllBytes(), pixelWidth, pixelHeight, fonts, cancellationToken);
    }

    // A vector image is read; a raster image is decoded to the pixels of its first frame.
    public IReadOnlyList<(Rgba32 Color, double Fraction)> GetDominantColors(PresentationImage image, int count, CancellationToken cancellationToken)
    {
        return [.. image.GetDominantColors(count, cancellationToken).Select(static color => (color.Color, color.Fraction))];
    }

    // A vector image is read; a raster image is decoded to the pixels of its first frame.
    public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (ImageSniffer.DetectFormat(data.Span) == ImageFormat.Svg)
        {
            _ = SvgFallbackRenderer.Load(data, cancellationToken);
        }
        else if (ImageSniffer.DetectFormat(data.Span) is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict)
        {
            _ = Imaging.Metafiles.MetafileInterpreter.Interpret(data.Span, new Imaging.Metafiles.MetafileOptions(), cancellationToken);
        }
        else
        {
            using var image = RasterImage.Decode(data.Span, new DecodeOptions(), cancellationToken);
        }

        // Data of no format has thrown above.
        _ = ImageSniffer.TryIdentify(data.Span, out ImageInfo? info);
        return info!;
    }

    public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(data, cancellationToken);
        using RasterImage region = ImageGeometry.Crop(source, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height));
        return PictureCompressor.Encode(region, data.Span, options, cancellationToken);
    }

    public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(data, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelWidth, source.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixelHeight, source.Height);
        if (pixelWidth == source.Width && pixelHeight == source.Height)
        {
            // Only the format is to change (FR-IMG-137).
            return PictureCompressor.Encode(source, data.Span, options, cancellationToken);
        }

        using RasterImage smaller = Resampler.Resample(source, pixelWidth, pixelHeight, ResampleFilter.Lanczos3);
        return PictureCompressor.Encode(smaller, data.Span, options, cancellationToken);
    }

    public ReadOnlyMemory<byte> CropAndDownsample(PresentationImage image, ImagePixelRect visible, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        using RasterImage source = Decode(data, cancellationToken);
        using RasterImage region = ImageGeometry.Crop(source, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height));
        using RasterImage smaller = Resampler.Resample(region, pixelWidth, pixelHeight, ResampleFilter.Lanczos3);
        return PictureCompressor.Encode(smaller, data.Span, options, cancellationToken);
    }

    // A file that cannot be cut keeps to the way over the pixels, which says what is wrong with it.
    public (ReadOnlyMemory<byte> Data, ImagePixelRect Kept)? CropLossless(PresentationImage image, ImagePixelRect visible, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ReadOnlyMemory<byte> data = image.ReadAllBytes();
        if (ImageSniffer.DetectFormat(data.Span) != ImageFormat.Jpeg)
        {
            return null;
        }

        using var request = DecodeRequest.Create(new DecodeOptions(), cancellationToken);
        try
        {
            byte[]? cropped = JpegLosslessCrop.TryCrop(data.Span, new PixelRect(visible.X, visible.Y, visible.Width, visible.Height), request, out PixelRect kept);
            return kept.Width == 0 ? null : (cropped ?? data, new ImagePixelRect(kept.X, kept.Y, kept.Width, kept.Height));
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }

    public ulong? ComputeDifferenceHash(PresentationImage image, CancellationToken cancellationToken)
    {
        return image.GetPerceptualHash(cancellationToken);
    }

    public FocalPoint? EstimateSaliency(PresentationImage image, CancellationToken cancellationToken)
    {
        return AutoFocalPoint.Estimate(image, cancellationToken);
    }

    // The stored pixels, without applying the orientation of the file: the pictures of a presentation show them as they are stored.
    private static RasterImage Decode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        return RasterImage.Decode(data.Span, new DecodeOptions { Color = ColorConversion.KeepProfile }, cancellationToken);
    }
}
