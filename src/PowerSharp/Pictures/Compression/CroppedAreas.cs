// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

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
        visible = default;
        remaining = null;
        if (frame.Fill.SourceRect is not { } rect || pixelWidth <= 0 || pixelHeight <= 0)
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
        if (frame.Image is not { } reference
            || presentation.Images.FindForUse(reference) is not { } image
            || frame.Fill.Blip is not { SvgImage: null, ImageLayer: null }
            || !CompressionPlanner.IsScalable(image.Info)
            || !TryPlan(frame, image.Info.PixelWidth, image.Info.PixelHeight, out ImagePixelRect visible, out RelativeRect? remaining))
        {
            return false;
        }

        PresentationImage smaller = presentation.Images.Add(service.CropAndRecode(image, visible, options, cancellationToken));
        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { Image = smaller.Reference }, SourceRect = remaining };
        return true;
    }

    private static Ratio Units(double fraction)
    {
        return new Ratio((int)Math.Round(Math.Clamp(fraction, -100, 100) * 100_000, MidpointRounding.AwayFromZero));
    }
}
