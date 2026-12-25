// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

public sealed partial record PictureFill
{
    /// <summary>Creates a fill in which the image covers a box without distortion: the sides that do not fit are cropped around the focal point (FR-FMT-057).</summary>
    /// <param name="image">The image of the presentation.</param>
    /// <param name="box">The size of the box that is filled.</param>
    /// <param name="focus">The point of the image to keep in view; the center when <see langword="null"/>.</param>
    /// <returns>The fill.</returns>
    /// <exception cref="ArgumentException">The image states no size, or the box is empty.</exception>
    /// <remarks>Part of the mapping of <c>a:blipFill</c> (ECMA-376 Part 1).</remarks>
    public static PictureFill Cover(PresentationImage image, Size2D box, FocalPoint? focus = null)
    {
        (double picture, double frame) = Aspects(image, box);
        return Fitted(image, CropMath.Fill(picture, frame, focus ?? FocalPoint.Center));
    }

    /// <summary>Creates a fill in which the whole image shows in a box without distortion, centred, with transparent bands at two sides (FR-FMT-057).</summary>
    /// <param name="image">The image of the presentation.</param>
    /// <param name="box">The size of the box that is filled.</param>
    /// <returns>The fill.</returns>
    /// <exception cref="ArgumentException">The image states no size, or the box is empty.</exception>
    /// <remarks>Part of the mapping of <c>a:blipFill</c> (ECMA-376 Part 1).</remarks>
    public static PictureFill Contain(PresentationImage image, Size2D box)
    {
        (double picture, double frame) = Aspects(image, box);
        return Fitted(image, CropMath.Fit(picture, frame));
    }

    private static PictureFill Fitted(PresentationImage image, CropInsets crop)
    {
        return new PictureFill(new Blip(image.Reference), crop.IsNone ? null : crop.ToRelativeRect(), new StretchMode(RelativeRect.None));
    }

    private static (double Image, double Frame) Aspects(PresentationImage image, Size2D box)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (box.Width.Emu <= 0 || box.Height.Emu <= 0)
        {
            throw new ArgumentException("The box has no area.", nameof(box));
        }

        return image.NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0
            ? ((double)size.Width.Emu / size.Height.Emu, (double)box.Width.Emu / box.Height.Emu)
            : throw new ArgumentException("The image states no size.", nameof(image));
    }
}
