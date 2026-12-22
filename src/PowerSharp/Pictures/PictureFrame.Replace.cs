// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Pictures;

// Relative scale and replacing the image (spec 14 FR-IMG-116, FR-IMG-117, T14.09.03).
public partial class PictureFrame
{
    /// <summary>Sizes the frame relative to the natural size of the visible part of the image, keeping the top-left corner (FR-IMG-116).</summary>
    /// <param name="scale">The scale of the width and of the height, positive.</param>
    /// <exception cref="ArgumentOutOfRangeException">A scale is not positive.</exception>
    /// <exception cref="InvalidOperationException">The natural size of the image is unknown, the crop leaves nothing visible, or the frame has no size.</exception>
    public void SetRelativeScale(ScaleFactors scale)
    {
        if (scale.Width.Units <= 0 || scale.Height.Units <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "A scale is positive on both axes.");
        }

        (double width, double height) = VisibleSize();
        Point2D offset = RequireFrame().Offset;
        var extent = new Size2D(
            new Length(Emu(width * scale.Width.Units / Ratio.UnitsPerWhole)),
            new Length(Emu(height * scale.Height.Units / Ratio.UnitsPerWhole)));
        Transform = new DeclaredTransform(offset, extent, null, null, null);
    }

    /// <summary>
    /// Shows another image in the frame (FR-IMG-117). The frame, geometry, outline, effects and image effects stay; the SVG image, the link
    /// and the background-removal layer of the old image go. One change.
    /// </summary>
    /// <param name="image">An image of the presentation.</param>
    /// <param name="options">How the image takes the frame, or <see langword="null"/> to crop it to fill around the centre.</param>
    /// <exception cref="ArgumentException">The image is not one of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The frame is not part of a presentation.</exception>
    public void ReplaceImage(ImageReference image, ReplaceImageOptions? options = null)
    {
        ReplaceImageFit fit = options?.Fit ?? ReplaceImageFit.Cover;
        ModelProperty.ThrowIfUndefined(fit, nameof(options));
        Presentation presentation = Presentation ?? throw new InvalidOperationException("The picture is not part of a presentation, so it has no image collection.");
        PresentationImage found = (image.IsDefault ? null : presentation.Images.FindForUse(image))
            ?? throw new ArgumentException("The image is not an image of the presentation. Add it to Presentation.Images first.", nameof(image));
        Blip created = presentation.Images.CreateBlip(found);
        Blip blip = _fill.Blip with { Image = created.Image, SvgImage = created.SvgImage, Link = null, ImageLayer = null };

        using var batch = ChangeBatch.Begin(this);
        Fill = _fill with { Blip = blip };
        bool sized = NaturalSize is { } natural && natural.Width.Emu > 0 && natural.Height.Emu > 0
            && FrameExtent is { } frame && frame.Width.Emu > 0 && frame.Height.Emu > 0;
        switch (fit)
        {
            case ReplaceImageFit.Cover when sized:
                CropToFill(options?.Focus);
                break;
            case ReplaceImageFit.Contain when sized:
                CropToFit();
                break;
            case ReplaceImageFit.KeepCrop:
                break;
            default:
                ResetCrop();
                break;
        }
    }
}
