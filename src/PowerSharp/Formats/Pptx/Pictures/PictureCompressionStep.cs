// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>What a save writes in place of an image that it recompressed.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="Format">Its format.</param>
/// <param name="State">The compression state of the blips that use it (<c>cstate</c>, FR-IMG-077).</param>
internal sealed record RecompressedImage(ReadOnlyMemory<byte> Data, ImageFormat Format, BlipCompression State);

/// <summary>
/// The save-time step of <see cref="PptxSaveOptions.PictureCompression"/> (spec 14 section 6.5, FR-IMG-132, FR-IMG-136): it asks the image processing service of <see cref="SaveOptions.Layout"/> for
/// smaller versions of the pictures that are shown smaller than their pixels need. <see cref="ImagePartWriter"/> writes the results; the presentation keeps its images.
/// </summary>
/// <remarks>
/// <para>
/// <b>When it does nothing.</b> Without <see cref="PptxSaveOptions.PictureCompression"/> no image is recompressed, whatever <see cref="ImageSettings.AutoCompressPictures"/> says (FR-IMG-132). Without the
/// service every image is written as it is and PS1420 is reported once (FR-IMG-136, IR-IMG-007).
/// </para>
/// <para>
/// <b>Which images.</b> The required size is the one of spec 14 section 6.5.1 over all pictures that show the image. An image is left as it is when it has a use whose displayed size is not known here: a
/// fill or a background, a tiled picture or one whose fill rectangle is not the frame, a picture in a group, a picture without an extent of its own, preserved content, and the original of an image layer.
/// Vector images, animations and images of several pages are left too (FR-IMG-134). The service is called once for each image that is scaled.
/// </para>
/// <para>
/// <b>Cropped areas.</b> <see cref="PictureCompressionOptions.DeleteCroppedAreas"/> has no effect yet: the crop of a picture is part of the model, which a save does not change, so removing the hidden pixels
/// needs a crop that differs between the model and the file (T14.17.02). The crop counts for the required size.
/// </para>
/// </remarks>
internal static class PictureCompressionStep
{
    /// <summary>Recompresses the pictures of a presentation for a save.</summary>
    /// <param name="presentation">The presentation that is about to be written. It is not changed.</param>
    /// <param name="options">The options of the save, validated by the caller.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>The images that the save writes in place of others; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The service gave something that is not an image.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyDictionary<PresentationImage, RecompressedImage> Run(Presentation presentation, SaveOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (options.Pptx.PictureCompression is not { } compression)
        {
            return ImmutableDictionary<PresentationImage, RecompressedImage>.Empty;
        }

