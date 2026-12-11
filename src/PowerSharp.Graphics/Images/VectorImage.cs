// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// Geometry of vector image resources (EMF, WMF and SVG, interpreted by chapter 14 into a sub-list) for a <see cref="Commands.Opcode.DrawImage"/>
/// command (spec 03 section 4.6, FR-DLS-051 and FR-DLS-055).
/// </summary>
/// <remarks>
/// <para>
/// The sub-list of a vector image (<see cref="ImageResource.VectorContent"/>) is drawn in the intrinsic coordinate space of the image: points, origin at the top-left
/// corner, x to the right and y down, the extent <c>(0, 0)</c> to <see cref="ImageResource.VectorSize"/>. A backend that can draw sub-lists draws it with
/// <see cref="DestinationTransform(ImageResource, Matrix3x2)"/> as the transform and clips it to <see cref="VisibleBounds"/>; where the crop extends beyond the
/// image the clip shows transparent padding. A backend that cannot draw sub-lists, and every draw that needs pixels because the image has effects, asks the image
/// materializer (FR-DLS-053) for a raster rendering of the resource at <see cref="RasterFallbackSize"/>.
/// </para>
/// <para>
/// All matrices use the row-vector convention of spec 03 section 3 (<c>p' = p × M</c>). Entries are computed in double precision with a fixed order of
/// operations and converted to <see cref="float"/> once, so the results are the same on every platform.
/// </para>
/// </remarks>
public static class VectorImage
{
    // A destination length within this many pixels above a whole number counts as that whole number, which absorbs the rounding error of float matrices.
    private const double PixelTolerance = 1e-3;

    /// <summary>
    /// Gets the rectangle of the intrinsic space that the image shows: the crop of the resource scaled to the intrinsic size.
    /// </summary>
    /// <param name="resource">A vector image resource.</param>
    /// <returns>
    /// The visible rectangle in points. Without a crop it is <c>(0, 0)</c> to the intrinsic size; a crop that extends beyond the image gives a rectangle
    /// that extends beyond that extent.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="resource"/> is not a vector image.</exception>
    public static RectangleF VisibleBounds(ImageResource resource)
    {
        SizeF size = RequireVector(resource);
        RectangleF crop = resource.Crop;
        return new RectangleF(
            Entry((double)crop.X * size.Width),
            Entry((double)crop.Y * size.Height),
            (float)((double)crop.Width * size.Width),
            (float)((double)crop.Height * size.Height));
    }

    /// <summary>
    /// Builds the transform that draws the sub-list of a vector image into the unit square of a <see cref="Commands.Opcode.DrawImage"/> command and on to its
    /// destination: the visible rectangle of the image (<see cref="VisibleBounds"/>) maps to the unit square, which <paramref name="drawMatrix"/> maps to the
    /// destination.
    /// </summary>
    /// <param name="resource">A vector image resource.</param>
    /// <param name="drawMatrix">The matrix of the command: it maps the unit square to the destination parallelogram; finite entries (a singular matrix is accepted).</param>
    /// <returns>The matrix that maps points of the intrinsic space of the image to the destination space of <paramref name="drawMatrix"/>; no entry is negative zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="resource"/> is not a vector image.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="drawMatrix"/> has an entry that is NaN or infinite.</exception>
    public static Matrix3x2 DestinationTransform(ImageResource resource, Matrix3x2 drawMatrix)
    {
        return DestinationTransform(resource, drawMatrix, new RectangleF(0f, 0f, 1f, 1f));
    }

