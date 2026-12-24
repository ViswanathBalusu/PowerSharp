// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures.Compression;

/// <summary>Another image for one that a compression changed.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="Format">Its format.</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
internal sealed record NewImage(ReadOnlyMemory<byte> Data, ImageFormat Format, int Width, int Height);

/// <summary>A frame that gets an image of only its visible region.</summary>
/// <param name="Frame">The frame.</param>
/// <param name="Image">The new image.</param>
/// <param name="SourceRect">The crop of the new image.</param>
internal sealed record CroppedFrame(PictureFrame Frame, NewImage Image, RelativeRect? SourceRect);

/// <summary>What a compression does with one image.</summary>
/// <param name="Source">The image.</param>
/// <param name="Replacement">The image that takes its place wherever it is used and not cropped away, or <see langword="null"/> when it stays.</param>
/// <param name="Cropped">The frames that get their own cropped images.</param>
internal sealed record ImageChange(PresentationImage Source, NewImage? Replacement, IReadOnlyList<CroppedFrame> Cropped);

/// <summary>
/// The one computation of picture compression (spec 14 section 6.5, FR-IMG-130 to FR-IMG-136) that <c>CompressImages</c> applies to the model and a save applies to
/// its output. It changes nothing.
/// </summary>
/// <remarks>
/// A change is made only when the file gets smaller by it: an image that a use outside the frames at hand shows stays, an image is scaled to the most pixels that any
/// of its uses needs, and cropped pixels are deleted only when the new images together are smaller than what they replace.
/// </remarks>
internal static class CompressionPlanner
{
    /// <summary>Plans a compression.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, validated by the caller.</param>
    /// <param name="service">The image processing service.</param>
    /// <param name="scope">The slides, groups and pictures to compress, or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <param name="cropsKept">Receives the pictures whose cropped areas stay because cropped copies would not make the file smaller.</param>
    /// <returns>The changes, in the order in which the images are first used.</returns>
    /// <exception cref="InvalidOperationException">The service gave something that is not an image.</exception>
    internal static IReadOnlyList<ImageChange> Plan(
        Presentation presentation,
        PictureCompressionOptions options,
        IImageProcessingService service,
        IReadOnlyCollection<ModelNode>? scope,
        CancellationToken cancellationToken,
        List<PictureFrame>? cropsKept = null)
    {
        int ppi = options.GetTargetPpi(presentation.ImageSettings);
        var recode = new RecodeOptions(options.JpegQuality, options.ConvertUncompressedToPng) { ContentAware = options.ContentAware };
        HashSet<ModelNode>? included = scope is null ? null : new HashSet<ModelNode>(scope, ReferenceEqualityComparer.Instance);
        var order = new List<PresentationImage>();
        var uses = new Dictionary<PresentationImage, List<ImageUsage>>();
        foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
        {
            if (!uses.TryGetValue(image, out List<ImageUsage>? list))
            {
                order.Add(image);
                uses.Add(image, list = []);
            }

            list.Add(usage);
        }

        var changes = new List<ImageChange>();
        foreach (PresentationImage image in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsScalable(image.Info))
            {
                continue;
            }

            try
            {
                if (PlanImage(presentation, image, uses[image], included, options, ppi, recode, service, cropsKept, cancellationToken) is { } change)
                {
                    changes.Add(change);
                }
            }
            catch (PowerSharpException)
            {
                // A damaged picture and one above the limits of the decoder stay as they are.
            }
        }

        return changes;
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

