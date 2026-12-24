// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Pictures;

// Cropping (spec 14 section 6.4, FR-IMG-110 to FR-IMG-112, T14.09.01). Locks are not consulted (FR-IMG-021).
public partial class PictureFrame
{
    /// <summary>Sets the crop of the picture (<c>a:srcRect</c>, FR-IMG-110). A positive fraction cuts, a negative one pads.</summary>
    /// <param name="crop">The crop, each fraction of at least -1.</param>
    /// <exception cref="ArgumentException">A fraction is below -1, or two opposite fractions add up to 1 or more.</exception>
    public void SetCrop(CropInsets crop)
    {
        if (!IsValidCrop(crop))
        {
            throw new ArgumentException("A crop fraction is at least -1, and left plus right and top plus bottom are below 1.", nameof(crop));
        }

        Fill = _fill with { SourceRect = crop.IsNone ? null : crop.ToRelativeRect() };
    }

    /// <summary>Crops the image so that it covers the frame without distortion (FR-IMG-111), with zero fill-rectangle insets.</summary>
    /// <param name="focus">The point of the image that stays in view; the centre when <see langword="null"/>. <see cref="FocalPoint.Choose"/> finds the one of <see cref="FocalPointMode.Auto"/> (FR-IMG-120).</param>
    /// <exception cref="InvalidOperationException">The natural size of the image or the size of the frame is unknown.</exception>
    public void CropToFill(FocalPoint? focus = null)
    {
        (double image, double frame) = Aspects();
        ApplyCrop(CropMath.Fill(image, frame, focus ?? FocalPoint.Center));
    }

    /// <summary>Crops the image negatively so that all of it shows inside the frame without distortion (FR-IMG-112).</summary>
    /// <exception cref="InvalidOperationException">The natural size of the image or the size of the frame is unknown.</exception>
    public void CropToFit()
    {
        (double image, double frame) = Aspects();
        ApplyCrop(CropMath.Fit(image, frame));
    }

    internal static bool IsValidCrop(CropInsets crop)
    {
        const int Whole = Ratio.UnitsPerWhole;
        return crop.Left.Units >= -Whole && crop.Top.Units >= -Whole && crop.Right.Units >= -Whole && crop.Bottom.Units >= -Whole
            && (long)crop.Left.Units + crop.Right.Units < Whole && (long)crop.Top.Units + crop.Bottom.Units < Whole;
    }

    private void ApplyCrop(CropInsets crop)
    {
        Fill = _fill with { SourceRect = crop.IsNone ? null : crop.ToRelativeRect(), Mode = new StretchMode(RelativeRect.None) };
    }

    private (double Image, double Frame) Aspects()
    {
        Size2D natural = RequireNaturalSize();
        Size2D frame = RequireFrame().Extent;
        return ((double)natural.Width.Emu / natural.Height.Emu, (double)frame.Width.Emu / frame.Height.Emu);
    }

    private Size2D RequireNaturalSize()
    {
        return NaturalSize is { } size && size.Width.Emu > 0 && size.Height.Emu > 0
            ? size
            : throw new InvalidOperationException("The natural size of the image of " + DiagnosticName + " is unknown: it has no image of the presentation, or the image states no size.");
    }

    private (Point2D Offset, Size2D Extent) RequireFrame()
    {
        Size2D? extent = FrameExtent;
        if (extent is not { } size || size.Width.Emu <= 0 || size.Height.Emu <= 0)
        {
            throw new InvalidOperationException(DiagnosticName + " has no frame of a known size.");
        }

        return (GetEffectiveFrame().Value.Offset, size);
    }
}