    /// <summary>
    /// Builds the transform of <see cref="DestinationTransform(ImageResource, Matrix3x2)"/> for a command whose normalized source rectangle selects a part of the
    /// cropped image: that part, not the whole visible rectangle, maps to the unit square.
    /// </summary>
    /// <param name="resource">A vector image resource.</param>
    /// <param name="drawMatrix">The matrix of the command: it maps the unit square to the destination parallelogram; finite entries (a singular matrix is accepted).</param>
    /// <param name="sourceRect">
    /// The normalized source rectangle of the command, relative to the cropped image: <c>(0, 0, 1, 1)</c> is the whole visible rectangle. Finite, with a positive width and
    /// height; it may extend beyond [0, 1].
    /// </param>
    /// <returns>The matrix that maps points of the intrinsic space of the image to the destination space of <paramref name="drawMatrix"/>; no entry is negative zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="resource"/> is not a vector image.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="drawMatrix"/> has an entry that is NaN or infinite, or <paramref name="sourceRect"/> is not finite or has no positive size.</exception>
    public static Matrix3x2 DestinationTransform(ImageResource resource, Matrix3x2 drawMatrix, RectangleF sourceRect)
    {
        SizeF size = RequireVector(resource);
        PaintChecks.RequireRectangle(sourceRect, nameof(sourceRect), positiveSize: true);
        drawMatrix = PaintChecks.ResolveTransform(drawMatrix, nameof(drawMatrix));

        // The part of the intrinsic space that fills the unit square.
        RectangleF crop = resource.Crop;
        double cropWidth = (double)crop.Width * size.Width;
        double cropHeight = (double)crop.Height * size.Height;
        double sourceX = ((double)crop.X * size.Width) + (sourceRect.X * cropWidth);
        double sourceY = ((double)crop.Y * size.Height) + (sourceRect.Y * cropHeight);
        double sourceWidth = sourceRect.Width * cropWidth;
        double sourceHeight = sourceRect.Height * cropHeight;

        // Intrinsic space to the unit square: x' = (x - sourceX) / sourceWidth, y' = (y - sourceY) / sourceHeight.
        double scaleX = 1.0 / sourceWidth;
        double scaleY = 1.0 / sourceHeight;
        double translateX = (0.0 - sourceX) * scaleX;
        double translateY = (0.0 - sourceY) * scaleY;

        // Followed by the matrix of the command.
        double m11 = scaleX * drawMatrix.M11;
        double m12 = scaleX * drawMatrix.M12;
        double m21 = scaleY * drawMatrix.M21;
        double m22 = scaleY * drawMatrix.M22;
        double m31 = (translateX * drawMatrix.M11) + (translateY * drawMatrix.M21) + drawMatrix.M31;
        double m32 = (translateX * drawMatrix.M12) + (translateY * drawMatrix.M22) + drawMatrix.M32;
        return new Matrix3x2(Entry(m11), Entry(m12), Entry(m21), Entry(m22), Entry(m31), Entry(m32));
    }

    /// <summary>
    /// Gets the pixel size at which the raster fallback of a vector image is requested: the lengths of the two sides of the destination parallelogram in device pixels,
    /// rounded up.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pass the result as the target size of the image materializer (FR-DLS-053), which buckets it. The width is the length of the image of the unit x vector and the
    /// height the length of the image of the unit y vector, so a rotation or a flip does not change the size; a skew gives the side lengths, not the extent of the
    /// bounding box. A length counts as the whole number below it when it exceeds that number by less than 0.001. A side that has no length gives 0, an empty size:
    /// there is nothing to draw. A side longer than <see cref="int.MaxValue"/> pixels is limited to that value, so the caller applies its resource limits
    /// (<c>MaxImageDimension</c>, <c>MaxRenderPixels</c>) to the result.
    /// </para>
    /// </remarks>
    /// <param name="unitToDevice">The matrix that maps the unit square of the command to device pixels: the matrix of the command followed by the transform of the page to the device; finite entries.</param>
    /// <returns>The pixel size of the destination.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unitToDevice"/> has an entry that is NaN or infinite.</exception>
    public static Size2I RasterFallbackSize(Matrix3x2 unitToDevice)
    {
        unitToDevice = PaintChecks.ResolveTransform(unitToDevice, nameof(unitToDevice));
        double width = Math.Sqrt(((double)unitToDevice.M11 * unitToDevice.M11) + ((double)unitToDevice.M12 * unitToDevice.M12));
        double height = Math.Sqrt(((double)unitToDevice.M21 * unitToDevice.M21) + ((double)unitToDevice.M22 * unitToDevice.M22));
        return new Size2I(Pixels(width), Pixels(height));
    }

    private static int Pixels(double length)
    {
        double pixels = Math.Ceiling(length - PixelTolerance);
        if (pixels <= 0.0)
        {
            return 0;
        }

        return pixels >= int.MaxValue ? int.MaxValue : (int)pixels;
    }

    private static SizeF RequireVector(ImageResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (resource.VectorSize is not { } size)
        {
            throw new ArgumentException("The resource is not a vector image.", nameof(resource));
        }

        return size;
    }

    // Negative zero becomes positive zero, so that equal transforms are equal bit by bit.
    private static float Entry(double value)
    {
        return value == 0.0 ? 0f : (float)value;
    }
}
