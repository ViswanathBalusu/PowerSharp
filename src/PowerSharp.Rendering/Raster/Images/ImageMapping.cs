// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Maps the pixel centres of the device to the texel space of a materialized image (spec 25 section 4.8, FR-RAS-170, FR-RAS-174,
/// T25.04.01): the device matrix takes the unit square to the destination, its inverse (in double) gives (u, v) in the unit square,
/// which is placed in the normalized source rectangle and scaled by the size of the image.
/// </summary>
/// <remarks>Only additions, products and quotients of doubles are used, so the result is the same on every machine.</remarks>
internal readonly struct ImageMapping
{
    // A source rectangle edge that lands on a texel boundary up to the rounding of its float fraction does not take in the next texel.
    private const double EdgeTolerance = 1e-3;

    private readonly double _a;
    private readonly double _b;
    private readonly double _c;
    private readonly double _d;
    private readonly double _e;
    private readonly double _f;
    private readonly double _determinant;
    private readonly double _sourceX;
    private readonly double _sourceY;
    private readonly double _sourceWidth;
    private readonly double _sourceHeight;

    private ImageMapping(Matrix3x2 device, RectangleF sourceRect, Size2I image, double determinant)
    {
        _a = device.M11;
        _b = device.M12;
        _c = device.M21;
        _d = device.M22;
        _e = device.M31;
        _f = device.M32;
        _determinant = determinant;
        _sourceX = (double)sourceRect.X * image.Width;
        _sourceY = (double)sourceRect.Y * image.Height;
        _sourceWidth = (double)sourceRect.Width * image.Width;
        _sourceHeight = (double)sourceRect.Height * image.Height;
        (FirstColumn, LastColumn) = TexelRange(_sourceX, _sourceWidth, image.Width);
        (FirstRow, LastRow) = TexelRange(_sourceY, _sourceHeight, image.Height);
        (Left, Right) = CoveredRange(_sourceX, _sourceWidth, image.Width);
        (Top, Bottom) = CoveredRange(_sourceY, _sourceHeight, image.Height);
    }

    /// <summary>Gets the left edge, in the unit square, of the part that shows the image. A source rectangle that goes beyond the image leaves transparent padding around it.</summary>
    internal float Left { get; }

    /// <summary>Gets the top edge of the part that shows the image.</summary>
    internal float Top { get; }

    /// <summary>Gets the right edge of the part that shows the image; at most <see cref="Left"/> when the source rectangle lies beside the image.</summary>
    internal float Right { get; }

    /// <summary>Gets the bottom edge of the part that shows the image; at most <see cref="Top"/> when the source rectangle lies above or below the image.</summary>
    internal float Bottom { get; }

    /// <summary>Gets the first texel column that sampling may read.</summary>
    internal int FirstColumn { get; }

    /// <summary>Gets the last texel column that sampling may read.</summary>
    internal int LastColumn { get; }

    /// <summary>Gets the first texel row that sampling may read.</summary>
    internal int FirstRow { get; }

    /// <summary>Gets the last texel row that sampling may read.</summary>
    internal int LastRow { get; }

    /// <summary>Tells whether an image drawn with a matrix and a source rectangle draws anything.</summary>
    /// <param name="device">The matrix from the unit square to the device.</param>
    /// <param name="sourceRect">The normalized source rectangle.</param>
    /// <returns><see langword="false"/> for a matrix without inverse and an empty or non-finite source rectangle.</returns>
    internal static bool IsDrawable(Matrix3x2 device, RectangleF sourceRect)
    {
        return sourceRect.IsFinite && sourceRect.Width > 0f && sourceRect.Height > 0f && Affine.TryInvert(device, out _);
    }

    /// <summary>Creates the mapping.</summary>
    /// <param name="device">The matrix from the unit square to the device.</param>
    /// <param name="sourceRect">The normalized source rectangle.</param>
    /// <param name="image">The size of the materialized image.</param>
    /// <param name="mapping">The mapping when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when nothing is drawn (<see cref="IsDrawable"/>).</returns>
    internal static bool TryCreate(Matrix3x2 device, RectangleF sourceRect, Size2I image, out ImageMapping mapping)
    {
        mapping = default;
        if (image.Width < 1 || image.Height < 1 || !IsDrawable(device, sourceRect))
        {
            return false;
        }

        double determinant = ((double)device.M11 * device.M22) - ((double)device.M12 * device.M21);
        if (determinant == 0.0 || !double.IsFinite(determinant))
        {
            return false;
        }

        mapping = new ImageMapping(device, sourceRect, image, determinant);
        return true;
    }

    /// <summary>Maps the centre of a device pixel to texel space, where texel (i, j) covers [i, i + 1) × [j, j + 1).</summary>
    /// <param name="x">The device column.</param>
    /// <param name="y">The device row.</param>
    /// <param name="texelX">The horizontal texel coordinate.</param>
    /// <param name="texelY">The vertical texel coordinate.</param>
    internal void Map(int x, int y, out double texelX, out double texelY)
    {
        double dx = x + 0.5 - _e;
        double dy = y + 0.5 - _f;
        double u = ((dx * _d) - (dy * _c)) / _determinant;
        double v = ((_a * dy) - (_b * dx)) / _determinant;
        texelX = _sourceX + (u * _sourceWidth);
        texelY = _sourceY + (v * _sourceHeight);
    }

    /// <summary>Maps the centers of four pixels of a row, each lane as <see cref="Map"/> maps it.</summary>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="texelX">The horizontal texel coordinates.</param>
    /// <param name="texelY">The vertical texel coordinates.</param>
    internal void MapVector256(int x, int y, out Vector256<double> texelX, out Vector256<double> texelY)
    {
        Vector256<double> dx = (Vector256.Create((double)x) + Vector256.Create(0.0, 1.0, 2.0, 3.0)) + Vector256.Create(0.5) - Vector256.Create(_e);
        double dy = y + 0.5 - _f;
        var determinant = Vector256.Create(_determinant);
        Vector256<double> u = ((dx * Vector256.Create(_d)) - Vector256.Create(dy * _c)) / determinant;
        Vector256<double> v = (Vector256.Create(_a * dy) - (Vector256.Create(_b) * dx)) / determinant;
        texelX = Vector256.Create(_sourceX) + (u * Vector256.Create(_sourceWidth));
        texelY = Vector256.Create(_sourceY) + (v * Vector256.Create(_sourceHeight));
    }

    private static (int First, int Last) TexelRange(double start, double length, int size)
    {
        int first = (int)Math.Clamp(Math.Floor(start + EdgeTolerance), 0.0, size - 1);
        int last = (int)Math.Clamp(Math.Ceiling(start + length - EdgeTolerance) - 1.0, first, size - 1);
        return (first, last);
    }

    private static (float Low, float High) CoveredRange(double start, double length, int size)
    {
        double low = start < -EdgeTolerance ? -start / length : 0.0;
        double high = start + length > size + EdgeTolerance ? (size - start) / length : 1.0;
        return ((float)Math.Min(low, 1.0), (float)Math.Max(high, 0.0));
    }
}
