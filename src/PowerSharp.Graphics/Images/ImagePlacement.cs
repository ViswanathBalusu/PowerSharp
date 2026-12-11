// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// Builds the matrix of a <see cref="Commands.Opcode.DrawImage"/> command from the placement of a picture on the page: the transform that maps the
/// unit square of the image onto the destination parallelogram (spec 03 sections 4.1 and 4.6, FR-DLS-055).
/// </summary>
/// <remarks>
/// <para>
/// The unit square has its origin at the top-left corner of the image, x to the right and y down, like the page. The point <c>(0, 0)</c> is the
/// top-left corner of the picture, <c>(1, 0)</c> the top-right corner, <c>(1, 1)</c> the bottom-right corner and <c>(0, 1)</c> the bottom-left corner.
/// Matrices use the row-vector convention of spec 03 section 3 (<c>p' = p × M</c>).
/// </para>
/// <para>
/// The order is the one of DrawingML (<c>a:xfrm</c>): the picture is mirrored inside its rectangle first, then rotated clockwise about the center of the
/// rectangle. Every entry is computed in double precision with a fixed order of operations and converted to <see cref="float"/> once, so the result is
/// the same on every platform; the sine and cosine come from <see cref="Angle.SinCos"/>, which is exact for multiples of 90 degrees.
/// </para>
/// </remarks>
public static class ImagePlacement
{
    /// <summary>
    /// Builds the matrix that maps the unit square of an image onto the rectangle <paramref name="destination"/>, mirrored and rotated about the center of the
    /// rectangle.
    /// </summary>
    /// <param name="destination">The rectangle of the picture on the page, before rotation, in points; finite, with a width and height that are not negative.</param>
    /// <param name="rotation">The clockwise rotation about the center of <paramref name="destination"/>; any angle, which is not normalized.</param>
    /// <param name="flipHorizontal"><see langword="true"/> to mirror the picture left to right inside its rectangle before it is rotated.</param>
    /// <param name="flipVertical"><see langword="true"/> to mirror the picture top to bottom inside its rectangle before it is rotated.</param>
    /// <returns>
    /// The matrix. Without rotation or flip it scales the unit square to <paramref name="destination"/>; a rectangle with a zero width or height gives a
    /// singular matrix, which the display-list builder drops (PS0304). No entry is negative zero.
    /// </returns>
    /// <exception cref="System.ArgumentOutOfRangeException"><paramref name="destination"/> has a component that is NaN or infinite, or a negative width or height.</exception>
    public static Matrix3x2 Map(RectangleF destination, Angle rotation = default, bool flipHorizontal = false, bool flipVertical = false)
    {
        PaintChecks.RequireRectangle(destination, nameof(destination), positiveSize: false);

        double width = destination.Width;
        double height = destination.Height;
        double left = destination.X;
        double top = destination.Y;
        double centerX = left + (width / 2.0);
        double centerY = top + (height / 2.0);

        // Unit square to the mirrored rectangle: u -> left + u * width, or (left + width) - u * width when mirrored.
        double scaleX = flipHorizontal ? 0.0 - width : width;
        double scaleY = flipVertical ? 0.0 - height : height;
        double originX = flipHorizontal ? left + width : left;
        double originY = flipVertical ? top + height : top;

        // Rotation about the center, as Affine.Rotation builds it: p' = p × [cos sin; -sin cos] + (c - c × R).
        (double sin, double cos) = rotation.SinCos();
        double rotationX = (centerX - (centerX * cos)) + (centerY * sin);
        double rotationY = (centerY - (centerX * sin)) - (centerY * cos);

        double m11 = scaleX * cos;
        double m12 = scaleX * sin;
        double m21 = (0.0 - scaleY) * sin;
        double m22 = scaleY * cos;
        double m31 = (originX * cos) - (originY * sin) + rotationX;
        double m32 = (originX * sin) + (originY * cos) + rotationY;
        return new Matrix3x2(Entry(m11), Entry(m12), Entry(m21), Entry(m22), Entry(m31), Entry(m32));
    }

    // Negative zero becomes positive zero, so that equal placements are equal bit by bit.
    private static float Entry(double value)
    {
        return value == 0.0 ? 0f : (float)value;
    }
}
