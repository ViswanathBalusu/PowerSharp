// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <summary>
/// How finely and how faithfully a picture shows its image (spec 14 section 6.1), for lint (PSL3826, PSL3827) and compression. With the crop fractions l, r, t, b, the image of
/// w by h pixels and the displayed region of F_w by F_h inches (the frame, or its fill rectangle when insets are set), the resolution of an axis is the visible pixels over the
/// inches and the smaller axis counts; in tile mode it is the resolution of the image over the tile scale. The distortion is the aspect ratio of the displayed region over that
/// of the visible part of the natural size, less one; a tile is distorted by its two scales only.
/// </summary>
/// <param name="Ppi">The effective resolution in pixels per inch, or <see langword="null"/> for an image without pixels or a region without size.</param>
/// <param name="Distortion">The distortion as a fraction, positive when the picture is wider than the image, or <see langword="null"/> when the natural size or the region is unknown.</param>
internal readonly record struct EffectiveResolution(double? Ppi, double? Distortion)
{
    /// <summary>Measures a picture frame; reads only the header of its image.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The measures; both <see langword="null"/> when the frame has no image of its presentation.</returns>
    internal static EffectiveResolution Of(PictureFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return FindImage(frame) is { } image
            ? Measure(image.Info, image.NaturalSize, frame.Fill.SourceRect, frame.Fill.Mode, frame.FrameExtent)
            : default;
    }

    /// <summary>Measures a picture that is stretched over a region whose size is known from its drawing, which counts the scale of its groups.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="region">The size that the visible part of the image is drawn at.</param>
    /// <returns>The measures; both <see langword="null"/> when the frame has no image of its presentation.</returns>
    internal static EffectiveResolution Of(PictureFrame frame, Size2D region)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return FindImage(frame) is { } image ? Measure(image.Info, image.NaturalSize, frame.Fill.SourceRect, null, region) : default;
    }

    /// <summary>Measures from the facts of an image and its placement.</summary>
    /// <param name="info">The header facts.</param>
    /// <param name="natural">The natural size.</param>
    /// <param name="crop">The source rectangle, or <see langword="null"/> for none.</param>
    /// <param name="mode">The fill mode, or <see langword="null"/> for a stretch over the frame.</param>
    /// <param name="frame">The size of the frame.</param>
    /// <returns>The measures.</returns>
    internal static EffectiveResolution Measure(ImageInfo info, Size2D? natural, RelativeRect? crop, PictureFillMode? mode, Size2D? frame)
    {
        ArgumentNullException.ThrowIfNull(info);
        bool hasPixels = info.VectorSizePoints is null && info.PixelWidth > 0 && info.PixelHeight > 0;
        if (mode is TileMode tile)
        {
            double scaleX = Fraction(tile.ScaleX);
            double scaleY = Fraction(tile.ScaleY);
            if (scaleX == 0 || scaleY == 0)
            {
                return default;
            }

            (double dpiX, double dpiY) = ImageNaturalSize.Resolution(info);
            return new EffectiveResolution(
                hasPixels ? Math.Min(dpiX / Math.Abs(scaleX), dpiY / Math.Abs(scaleY)) : null,
                (Math.Abs(scaleX) / Math.Abs(scaleY)) - 1);
        }

        if (frame is not { } size)
        {
            return default;
        }

        RelativeRect fill = (mode as StretchMode)?.FillRect ?? RelativeRect.None;
        RelativeRect source = crop ?? RelativeRect.None;
        double width = size.Width.Emu * (1 - Fraction(fill.Left) - Fraction(fill.Right));
        double height = size.Height.Emu * (1 - Fraction(fill.Top) - Fraction(fill.Bottom));
        double visibleX = 1 - Fraction(source.Left) - Fraction(source.Right);
        double visibleY = 1 - Fraction(source.Top) - Fraction(source.Bottom);
        if (width <= 0 || height <= 0 || visibleX <= 0 || visibleY <= 0)
        {
            return default;
        }

        double? ppi = hasPixels
            ? Math.Min(visibleX * info.PixelWidth / (width / Length.EmuPerInch), visibleY * info.PixelHeight / (height / Length.EmuPerInch))
            : null;
        double? distortion = natural is { } n && n.Width.Emu > 0 && n.Height.Emu > 0
            ? (width / height / (visibleX * n.Width.Emu / (visibleY * n.Height.Emu))) - 1
            : null;
        return new EffectiveResolution(ppi, distortion);
    }

    private static PresentationImage? FindImage(PictureFrame frame)
    {
        Blip blip = frame.Fill.Blip;
        ImageReference? reference = blip.Image is { IsDefault: false } raster
            ? raster
            : blip.SvgImage is { IsDefault: false } svg ? svg : null;
        return reference is { } used ? frame.Presentation?.Images.FindForUse(used) : null;
    }

    private static double Fraction(Ratio ratio)
    {
        return (double)ratio.Units / Ratio.UnitsPerWhole;
    }
}
