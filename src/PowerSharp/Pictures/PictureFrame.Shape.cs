// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Pictures;

// Cropping to an aspect ratio or a shape, and resetting (spec 14 FR-IMG-113 to FR-IMG-115, T14.09.02).
public partial class PictureFrame
{
    /// <summary>
    /// Gives the frame an aspect ratio about its centre, keeping its width when the new ratio is wider and its height when it is narrower,
    /// and crops the image to fill it (FR-IMG-113). One change.
    /// </summary>
    /// <param name="aspect">The width over the height, positive.</param>
    /// <param name="focus">The point of the image that stays in view; the centre when <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="aspect"/> is not a positive finite number.</exception>
    /// <exception cref="InvalidOperationException">The natural size of the image or the size of the frame is unknown.</exception>
    public void CropToAspectRatio(double aspect, FocalPoint? focus = null)
    {
        if (!double.IsFinite(aspect) || aspect <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(aspect), aspect, "An aspect ratio is a positive number: width over height.");
        }

        Size2D natural = RequireNaturalSize();
        (Point2D offset, Size2D extent) = RequireFrame();
        long width = extent.Width.Emu;
        long height = extent.Height.Emu;
        if (aspect > (double)width / height)
        {
            height = Emu(width / aspect);
        }
        else
        {
            width = Emu(height * aspect);
        }

        using var batch = ChangeBatch.Begin(this);
        var location = new Point2D(
            new Length(offset.X.Emu + ((extent.Width.Emu - width) / 2)),
            new Length(offset.Y.Emu + ((extent.Height.Emu - height) / 2)));
        Transform = new DeclaredTransform(location, new Size2D(new Length(width), new Length(height)), null, null, null);
        ApplyCrop(CropMath.Fill((double)natural.Width.Emu / natural.Height.Emu, (double)width / height, focus ?? FocalPoint.Center));
    }

    /// <summary>Gives the frame a preset geometry and keeps the crop, as "Crop to Shape" does (FR-IMG-114).</summary>
    /// <param name="preset">The preset.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a preset.</exception>
    public void CropToShape(PresetShape preset)
    {
        ModelProperty.ThrowIfUndefined(preset, nameof(preset));
        using var batch = ChangeBatch.Begin(this);
        DeclaredGeometry = PresetGeometry.Create(preset);
    }

    /// <summary>Clears the crop and the fill-rectangle insets (FR-IMG-115).</summary>
    public void ResetCrop()
    {
        Fill = _fill with { SourceRect = null, Mode = _fill.Mode is StretchMode ? new StretchMode(RelativeRect.None) : _fill.Mode };
    }

    /// <summary>Sizes the frame from the natural size of the visible part of the image, keeping the top-left corner (FR-IMG-115).</summary>
    /// <param name="mode">Which size it takes.</param>
    /// <exception cref="InvalidOperationException">The natural size of the image is unknown, the crop leaves nothing visible, or the frame has no size.</exception>
    public void ResetSize(ResetSizeMode mode = ResetSizeMode.NaturalSize)
    {
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        (double width, double height) = VisibleSize();
        (Point2D offset, Size2D extent) = RequireFrame();
        switch (mode)
        {
            case ResetSizeMode.KeepWidth:
                height *= extent.Width.Emu / width;
                width = extent.Width.Emu;
                break;
            case ResetSizeMode.KeepHeight:
                width *= extent.Height.Emu / height;
                height = extent.Height.Emu;
                break;
            case ResetSizeMode.NaturalSizeFitToSlide when Presentation is { } presentation:
                var slide = new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height);
                double scale = Math.Min(1.0, Math.Min(slide.Width.Emu / width, slide.Height.Emu / height));
                width *= scale;
                height *= scale;
                break;
        }

        Transform = new DeclaredTransform(offset, new Size2D(new Length(Emu(width)), new Length(Emu(height))), null, null, null);
    }

    // The natural size of the part of the image that the crop leaves, in EMU.
    private (double Width, double Height) VisibleSize()
    {
        Size2D natural = RequireNaturalSize();
        var crop = CropInsets.FromRelativeRect(_fill.SourceRect ?? RelativeRect.None);
        double width = natural.Width.Emu * (Ratio.UnitsPerWhole - (double)crop.Left.Units - crop.Right.Units) / Ratio.UnitsPerWhole;
        double height = natural.Height.Emu * (Ratio.UnitsPerWhole - (double)crop.Top.Units - crop.Bottom.Units) / Ratio.UnitsPerWhole;
        return width > 0 && height > 0 ? (width, height) : throw new InvalidOperationException("The crop of " + DiagnosticName + " leaves nothing visible.");
    }

    private static long Emu(double value)
    {
        return (long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 1, int.MaxValue);
    }
}
