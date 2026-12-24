// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Conversion;

/// <summary>One use of an image.</summary>
/// <param name="Usage">Who uses it.</param>
/// <param name="Fill">The picture fill, or <see langword="null"/> when the use has none that can be read here.</param>
/// <param name="Extent">The size in which the area of the fill is shown, or <see langword="null"/> when it is not known or the image is tiled, so that its pixels give its size.</param>
internal sealed record ImageUse(ImageUsage Usage, PictureFill? Fill, Size2D? Extent)
{
    /// <summary>Gets a value indicating whether the image is one of several of a picture, such as the fallback of an SVG image, which belong together.</summary>
    public bool HasCompanion => Usage.Role != ImageUsageRole.Image || Fill?.Blip is { SvgImage: not null } or { ImageLayer: not null };

    /// <summary>Gets a value indicating whether <see cref="ImageUseAnalyzer.SetSourceRect"/> can change the crop.</summary>
    public bool CanCrop => Fill is { Mode: not TileMode } && Usage.Kind is ImageUsageKind.Picture or ImageUsageKind.ShapeFill or ImageUsageKind.Background && !HasCompanion
        && Usage.Node is not PictureFrame { Locks.NoCrop: true };
}

/// <summary>An image with everything that uses it.</summary>
/// <param name="Image">The image.</param>
/// <param name="Uses">Its uses, in document order.</param>
internal sealed record AnalyzedImage(PresentationImage Image, IReadOnlyList<ImageUse> Uses);

/// <summary>Finds the uses of the images of a presentation and the pixels that each of them needs (spec 34 section 6.4 steps 1 and 2, FR-LOW-062).</summary>
internal static class ImageUseAnalyzer
{
    /// <summary>Finds the uses of every image that is used, in the order of the first use.</summary>
    public static IReadOnlyList<AnalyzedImage> Analyze(Presentation presentation)
    {
        var order = new List<AnalyzedImage>();
        var known = new Dictionary<PresentationImage, List<ImageUse>>(ReferenceEqualityComparer.Instance);
        foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
        {
            if (!known.TryGetValue(image, out List<ImageUse>? uses))
            {
                known.Add(image, uses = []);
                order.Add(new AnalyzedImage(image, uses));
            }

            uses.Add(Describe(presentation, image, usage));
        }

        return order;
    }

    /// <summary>Gets the pixels that a whole image needs for a use, or <see langword="null"/> when that is not known.</summary>
    /// <param name="use">The use.</param>
    /// <param name="crop">The part of the image that is cut off on each side; the crop of the fill, or what is left of it.</param>
    /// <param name="dpi">The pixels per inch.</param>
    public static (long Width, long Height)? NeededPixels(ImageUse use, RelativeRect crop, int dpi)
    {
        if (use.Extent is not { } extent)
        {
            return null;
        }

        RelativeRect inner = use.Fill?.Mode is StretchMode { FillRect: { } rect } ? rect : RelativeRect.None;
        return Pixels(extent.Width, inner.Left, inner.Right, crop.Left, crop.Right, dpi) is { } width
            && Pixels(extent.Height, inner.Top, inner.Bottom, crop.Top, crop.Bottom, dpi) is { } height
                ? (width, height)
                : null;
    }

    /// <summary>Gets the crop of a use, with 0 on every side when it has none.</summary>
    public static RelativeRect CropOf(ImageUse use)
    {
        return use.Fill?.SourceRect ?? RelativeRect.None;
    }

    /// <summary>Gives the fill of a use another crop.</summary>
    /// <param name="use">A use with <see cref="ImageUse.CanCrop"/>. Its fill may have another image by now.</param>
    /// <param name="sourceRect">The crop, or <see langword="null"/> for none.</param>
    public static void SetSourceRect(ImageUse use, RelativeRect? sourceRect)
    {
        switch (use.Usage)
        {
            case { Kind: ImageUsageKind.Picture, Node: IPreviewImageOwner owner }:
                owner.PreviewImage = owner.PreviewImage! with { SourceRect = sourceRect };
                break;
            case { Kind: ImageUsageKind.Picture, Node: PictureFrame frame }:
                frame.Fill = frame.Fill with { SourceRect = sourceRect };
                break;
            case { Kind: ImageUsageKind.ShapeFill, Node: Shape shape } when ImageUsageTracker.GetFormatFill(shape) is PictureFill fill:
                ImageCollection.SetFormatFill(shape, fill with { SourceRect = sourceRect });
                break;
            case { Kind: ImageUsageKind.Background, Node: SlideBase { Background.Properties: { Fill: PictureFill back } properties } page }:
                page.Background.Properties = properties with { Fill = back with { SourceRect = sourceRect } };
                break;
            default:
                throw new InvalidOperationException("The use has no crop.");
        }
    }

