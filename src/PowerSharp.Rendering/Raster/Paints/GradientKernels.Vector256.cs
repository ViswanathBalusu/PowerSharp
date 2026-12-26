// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Paints;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The <see cref="Vector256"/> kernels of the linear, radial and rectangle gradients (spec 25, NFR-RAS-009, RR-RAS-012, T25.17.02): eight pixels per step, each a parameter t and an entry of the
/// gradient table.
/// </summary>
/// <remarks>
/// Every lane computes its pixel from the pixel position, never from the lane before it, with the float32 operations of the scalar shader in the same order, and no operation is fused with another. So
/// the entries are those of the scalar code bit for bit. A kernel shades the whole vectors of a span and returns the number of pixels done; the shader does the rest with a narrower kernel.
/// </remarks>
internal static class GradientKernels
{
    /// <summary>The number of pixels per step.</summary>
    internal const int Lanes = 8;

    /// <summary>Shades the whole vectors of a span with a linear gradient.</summary>
    /// <param name="mapper">The map from the device to paint space.</param>
    /// <param name="axis">The axis of the gradient.</param>
    /// <param name="extend">What is painted outside of the axis.</param>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="pixels">Receives the premultiplied colors.</param>
    /// <param name="table">The gradient table.</param>
    /// <returns>The number of pixels done.</returns>
    internal static int LinearVector256(in PaintSpaceMapper mapper, in LinearAxis axis, ExtendMode extend, int x, int y, Span<uint> pixels, ReadOnlySpan<uint> table)
    {
        var row = new Row(in mapper, y);
        var startX = Vector256.Create(axis.StartX);
        var startY = Vector256.Create(axis.StartY);
        var axisX = Vector256.Create(axis.X);
        var axisY = Vector256.Create(axis.Y);
        var length2 = Vector256.Create(axis.Length2);
        int i = 0;
        for (; i <= pixels.Length - Lanes; i += Lanes)
        {
            row.Map(x + i, out Vector256<float> paintX, out Vector256<float> paintY);
            Vector256<float> t = (((paintX - startX) * axisX) + ((paintY - startY) * axisY)) / length2;
            Lookup(ExtendMapping.Map(t, extend), table).CopyTo(pixels[i..]);
        }

        return i;
    }

    /// <summary>Shades the whole vectors of a span with a gradient between two circles.</summary>
    /// <param name="mapper">The map from the device to paint space.</param>
    /// <param name="circles">The circles.</param>
    /// <param name="extend">What is painted outside of them.</param>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="pixels">Receives the premultiplied colors, 0 where no circle passes.</param>
    /// <param name="table">The gradient table.</param>
    /// <returns>The number of pixels done.</returns>
    internal static int RadialVector256(in PaintSpaceMapper mapper, in RadialCircles circles, ExtendMode extend, int x, int y, Span<uint> pixels, ReadOnlySpan<uint> table)
    {
        var row = new Row(in mapper, y);
        var focalX = Vector256.Create(circles.FocalX);
        var focalY = Vector256.Create(circles.FocalY);
        int i = 0;
        for (; i <= pixels.Length - Lanes; i += Lanes)
        {
            row.Map(x + i, out Vector256<float> paintX, out Vector256<float> paintY);
            Vector256<float> valid = Solve(in circles, paintX - focalX, paintY - focalY, out Vector256<float> s);
            (Lookup(ExtendMapping.Map(s, extend), table) & valid.AsUInt32()).CopyTo(pixels[i..]);
        }

        return i;
    }

    /// <summary>Shades the whole vectors of a span with a rectangle gradient.</summary>
    /// <param name="mapper">The map from the device to paint space.</param>
    /// <param name="horizontal">The horizontal axis.</param>
    /// <param name="vertical">The vertical axis.</param>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="pixels">Receives the premultiplied colors.</param>
    /// <param name="table">The gradient table.</param>
    /// <returns>The number of pixels done.</returns>
    internal static int RectVector256(in PaintSpaceMapper mapper, in RectAxis horizontal, in RectAxis vertical, int x, int y, Span<uint> pixels, ReadOnlySpan<uint> table)
    {
        var row = new Row(in mapper, y);
        int i = 0;
        for (; i <= pixels.Length - Lanes; i += Lanes)
        {
            row.Map(x + i, out Vector256<float> paintX, out Vector256<float> paintY);
            Vector256<float> tx = Ratio(in horizontal, paintX);
            Vector256<float> ty = Ratio(in vertical, paintY);
            Lookup(Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(tx, ty), tx, ty), table).CopyTo(pixels[i..]);
        }

