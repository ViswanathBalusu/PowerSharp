// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Shapes;

/// <content>The factory of picture frames (spec 14 FR-IMG-118, T14.09.04).</content>
/// <remarks>The child shapes of <c>p:spTree</c> or <c>p:grpSp</c> in document order, which is the order of drawing (ECMA-376 Part 1, PresentationML).</remarks>
public sealed partial class ShapeCollection
{
    /// <summary>Adds a picture in front of the other shapes, as one change.</summary>
    /// <param name="image">An image of the presentation, from <see cref="Presentation.Images"/>.</param>
    /// <param name="bounds">The region in the coordinates of this collection; the whole slide when <see langword="null"/>.</param>
    /// <param name="fit">How the image takes the region; <see cref="PictureFit.Natural"/> without bounds and <see cref="PictureFit.Contain"/> with them when <see langword="null"/>.</param>
    /// <param name="focus">The point of the image that <see cref="PictureFit.Cover"/> keeps in view; the centre when <see langword="null"/>.</param>
    /// <param name="options">The Exif orientation of a JPEG image.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The image is not one of the presentation, the bounds are negative, or the image states no size and no bounds are given.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation, or re-encoding the pixels was asked for without a service that does it.</exception>
    public PictureFrame AddPicture(ImageReference image, Rect2D? bounds = null, PictureFit? fit = null, FocalPoint? focus = null, AddPictureOptions? options = null)
    {
        PictureFit mode = fit ?? (bounds is null ? PictureFit.Natural : PictureFit.Contain);
        ModelProperty.ThrowIfUndefined(mode, nameof(fit));
        (Presentation presentation, PresentationImage picture, ExifOrientation orientation) = Prepare(image, options ?? AddPictureOptions.Default);
        var slide = new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height);
        Rect2D region = bounds ?? new Rect2D(Point2D.Zero, slide);
        _ = TransformValidation.CheckOffset(region.Location, nameof(bounds));
        _ = TransformValidation.CheckExtent(region.Size, nameof(bounds));

        // The frame as it shows: a quarter turn swaps the sides of the image.
        bool turned = orientation is >= (ExifOrientation)5 and <= (ExifOrientation)8;
        Size2D? natural = picture.NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0 ? size : null;
        Rect2D shown = region;
        if (mode is PictureFit.Natural or PictureFit.Contain)
        {
            if (natural is { } n)
            {
                double width = turned ? n.Height.Emu : n.Width.Emu;
                double height = turned ? n.Width.Emu : n.Height.Emu;
                Size2D limit = mode == PictureFit.Natural ? slide : region.Size;
                double scale = Math.Min(limit.Width.Emu / width, limit.Height.Emu / height);
                if (mode == PictureFit.Natural)
                {
                    scale = Math.Min(1.0, scale);
                }

                shown = Centred(region, Round(width * scale), Round(height * scale));
            }
            else if (bounds is null)
            {
                throw new ArgumentException("The image states no size; give the bounds of the picture.", nameof(bounds));
            }
        }

        Rect2D unturned = turned ? Centred(shown, shown.Height.Emu, shown.Width.Emu) : shown;
        PictureFrame frame = CreatePicture(presentation, picture);
        (Angle rotation, bool flip, bool flipVertical) = Turn(orientation);
        frame.DeclaredTransform = new DeclaredTransform(
            unturned.Location,
            unturned.Size,
            rotation == Angle.Zero ? null : rotation,
            flip ? true : null,
            flipVertical ? true : null);
        if (mode == PictureFit.Cover && natural is { } aspect && unturned.Width.Emu > 0 && unturned.Height.Emu > 0)
        {
            CropInsets crop = CropMath.Fill((double)aspect.Width.Emu / aspect.Height.Emu, (double)unturned.Width.Emu / unturned.Height.Emu, focus ?? FocalPoint.Center);
            frame.Fill = frame.Fill with { SourceRect = crop.IsNone ? null : crop.ToRelativeRect() };
        }

        GiveIdentity(frame);
        frame.ApplyDefaultName();
        Insert(Count, frame);
        return frame;
    }

    private static PictureFrame CreatePicture(Presentation presentation, PresentationImage picture)
    {
        var frame = PictureFrame.CreateNew(presentation.Images.CreateBlip(picture));
        return frame;
    }

    // Everything that can be wrong is found before anything is added.
    private (Presentation Presentation, PresentationImage Picture, ExifOrientation Orientation) Prepare(ImageReference image, AddPictureOptions options)
    {
        ModelProperty.ThrowIfUndefined(options.Orientation, nameof(options));
        Presentation presentation = FindPresentation() ?? throw new InvalidOperationException("Pictures are added to a presentation, which this collection is not in.");
        PresentationImage picture = (image.IsDefault ? null : presentation.Images.FindForUse(image))
            ?? throw new ArgumentException("The image is not an image of the presentation. Add it to Presentation.Images first.", nameof(image));
        ExifOrientation orientation = picture.Format == ImageFormat.Jpeg ? picture.Info.Orientation : default;
        if (orientation is <= (ExifOrientation)1 or > (ExifOrientation)8 || options.Orientation == ImageOrientationMode.Ignore)
        {
            return (presentation, picture, default);
        }

        if (options.Orientation == ImageOrientationMode.ReencodePixels)
        {
            ReadOnlyMemory<byte> upright = options.Transcoder?.Reorient(picture.ReadAllBytes(), CancellationToken.None)
                ?? throw new InvalidOperationException("Re-encoding the pixels needs AddPictureOptions.Transcoder, which PowerSharp.Rendering supplies, and an image that it decodes.");
            return (presentation, presentation.Images.Add(upright), default);
        }

        return (presentation, picture, orientation);
    }

    // The rotation and flips that show stored pixels as the orientation asks, in the form PowerPoint writes them; DrawingML flips before it rotates.
    private static (Angle Rotation, bool FlipHorizontal, bool FlipVertical) Turn(ExifOrientation orientation)
    {
        return (int)orientation switch
        {
            2 => (Angle.Zero, true, false),
            3 => (Angle.FromDegrees(180), false, false),
            4 => (Angle.Zero, false, true),
            5 => (Angle.FromDegrees(90), false, true),
            6 => (Angle.FromDegrees(90), false, false),
            7 => (Angle.FromDegrees(270), false, true),
            8 => (Angle.FromDegrees(270), false, false),
            _ => (Angle.Zero, false, false),
        };
    }

    private static Rect2D Centred(Rect2D region, long width, long height)
    {
        return new Rect2D(
            new Length(region.X.Emu + ((region.Width.Emu - width) / 2)),
            new Length(region.Y.Emu + ((region.Height.Emu - height) / 2)),
            new Length(width),
            new Length(height));
    }

    private static long Round(double value)
    {
        return (long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 1, int.MaxValue);
    }
}