    private static ImageUse Describe(Presentation presentation, PresentationImage image, ImageUsage usage)
    {
        PictureFill? fill = usage switch
        {
            { Kind: ImageUsageKind.Picture, Node: IPreviewImageOwner owner } => owner.PreviewImage,
            { Kind: ImageUsageKind.Picture, Node: PictureFrame frame } => frame.Fill,
            { Kind: ImageUsageKind.ShapeFill, Node: Shape shape } => ImageUsageTracker.GetFormatFill(shape) as PictureFill,
            { Kind: ImageUsageKind.Background, Node: SlideBase page } => page.Background.Properties?.Fill as PictureFill,
            _ => null,
        };

        // The effects of the same shape can have the image too; then the fill is not what uses it.
        if (fill?.Blip.Image is { } shown && usage.Role == ImageUsageRole.Image && !ReferenceEquals(presentation.Images.FindForUse(shown), image))
        {
            fill = null;
        }

        return new ImageUse(usage, fill, fill is null || !IsStretched(usage, fill) ? null : ExtentOf(presentation, usage.Node));
    }

    // Without a mode the picture of a frame fills it, and nothing tells how the picture of a shape does.
    private static bool IsStretched(ImageUsage usage, PictureFill fill)
    {
        return fill.Mode is StretchMode || (fill.Mode is null && usage.Kind == ImageUsageKind.Picture);
    }

    private static Size2D? ExtentOf(Presentation presentation, ModelNode node)
    {
        if (node is SlideBase page)
        {
            return page.Kind is PageKind.NotesSlide or PageKind.NotesMaster or PageKind.HandoutMaster
                ? presentation.NotesSize
                : new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height);
        }

        if (node is not Shape shape)
        {
            return null;
        }

        Size2D extent = shape.GetEffectiveFrame().Value.Extent;
        double scale = 1;
        for (GroupShape? group = shape.ParentGroup; group is not null; group = group.ParentGroup)
        {
            Size2D space = EffectiveFrameResolver.Default.GetChildSpace(group).Size;
            Size2D shown = group.GetEffectiveFrame().Value.Extent;
            if (space.Width.Emu <= 0 || space.Height.Emu <= 0 || shown.Width.Emu <= 0 || shown.Height.Emu <= 0)
            {
                return null;
            }

            // A child can be turned in its group, so the larger scale counts for both directions.
            scale *= Math.Max((double)shown.Width.Emu / space.Width.Emu, (double)shown.Height.Emu / space.Height.Emu);
        }

        return extent.Width.Emu <= 0 || extent.Height.Emu <= 0 ? null
            : scale == 1 ? extent
            : new Size2D(Scaled(extent.Width, scale), Scaled(extent.Height, scale));
    }

    private static Length Scaled(Length length, double scale)
    {
        return new Length((long)Math.Min(Math.Ceiling(length.Emu * scale), Length.MaxCoordinate.Emu));
    }

    // ceil(inches * dpi / visible fraction) without rounding errors; the area of the picture is the one of the shape without the margins of its fill rectangle.
    private static long? Pixels(Length extent, Ratio near, Ratio far, Ratio cropNear, Ratio cropFar, int dpi)
    {
        long area = Ratio.UnitsPerWhole - (long)near.Units - far.Units;
        long visible = Ratio.UnitsPerWhole - (long)cropNear.Units - cropFar.Units;
        if (area <= 0 || visible <= 0)
        {
            return null;
        }

        Int128 numerator = (Int128)extent.Emu * area * dpi;
        Int128 denominator = (Int128)Length.EmuPerInch * visible;
        return (long)Int128.Min((numerator + denominator - 1) / denominator, long.MaxValue);
    }
}