    /// <summary>Applies the changes of a plan to the model, as one change.</summary>
    /// <param name="presentation">The presentation that the plan was made for.</param>
    /// <param name="changes">The plan.</param>
    /// <param name="state">The compression state of the blips that get a new image.</param>
    internal static void Apply(Presentation presentation, IReadOnlyList<ImageChange> changes, BlipCompression state)
    {
        if (changes.Count == 0)
        {
            return;
        }

        PresentationVersion stamp = presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            foreach (ImageChange change in changes)
            {
                // The cropped frames leave the image first, so that the replacement does not reach them.
                foreach (CroppedFrame cropped in change.Cropped)
                {
                    PresentationImage smaller = presentation.Images.Add(cropped.Image.Data);
                    PictureFill fill = cropped.Frame.Fill;
                    cropped.Frame.Fill = fill with { Blip = fill.Blip with { Image = smaller.Reference, Compression = state }, SourceRect = cropped.SourceRect };
                }

                if (change.Replacement is { } replacement)
                {
                    var frames = new List<PictureFrame>();
                    foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
                    {
                        if (ReferenceEquals(image, change.Source) && usage.Node is PictureFrame frame)
                        {
                            frames.Add(frame);
                        }
                    }

                    presentation.Images.ReplaceEverywhere(change.Source, presentation.Images.Add(replacement.Data));
                    foreach (PictureFrame frame in frames)
                    {
                        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { Compression = state } };
                    }
                }
            }
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
        }
    }

    // FR-IMG-134: vector images and animations are never changed, and the pages of a TIFF and the entries of an icon would be lost. Formats without an encoder cannot keep
    // their format (FR-IMG-135), and CMYK and HDR pictures would lose their colours.
    internal static bool IsScalable(ImageInfo info)
    {
        return info.Format is ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Bmp or ImageFormat.Dib or ImageFormat.Tiff or ImageFormat.Gif or ImageFormat.WebP
            && info is { PixelWidth: > 0, PixelHeight: > 0, IsAnimated: false, FrameCount: <= 1, IsHdr: false }
            && info.ColorType is not (ImageColorType.Cmyk or ImageColorType.Ycck);
    }

    private static ImageChange? PlanImage(
        Presentation presentation,
        PresentationImage image,
        List<ImageUsage> usages,
        HashSet<ModelNode>? included,
        PictureCompressionOptions options,
        int ppi,
        RecodeOptions recode,
        IImageProcessingService service,
        List<PictureFrame>? cropsKept,
        CancellationToken cancellationToken)
    {
        // The frames that show the image; null stands for any other use, whose size is not known here.
        var frames = new List<PictureFrame?>(usages.Count);
        bool all = true;
        bool any = false;
        foreach (ImageUsage usage in usages)
        {
            PictureFrame? frame = usage is { Kind: ImageUsageKind.Picture, Role: ImageUsageRole.Image, Node: PictureFrame node }
                && node.Fill.Blip.Image is { } shown
                && ReferenceEquals(presentation.Images.FindForUse(shown), image)
                    ? node
                    : null;
            bool inScope = included is null || IsIncluded(usage.Node, included);
            all &= inScope;
            any |= inScope && frame is not null;
            frames.Add(frame);
        }

        if (!any)
        {
            return null;
        }

        long length = image.ByteLength;
        var cropped = new List<CroppedFrame>();
        if (options.DeleteCroppedAreas)
        {
            var groups = new Dictionary<ImagePixelRect, List<(PictureFrame Frame, RelativeRect? Remaining)>>();
            var remainingUses = new List<PictureFrame?>(frames.Count);
            foreach (PictureFrame? frame in frames)
            {
                if (frame is not null
                    && (included is null || IsIncluded(frame, included))
                    && !frame.Locks.NoCrop
                    && frame.Fill.Blip is { SvgImage: null, ImageLayer: null }
                    && frame.Fill.Mode is not TileMode
                    && CroppedAreas.TryPlan(frame, image.Info.PixelWidth, image.Info.PixelHeight, out ImagePixelRect visible, out RelativeRect? remaining))
                {
                    if (!groups.TryGetValue(visible, out List<(PictureFrame Frame, RelativeRect? Remaining)>? group))
                    {
                        groups.Add(visible, group = []);
                    }

                    group.Add((frame, remaining));
                }
                else
                {
                    remainingUses.Add(frame);
                }
            }

            // With a use that keeps the image, every cropped copy would add to the file.
            if (groups.Count > 0)
            {
                long total = 0;
                foreach ((ImagePixelRect visible, List<(PictureFrame Frame, RelativeRect? Remaining)> group) in groups)
                {
                    NewImage smaller = Crop(image, visible, group, options, ppi, recode, service, cancellationToken, out ImagePixelRect? kept);
                    if (kept is { } whole && whole.Width == image.Info.PixelWidth && whole.Height == image.Info.PixelHeight)
                    {
                        // The region reaches into every block of the JPEG file at the edges, so there is nothing to cut off.
                        remainingUses.AddRange(group.ConvertAll(static item => (PictureFrame?)item.Frame));
                        continue;
                    }

                    total += smaller.Data.Length;
                    foreach ((PictureFrame frame, RelativeRect? remaining) in group)
                    {
                        RelativeRect? crop = kept is { } part
                            ? CroppedAreas.Residual(frame.Fill.SourceRect, image.Info.PixelWidth, image.Info.PixelHeight, part)
                            : remaining;
                        cropped.Add(new CroppedFrame(frame, smaller, crop));
                    }
                }

                if (cropped.Count > 0)
                {
                    NewImage? rest = null;
                    if (remainingUses.Count > 0)
                    {
                        rest = all ? Downsample(image, remainingUses, options, ppi, recode, service, cancellationToken) : null;
                        total += rest?.Data.Length ?? length;
                    }

                    if (total < length)
                    {
                        return new ImageChange(image, rest, cropped);
                    }

                    foreach (CroppedFrame frame in cropped)
                    {
                        cropsKept?.Add(frame.Frame);
                    }

                    cropped.Clear();
                }
            }
        }

        return all && Downsample(image, frames, options, ppi, recode, service, cancellationToken) is { } replacement ? new ImageChange(image, replacement, cropped) : null;
    }

    // The whole image for the uses given, or null when it is not to be scaled or would not get smaller.
    private static NewImage? Downsample(
        PresentationImage image,
        List<PictureFrame?> frames,
        PictureCompressionOptions options,
        int ppi,
        RecodeOptions recode,
        IImageProcessingService service,
        CancellationToken cancellationToken)
    {
        (long Width, long Height)? required = (0, 0);
        foreach (PictureFrame? frame in frames)
        {
            required = RequiredSize.Max(required, frame is null ? null : RequiredSize.OfFrame(frame, frame.Fill.SourceRect ?? RelativeRect.None, ppi));
        }

        if (required is not { } needed || RequiredSize.Target(image.Info.PixelWidth, image.Info.PixelHeight, needed, options.ThresholdFactor) is not { } target)
        {
            return options.ContentAware ? Convert(image, recode, service, cancellationToken) : null;
        }

        NewImage result = Check(service.Downsample(image, target.Width, target.Height, recode, cancellationToken), target.Width, target.Height);
        return result.Data.Length <= image.ByteLength ? result : null;
    }

    // An image that is not scaled, in the format that suits its content (FR-IMG-137): only when the format changes and that saves a tenth of the bytes, so
    // that a JPEG image is not encoded again as JPEG.
    private static NewImage? Convert(PresentationImage image, RecodeOptions recode, IImageProcessingService service, CancellationToken cancellationToken)
    {
        int width = image.Info.PixelWidth;
        int height = image.Info.PixelHeight;
        NewImage result = Check(service.Downsample(image, width, height, recode, cancellationToken), width, height);
        return result.Format is ImageFormat.Jpeg or ImageFormat.Png && result.Format != image.Format && result.Data.Length * 10L <= image.ByteLength * 9L ? result : null;
    }

    private static NewImage Crop(
        PresentationImage image,
        ImagePixelRect visible,
        List<(PictureFrame Frame, RelativeRect? Remaining)> group,
        PictureCompressionOptions options,
        int ppi,
        RecodeOptions recode,
        IImageProcessingService service,
        CancellationToken cancellationToken,
        out ImagePixelRect? kept)
    {
        kept = null;
        (long Width, long Height)? required = (0, 0);
        foreach ((PictureFrame frame, RelativeRect? remaining) in group)
        {
            required = RequiredSize.Max(required, RequiredSize.OfFrame(frame, remaining ?? RelativeRect.None, ppi));
        }

        (int Width, int Height)? smaller = required is { } needed ? RequiredSize.Target(visible.Width, visible.Height, needed, options.ThresholdFactor) : null;
        if (service is ICroppingDownsampler both && smaller is { } target)
        {
            return Check(both.CropAndDownsample(image, visible, target.Width, target.Height, recode, cancellationToken), target.Width, target.Height);
        }

        // Pixels that keep their size are not encoded again when the file allows it (FR-IMG-138).
        if (smaller is null && image.Format == ImageFormat.Jpeg && service.CropLossless(image, visible, cancellationToken) is { } lossless)
        {
            kept = lossless.Kept;
            return Check(lossless.Data, lossless.Kept.Width, lossless.Kept.Height);
        }

        return Check(service.CropAndRecode(image, visible, recode, cancellationToken), visible.Width, visible.Height);
    }

    private static NewImage Check(ReadOnlyMemory<byte> data, int width, int height)
    {
        ImageFormat format = ImageSniffer.DetectFormat(data.Span);
        return format == ImageFormat.Unknown
            ? throw new InvalidOperationException("The image processing service of SaveOptions.Layout.Images gave data that is not an image.")
            : new NewImage(data, format, width, height);
    }

    private static bool IsIncluded(ModelNode node, HashSet<ModelNode> included)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (included.Contains(current))
            {
                return true;
            }
        }

        return false;
    }
}