        if (options.Layout.Images is not { } service)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.PictureCompressionSkipped);
            return ImmutableDictionary<PresentationImage, RecompressedImage>.Empty;
        }

        int ppi = compression.GetTargetPpi(presentation.ImageSettings);
        BlipCompression state = GetState(ppi);
        var recode = new RecodeOptions(compression.JpegQuality, compression.ConvertUncompressedToPng);
        var results = new Dictionary<PresentationImage, RecompressedImage>();
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        foreach ((PresentationImage image, (long Width, long Height) required) in ListRequired(presentation, ppi))
        {
            checkpoint.Check();
            if (!IsScalable(image.Info) || GetTarget(image.Info, required, compression.ThresholdFactor) is not { } target)
            {
                continue;
            }

            ReadOnlyMemory<byte> data = service.Downsample(image, target.Width, target.Height, recode, scope.Cancellation);
            ImageFormat format = ImageSniffer.DetectFormat(data.Span);
            if (format == ImageFormat.Unknown)
            {
                throw new InvalidOperationException("The image processing service of SaveOptions.Layout.Images gave data that is not an image.");
            }

            results.Add(image, new RecompressedImage(data, format, state));
        }

        return results;
    }

    /// <summary>Gets the compression state of a target resolution (spec 14 section 6.5.3): the nearest of the states, the higher one at equal distance.</summary>
    /// <param name="ppi">The target in pixels per inch.</param>
    /// <returns>The state.</returns>
    internal static BlipCompression GetState(int ppi)
    {
        // Between 330, 220, 150 and 96: the midpoints are 275, 185 and 123.
        return ppi switch
        {
            >= 275 => BlipCompression.HighQualityPrint,
            >= 185 => BlipCompression.Print,
            >= 123 => BlipCompression.Screen,
            _ => BlipCompression.Email,
        };
    }

    // The pixels that each image needs, in document order: the most that a picture that shows it needs (spec 14 section 6.5.1). An image with a use of unknown size is left out.
    private static List<(PresentationImage Image, (long Width, long Height) Required)> ListRequired(Presentation presentation, int ppi)
    {
        var order = new List<PresentationImage>();
        var required = new Dictionary<PresentationImage, (long Width, long Height)?>();
        foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
        {
            (long Width, long Height)? size = GetRequired(usage, image, presentation, ppi);
            if (!required.TryGetValue(image, out (long Width, long Height)? known))
            {
                order.Add(image);
                required.Add(image, size);
            }
            else if (known is { } most)
            {
                required[image] = size is { } own ? (Math.Max(most.Width, own.Width), Math.Max(most.Height, own.Height)) : null;
            }
        }

        var sizes = new List<(PresentationImage Image, (long Width, long Height) Required)>();
        foreach (PresentationImage image in order)
        {
            if (required[image] is { } size)
            {
                sizes.Add((image, size));
            }
        }

        return sizes;
    }

    private static (long Width, long Height)? GetRequired(ImageUsage usage, PresentationImage image, Presentation presentation, int ppi)
    {
        if (usage is not { Kind: ImageUsageKind.Picture, Role: ImageUsageRole.Image, Node: PictureFrame frame }
            || frame.FrameExtent is not { } extent
            || frame.ParentGroup is not null
            || frame.Fill.Mode is TileMode
            || (frame.Fill.Mode is StretchMode { FillRect: { } fillRect } && fillRect != RelativeRect.None)
            || frame.Fill.Blip.Image is not { } shown
            || !ReferenceEquals(presentation.Images.FindForUse(shown), image))
        {
            return null;
        }

        RelativeRect crop = frame.Fill.SourceRect ?? RelativeRect.None;
        return GetPixels(extent.Width, crop.Left, crop.Right, ppi) is { } width && GetPixels(extent.Height, crop.Top, crop.Bottom, ppi) is { } height ? (width, height) : null;
    }

    // ceil(ppi * inches / visible fraction), without rounding errors; null when the crop leaves nothing visible.
    private static long? GetPixels(Length size, Ratio near, Ratio far, int ppi)
    {
        long visible = Ratio.UnitsPerWhole - (long)near.Units - far.Units;
        if (visible <= 0 || size.Emu <= 0)
        {
            return null;
        }

        Int128 numerator = (Int128)ppi * size.Emu * Ratio.UnitsPerWhole;
        Int128 denominator = (Int128)Length.EmuPerInch * visible;
        return (long)Int128.Min((numerator + denominator - 1) / denominator, long.MaxValue);
    }

    // FR-IMG-134: vector images and animations are never changed; the pages of a TIFF and the entries of an icon would be lost.
    private static bool IsScalable(ImageInfo info)
    {
        return info.Format is ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Bmp or ImageFormat.Dib or ImageFormat.Tiff or ImageFormat.Gif or ImageFormat.WebP or ImageFormat.Avif or ImageFormat.JpegXl or ImageFormat.Heic or ImageFormat.JpegXr
            && info is { PixelWidth: > 0, PixelHeight: > 0, IsAnimated: false, FrameCount: <= 1 };
    }

    // ceil(s * w) by ceil(s * h) with s the larger of the two ratios of required to stored pixels, when s times the threshold factor is below 1 (spec 14 section 6.5.1).
    private static (int Width, int Height)? GetTarget(ImageInfo info, (long Width, long Height) required, double threshold)
    {
        bool byWidth = (Int128)required.Width * info.PixelHeight >= (Int128)required.Height * info.PixelWidth;
        (long numerator, long denominator) = byWidth ? (required.Width, info.PixelWidth) : (required.Height, (long)info.PixelHeight);
        return numerator < denominator && (double)numerator / denominator * threshold < 1.0
            ? (Scale(info.PixelWidth, numerator, denominator), Scale(info.PixelHeight, numerator, denominator))
            : null;
    }

    private static int Scale(int pixels, long numerator, long denominator)
    {
        return (int)(((Int128)pixels * numerator + denominator - 1) / denominator);
    }
}
