// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Shapes;

/// <content>Inserting a picture into an empty placeholder (spec 14 FR-IMG-119, T14.09.05).</content>
public sealed partial class ShapeCollection
{
    // How far a content or body placeholder enlarges a small image: not at all. Infinity would make every image fill the bounds.
    private const double MaxContentScale = 1.0;

    /// <summary>
    /// Replaces an empty placeholder of this collection with a picture that keeps its placeholder reference, ID and name, as one change. A
    /// picture placeholder gives its frame and geometry, inherited where it inherits them, and the image is cropped to fill it around the
    /// centre; a content or body placeholder gets a frame that contains the image within its bounds. The replaced shape must not be added again.
    /// </summary>
    /// <remarks>
    /// An oriented JPEG stands upright, as PowerPoint inserts it: the rotation and flips of the orientation replace those of the placeholder, the
    /// frame of a quarter turn has its sides swapped around the same centre, and the image is cropped or contained in the pixels as they are stored.
    /// </remarks>
    /// <param name="placeholder">The empty placeholder, a shape of this collection.</param>
    /// <param name="image">An image of the presentation.</param>
    /// <param name="options">The Exif orientation of a JPEG image.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="placeholder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The shape is not an empty placeholder of this collection that can hold a picture, or the image is not one of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The collection is not in a presentation.</exception>
    public PictureFrame InsertPicture(Shape placeholder, ImageReference image, AddPictureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(placeholder);
        int index = IndexOf(placeholder);
        if (index < 0 || !PicturePlaceholders.CanHoldPicture(placeholder))
        {
            throw new ArgumentException("The shape is not an empty picture, content or body placeholder of this collection.", nameof(placeholder));
        }

        var box = (AutoShape)placeholder;
        (Presentation presentation, PresentationImage picture, ExifOrientation orientation) = Prepare(image, options ?? AddPictureOptions.Default);
        ShapeFrame frame = box.GetEffectiveFrame().Value;
        Size2D? natural = picture.NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0 ? size : null;
        bool fills = box.Placeholder!.Value.Type == PlaceholderType.Picture;

        PictureFrame result = CreatePicture(presentation, picture);
        result.Locks = new PictureLocks(NoGrouping: true, NoChangeAspect: true);
        result.Placeholder = box.Placeholder;
        result.DeclaredTransform = box.DeclaredTransform;
        result.DeclaredGeometry = box.DeclaredGeometry;
        result.Name = box.Name;
        result.AltText = box.AltText;
        result.AltTextTitle = box.AltTextTitle;
        result.IsHidden = box.IsHidden;
        result.IsDecorative = box.IsDecorative;
        result.CreationId = box.CreationId;
        result.ClickAction = box.ClickAction;
        result.HoverAction = box.HoverAction;
        if (box.FormatOrNull is { } format)
        {
            result.Format.Fill = format.Fill;
            result.Format.Line = format.Line;
            result.Format.Effects = format.Effects;
        }

        // A quarter turn swaps the sides of what is shown; the frame and the crop are those of the stored pixels (measured with PowerPoint).
        bool turned = orientation is >= (ExifOrientation)5 and <= (ExifOrientation)8;
        bool sized = frame.Extent.Width.Emu > 0 && frame.Extent.Height.Emu > 0;
        var holder = new Rect2D(frame.Offset, frame.Extent);
        Rect2D shown = holder;
        if (!fills && sized && natural is { } n)
        {
            // PowerPoint shows the natural size and only reduces an image that does not fit (spec 14 FR-IMG-119).
            double width = turned ? n.Height.Emu : n.Width.Emu;
            double height = turned ? n.Width.Emu : n.Height.Emu;
            double scale = Math.Min(MaxContentScale, Math.Min(frame.Extent.Width.Emu / width, frame.Extent.Height.Emu / height));
            shown = Centred(holder, Round(width * scale), Round(height * scale));
        }

        Rect2D unturned = turned && sized ? Centred(shown, shown.Height.Emu, shown.Width.Emu) : shown;
        if (orientation != default)
        {
            (Angle rotation, bool flip, bool flipVertical) = Turn(orientation);
            result.DeclaredTransform = new DeclaredTransform(
                unturned.Location,
                unturned.Size,
                rotation == Angle.Zero ? null : rotation,
                flip ? true : null,
                flipVertical ? true : null);
        }
        else if (!fills && sized && natural is not null)
        {
            result.DeclaredTransform = new DeclaredTransform(unturned.Location, unturned.Size, box.DeclaredTransform?.Rotation, box.DeclaredTransform?.FlipHorizontal, box.DeclaredTransform?.FlipVertical);
        }

        if (fills && sized && natural is { } aspect && unturned.Width.Emu > 0 && unturned.Height.Emu > 0)
        {
            CropInsets crop = CropMath.Fill((double)aspect.Width.Emu / aspect.Height.Emu, (double)unturned.Width.Emu / unturned.Height.Emu, FocalPoint.Center);
            result.Fill = result.Fill with { SourceRect = crop.IsNone ? null : crop.ToRelativeRect() };
        }

        // The picture takes the place and the ID of the placeholder, so that animations, comments and connectors stay with it.
        using var batch = ChangeBatch.Begin((ModelNode)Owner);
        if (OwningTree is { } tree && box.HasId)
        {
            result.IssueId(box.Id, tree, null);
        }

        _isMovingOut = true;
        try
        {
            _ = DetachAt(index);
        }
        finally
        {
            _isMovingOut = false;
        }

        AttachAt(index, result);
        return result;
    }
}
