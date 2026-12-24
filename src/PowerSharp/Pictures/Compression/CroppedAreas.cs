// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures.Compression;

/// <summary>Deleting the parts of a picture that its crop hides (spec 14 section 6.5.2, FR-IMG-133).</summary>
internal static class CroppedAreas
{
    /// <summary>
    /// Gets the region of the image that stays when the hidden pixels of a frame are deleted, and the crop that the frame then has: the positive parts are zero, the
    /// negative ones are kept and measured against the region.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="pixelWidth">The width of the image in pixels.</param>
    /// <param name="pixelHeight">The height of the image in pixels.</param>
    /// <param name="visible">The region.</param>
    /// <param name="remaining">The crop of the new image, or <see langword="null"/> for none.</param>
    /// <returns><see langword="false"/> when the frame hides no pixels, or everything.</returns>
    internal static bool TryPlan(PictureFrame frame, int pixelWidth, int pixelHeight, out ImagePixelRect visible, out RelativeRect? remaining)
    {
        return TryPlan(frame.Fill.SourceRect, pixelWidth, pixelHeight, out visible, out remaining);
    }

    /// <summary>The same plan for the source rectangle of any picture fill.</summary>
    internal static bool TryPlan(RelativeRect? sourceRect, int pixelWidth, int pixelHeight, out ImagePixelRect visible, out RelativeRect? remaining)
    {
        visible = default;
        remaining = null;
        if (sourceRect is not { } rect || pixelWidth <= 0 || pixelHeight <= 0)
        {
            return false;
        }

        var crop = CropInsets.FromRelativeRect(rect);
        double left = Math.Max(0, crop.Left.Units) / 100_000.0;
        double top = Math.Max(0, crop.Top.Units) / 100_000.0;
        double width = 1 - left - (Math.Max(0, crop.Right.Units) / 100_000.0);
        double height = 1 - top - (Math.Max(0, crop.Bottom.Units) / 100_000.0);
        if ((width >= 1 && height >= 1) || width <= 0 || height <= 0)
        {
            return false;
        }

        int x = Math.Min((int)Math.Round(left * pixelWidth), pixelWidth - 1);
        int y = Math.Min((int)Math.Round(top * pixelHeight), pixelHeight - 1);
        visible = new ImagePixelRect(
            x,
            y,
            Math.Clamp((int)Math.Round(width * pixelWidth), 1, pixelWidth - x),
            Math.Clamp((int)Math.Round(height * pixelHeight), 1, pixelHeight - y));
        if (visible.Width == pixelWidth && visible.Height == pixelHeight)
        {
            return false;
        }

        var padding = new CropInsets(
            Units(Math.Min(0, crop.Left.Units) / 100_000.0 / width),
            Units(Math.Min(0, crop.Top.Units) / 100_000.0 / height),
            Units(Math.Min(0, crop.Right.Units) / 100_000.0 / width),
            Units(Math.Min(0, crop.Bottom.Units) / 100_000.0 / height));
        remaining = padding.IsNone ? null : padding.ToRelativeRect();
        return true;
    }

    /// <summary>Gets the crop with which an image of a part of the pixels shows what the crop of the whole image showed (FR-IMG-138).</summary>
    /// <param name="sourceRect">The crop of the whole image.</param>
    /// <param name="pixelWidth">The width of the whole image in pixels.</param>
    /// <param name="pixelHeight">The height of the whole image in pixels.</param>
    /// <param name="kept">The part.</param>
    /// <returns>The crop, or <see langword="null"/> for none.</returns>
    internal static RelativeRect? Residual(RelativeRect? sourceRect, int pixelWidth, int pixelHeight, ImagePixelRect kept)
    {
        if (sourceRect is not { } rect)
        {
            return null;
        }

        var crop = CropInsets.FromRelativeRect(rect);
        double right = pixelWidth - (crop.Right.Units / 100_000.0 * pixelWidth);
        double bottom = pixelHeight - (crop.Bottom.Units / 100_000.0 * pixelHeight);
        var residual = new CropInsets(
            Units(((crop.Left.Units / 100_000.0 * pixelWidth) - kept.X) / kept.Width),
            Units(((crop.Top.Units / 100_000.0 * pixelHeight) - kept.Y) / kept.Height),
            Units((kept.X + kept.Width - right) / kept.Width),
            Units((kept.Y + kept.Height - bottom) / kept.Height));
        return residual.IsNone ? null : residual.ToRelativeRect();
    }

    /// <summary>
    /// Replaces the image of a frame with one of only the visible region, whether or not the file gets smaller; other uses of the image stay. A vector image, an animation
    /// and a picture with an SVG image or an image layer stay as they are (FR-IMG-134).
    /// </summary>
    /// <param name="presentation">The presentation of the frame.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="service">The image processing service.</param>
    /// <param name="options">How the new image is encoded.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns><see langword="true"/> when the frame has a new image.</returns>
    internal static bool Delete(Presentation presentation, PictureFrame frame, IImageProcessingService service, RecodeOptions options, CancellationToken cancellationToken)
    {
        if (frame.Image is null)
        {
            return false;
        }

        PictureFill smaller = Crop(presentation, frame.Fill, service, options, cancellationToken);
        if (ReferenceEquals(smaller, frame.Fill))
        {
            return false;
        }

        frame.Fill = smaller;
        return true;
    }

    /// <summary>Returns the fill with its cropped areas deleted, or the fill itself when there is nothing to delete or the pixels cannot be cut.</summary>
    internal static PictureFill Crop(Presentation presentation, PictureFill fill, IImageProcessingService service, RecodeOptions options, CancellationToken cancellationToken)
    {
        if (fill.Blip is not { SvgImage: null, ImageLayer: null, Image: { } reference }
            || presentation.Images.FindForUse(reference) is not { } image
            || !CompressionPlanner.IsScalable(image.Info)
            || !TryPlan(fill.SourceRect, image.Info.PixelWidth, image.Info.PixelHeight, out ImagePixelRect visible, out RelativeRect? remaining))
        {
            return fill;
        }

        if (image.Format == ImageFormat.Jpeg && service.CropLossless(image, visible, cancellationToken) is { } lossless)
        {
            if (lossless.Kept.Width == image.Info.PixelWidth && lossless.Kept.Height == image.Info.PixelHeight)
            {
                return fill;
            }

            PresentationImage cut = presentation.Images.Add(lossless.Data);
            return fill with
            {
                Blip = fill.Blip with { Image = cut.Reference },
                SourceRect = Residual(fill.SourceRect, image.Info.PixelWidth, image.Info.PixelHeight, lossless.Kept),
            };
        }

        PresentationImage smaller = presentation.Images.Add(service.CropAndRecode(image, visible, options, cancellationToken));
        return fill with { Blip = fill.Blip with { Image = smaller.Reference }, SourceRect = remaining };
    }

    private static Ratio Units(double fraction)
    {
        return new Ratio((int)Math.Round(Math.Clamp(fraction, -100, 100) * 100_000, MidpointRounding.AwayFromZero));
    }
}