        return i;
    }

    // RadialGradientShader.TrySolve in every lane; the result is the mask of the lanes that have a circle.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Solve(in RadialCircles circles, Vector256<float> qx, Vector256<float> qy, out Vector256<float> s)
    {
        Vector256<float> zero = Vector256<float>.Zero;
        Vector256<float> b = ((qx * Vector256.Create(circles.Dx)) + (qy * Vector256.Create(circles.Dy))) + Vector256.Create(circles.R0Dr);
        Vector256<float> c = ((qx * qx) + (qy * qy)) - Vector256.Create(circles.R0Squared);
        if (circles.A == 0f)
        {
            s = c / (Vector256.Create(2f) * b);
            return Vector256.AndNot(IsValid(in circles, s), Vector256.Equals(b, zero));
        }

        var a = Vector256.Create(circles.A);
        Vector256<float> covering = circles.IsCovering ? Vector256<float>.AllBitsSet : zero;
        Vector256<float> discriminant = (b * b) - (a * c);
        var isReal = Vector256.GreaterThanOrEqual(discriminant, zero);

        // Where no circle passes the discriminant is taken as 0; the lane counts only if the circles cover the plane.
        var root = Vector256.Sqrt(discriminant & isReal);
        var k = Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(b, zero), b + root, b - root);
        Vector256<float> first = k / a;
        Vector256<float> second = c / k;
        var isFirstLarger = Vector256.GreaterThanOrEqual(first, second);
        var larger = Vector256.ConditionalSelect(isFirstLarger, first, second);
        var smaller = Vector256.ConditionalSelect(isFirstLarger, second, first);
        Vector256<float> isLargerValid = IsValid(in circles, larger);
        var isKZero = Vector256.Equals(k, zero);
        s = Vector256.AndNot(Vector256.ConditionalSelect(isLargerValid, larger, smaller), isKZero);

        // Where k is 0 the parameter is 0, and the lane needs that one to be valid.
        var valid = Vector256.ConditionalSelect(isKZero, IsValid(in circles, zero), isLargerValid | IsValid(in circles, smaller));
        return (valid & isReal) | covering;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> IsValid(in RadialCircles circles, Vector256<float> s)
    {
        return IsFinite(s) & Vector256.GreaterThanOrEqual(Vector256.Create(circles.R0) + (s * Vector256.Create(circles.Dr)), Vector256<float>.Zero);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> IsFinite(Vector256<float> value)
    {
        return Vector256.LessThan(Vector256.Abs(value), Vector256.Create(float.PositiveInfinity));
    }

    // RectAxis.Ratio in every lane.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Ratio(in RectAxis axis, Vector256<float> value)
    {
        var one = Vector256.Create(1f);
        var focusMin = Vector256.Create(axis.FocusMin);
        var focusMax = Vector256.Create(axis.FocusMax);
        var isBelow = Vector256.LessThan(value, focusMin);
        Vector256<float> isOutside = isBelow | Vector256.GreaterThan(value, focusMax);
        var distance = Vector256.ConditionalSelect(isBelow, focusMin - value, value - focusMax);
        var room = Vector256.ConditionalSelect(isBelow, Vector256.Create(axis.RoomMin), Vector256.Create(axis.RoomMax));
        Vector256<float> ratio = distance / room;
        Vector256<float> isPart = Vector256.LessThan(ratio, one) & Vector256.GreaterThan(room, Vector256<float>.Zero);
        return Vector256.ConditionalSelect(isPart, ratio, one) & isOutside;
    }

    // GradientLut.IndexOf in every lane, whose clamps a mapped value in [0, 1] never needs, and the entries.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> Lookup(Vector256<float> t, ReadOnlySpan<uint> table)
    {
        var index = Vector256.ConvertToInt32((t * Vector256.Create((float)GradientLut.LastIndex)) + Vector256.Create(0.5f));
        Vector128<int> low = index.GetLower();
        Vector128<int> high = index.GetUpper();
        return Vector256.Create(
            Vector128.Create(table[low.GetElement(0)], table[low.GetElement(1)], table[low.GetElement(2)], table[low.GetElement(3)]),
            Vector128.Create(table[high.GetElement(0)], table[high.GetElement(1)], table[high.GetElement(2)], table[high.GetElement(3)]));
    }

    /// <summary>The axis of a linear gradient in paint space.</summary>
    /// <param name="StartX">The horizontal position where t is 0.</param>
    /// <param name="StartY">The vertical position where t is 0.</param>
    /// <param name="X">The horizontal extent of the axis.</param>
    /// <param name="Y">The vertical extent of the axis.</param>
    /// <param name="Length2">The square of its length.</param>
    internal readonly record struct LinearAxis(float StartX, float StartY, float X, float Y, float Length2);

    /// <summary>The numbers of a gradient between two circles, as <see cref="RadialGradientShader"/> describes them.</summary>
    /// <param name="FocalX">The horizontal position of the center of the first circle.</param>
    /// <param name="FocalY">The vertical position of the center of the first circle.</param>
    /// <param name="R0">The radius of the first circle.</param>
    /// <param name="Dx">The horizontal distance of the centers.</param>
    /// <param name="Dy">The vertical distance of the centers.</param>
    /// <param name="Dr">The difference of the radii.</param>
    /// <param name="A">The coefficient of the square in the equation of the parameter.</param>
    /// <param name="R0Dr">The product of <paramref name="R0"/> and <paramref name="Dr"/>.</param>
    /// <param name="R0Squared">The square of <paramref name="R0"/>.</param>
    internal readonly record struct RadialCircles(float FocalX, float FocalY, float R0, float Dx, float Dy, float Dr, float A, float R0Dr, float R0Squared)
    {
        /// <summary>Gets a value indicating whether one circle lies in the other, so that every point has a circle.</summary>
        internal bool IsCovering => A < 0f;
    }

    /// <summary>One axis of a rectangle gradient: the two focus edges and the room between each of them and the matching bound.</summary>
    /// <param name="FocusMin">The lower focus edge.</param>
    /// <param name="FocusMax">The upper focus edge.</param>
    /// <param name="RoomMin">The room below the focus.</param>
    /// <param name="RoomMax">The room above the focus.</param>
    internal readonly record struct RectAxis(float FocusMin, float FocusMax, float RoomMin, float RoomMax);

    // PaintSpaceMapper.Map for the pixels of one row, with the same order of the sums.
    private readonly struct Row
    {
        private readonly Vector256<float> _originX;
        private readonly Vector256<float> _originY;
        private readonly Vector256<float> _stepX;
        private readonly Vector256<float> _stepY;
        private readonly Vector256<float> _rowX;
        private readonly Vector256<float> _rowY;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Row(in PaintSpaceMapper mapper, int y)
        {
            float cy = y + 0.5f;
            _originX = Vector256.Create(mapper.OriginX);
            _originY = Vector256.Create(mapper.OriginY);
            _stepX = Vector256.Create(mapper.DxX);
            _stepY = Vector256.Create(mapper.DxY);
            _rowX = Vector256.Create(cy * mapper.DyX);
            _rowY = Vector256.Create(cy * mapper.DyY);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Map(int x, out Vector256<float> paintX, out Vector256<float> paintY)
        {
            Vector256<float> cx = Vector256.ConvertToSingle(Vector256.Create(x) + Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7)) + Vector256.Create(0.5f);
            paintX = (_originX + (cx * _stepX)) + _rowX;
            paintY = (_originY + (cx * _stepY)) + _rowY;
        }
    }
}
