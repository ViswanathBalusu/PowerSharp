// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>Inserting a picture into an empty placeholder (spec 14 FR-IMG-119, T14.09.05).</content>
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Replaces an empty placeholder of this collection with a picture that keeps its placeholder reference, ID and name, as one change. A
    /// picture placeholder gives its frame and geometry, inherited where it inherits them, and the image is cropped to fill it around the
    /// centre; a content or body placeholder gets a frame that contains the image within its bounds. The replaced shape must not be added again.
    /// </summary>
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
        (Presentation presentation, PresentationImage picture, _) = Prepare(image, options ?? AddPictureOptions.Default);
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

        if (natural is { } n && frame.Extent.Width.Emu > 0 && frame.Extent.Height.Emu > 0)
        {
            if (fills)
            {
                CropInsets crop = CropMath.Fill((double)n.Width.Emu / n.Height.Emu, (double)frame.Extent.Width.Emu / frame.Extent.Height.Emu, FocalPoint.Center);
                result.Fill = result.Fill with { SourceRect = crop.IsNone ? null : crop.ToRelativeRect() };
            }
            else
            {
                double scale = Math.Min((double)frame.Extent.Width.Emu / n.Width.Emu, (double)frame.Extent.Height.Emu / n.Height.Emu);
                Rect2D inside = Centred(new Rect2D(frame.Offset, frame.Extent), Round(n.Width.Emu * scale), Round(n.Height.Emu * scale));
                result.DeclaredTransform = new DeclaredTransform(inside.Location, inside.Size, box.DeclaredTransform?.Rotation, box.DeclaredTransform?.FlipHorizontal, box.DeclaredTransform?.FlipVertical);
            }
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
