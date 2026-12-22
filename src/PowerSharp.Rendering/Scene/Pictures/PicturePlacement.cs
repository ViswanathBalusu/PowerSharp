// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where a stretched picture lies in its box (spec 24 section 6.9).</summary>
/// <param name="Destination">The rectangle that the cropped picture is stretched over: the box without the insets of the fill rectangle.</param>
/// <param name="Image">The rectangle that the whole picture covers, the cropped parts included.</param>
/// <param name="Source">
/// The part of the picture that is seen, in fractions of its size. A negative crop leaves transparent padding, so this never leaves the picture. It
/// is the crop of the image resource, which lets a materializer decode only what is seen (RR-SCN-012).
/// </param>
internal readonly record struct PicturePlacement(RectangleF Destination, RectangleF Image, RectangleF Source)
{
    /// <summary>Gets a value indicating whether nothing is drawn: the crop leaves no part of the picture, or the insets leave no room.</summary>
    internal bool IsEmpty => !(Source.Width > 0 && Source.Height > 0 && Destination.Width > 0 && Destination.Height > 0);

    /// <summary>Gets the part of <see cref="Image"/> that <see cref="Source"/> covers; it lies inside of <see cref="Destination"/>.</summary>
    internal RectangleF Visible => new(
        Image.X + (Source.X * Image.Width),
        Image.Y + (Source.Y * Image.Height),
        Source.Width * Image.Width,
        Source.Height * Image.Height);

    /// <summary>Gets the matrix from the unit square, which the seen part of the picture fills, to the box.</summary>
    internal Matrix3x2 Transform => new(Visible.Width, 0, 0, Visible.Height, Visible.X, Visible.Y);

    /// <summary>Places a picture.</summary>
    /// <param name="box">The box.</param>
    /// <param name="insets">The fill rectangle as fractions of the box; a negative inset reaches beyond the box.</param>
    /// <param name="crop">The source rectangle as fractions of the picture.</param>
    internal static PicturePlacement Of(RectangleF box, RelativeRect insets, RelativeRect crop)
    {
        (double left, double right) = (insets.Left.ToFraction(), insets.Right.ToFraction());
        (double top, double bottom) = (insets.Top.ToFraction(), insets.Bottom.ToFraction());
        double x = box.X + (left * box.Width);
        double y = box.Y + (top * box.Height);
        double width = box.Width * (1 - left - right);
        double height = box.Height * (1 - top - bottom);
        var destination = new RectangleF((float)x, (float)y, (float)width, (float)height);
        RectangleF source = GetSource(crop);
        if (source.Width <= 0 || source.Height <= 0)
        {
            return new PicturePlacement(destination, destination, source);
        }

        double imageWidth = width / GetWidth(crop);
        double imageHeight = height / GetHeight(crop);
        var image = new RectangleF(
            (float)(x - (crop.Left.ToFraction() * imageWidth)),
            (float)(y - (crop.Top.ToFraction() * imageHeight)),
            (float)imageWidth,
            (float)imageHeight);
        return new PicturePlacement(destination, image, source);
    }

    /// <summary>Gets the part of the picture that a crop leaves; it is empty, with a size of 0, when that is nothing.</summary>
    internal static RectangleF GetSource(RelativeRect crop)
    {
        double left = Math.Max(0, crop.Left.ToFraction());
        double top = Math.Max(0, crop.Top.ToFraction());
        double right = Math.Min(1, 1 - crop.Right.ToFraction());
        double bottom = Math.Min(1, 1 - crop.Bottom.ToFraction());
        return right > left && bottom > top ? new RectangleF((float)left, (float)top, (float)(right - left), (float)(bottom - top)) : default;
    }

    /// <summary>Gets the width of the source rectangle, which is more than 1 with negative crops.</summary>
    internal static double GetWidth(RelativeRect crop)
    {
        return 1 - crop.Left.ToFraction() - crop.Right.ToFraction();
    }

    /// <summary>Gets the height of the source rectangle, which is more than 1 with negative crops.</summary>
    internal static double GetHeight(RelativeRect crop)
    {
        return 1 - crop.Top.ToFraction() - crop.Bottom.ToFraction();
    }
}
