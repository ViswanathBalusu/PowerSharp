// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// Maps the pixel centres of the device to paint space (spec 25 section 4.7, FR-RAS-131, RR-RAS-001, T25.03.01): the inverse of the
/// matrix from paint space to the device, evaluated at the centre of a pixel.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint space.</b> The matrix from paint space to the device is the paint transform times the current transform
/// (<see cref="PaintSpace.Compose"/>, S03.04). Its inverse is computed in double precision by <see cref="Affine.TryInvert"/> and stored as
/// <see cref="float"/> once. A paint space that has no inverse (singular, or with a NaN or infinite entry) gives no mapper, and the
/// command draws nothing (FR-DLS-037).
/// </para>
/// <para>
/// <b>Pixel centres.</b> Pixel (i, j) covers the device square [i, i + 1) × [j, j + 1), and every sample point is its centre
/// (i + 0.5, j + 0.5) (RR-RAS-001). With the inverse written as the row-vector map p' = p × M, the paint-space point of the pixel is
/// computed directly as <c>origin + (i + 0.5) × ∂x + (j + 0.5) × ∂y</c> in single precision, where the origin is the translation of the
/// inverse, ∂x its first row and ∂y its second row, in this order and without fused multiply-add: <c>(ox + (cx × ∂xx)) + (cy × ∂yx)</c>
/// for the first coordinate and the same with the second column for the second. It is never accumulated along a span, so a pixel gets the
/// same value whatever the segmentation of its row and the width of the vector kernel that evaluates it: a vector lane performs
/// exactly these operations on the same operands (RR-RAS-012).
/// </para>
/// <para>A mapper is an immutable value and safe to share.</para>
/// </remarks>
internal readonly struct PaintSpaceMapper
{
    private readonly Matrix3x2 _inverse;

    private PaintSpaceMapper(Matrix3x2 paintToDevice, Matrix3x2 inverse)
    {
        PaintToDevice = paintToDevice;
        _inverse = inverse;
    }

    /// <summary>Gets the matrix from paint space to the device: the paint transform times the current transform.</summary>
    internal Matrix3x2 PaintToDevice { get; }

    /// <summary>Gets the matrix from the device to paint space, computed in double precision and stored as float.</summary>
    internal Matrix3x2 DeviceToPaint => _inverse;

    /// <summary>Gets the first coordinate of the paint-space point of device (0, 0), the origin of the evaluation.</summary>
    internal float OriginX => _inverse.M31;

    /// <summary>Gets the second coordinate of the paint-space point of device (0, 0), the origin of the evaluation.</summary>
    internal float OriginY => _inverse.M32;

    /// <summary>Gets the change of the first paint-space coordinate for one pixel to the right (∂x of the first coordinate).</summary>
    internal float DxX => _inverse.M11;

    /// <summary>Gets the change of the second paint-space coordinate for one pixel to the right (∂x of the second coordinate).</summary>
    internal float DxY => _inverse.M12;

    /// <summary>Gets the change of the first paint-space coordinate for one pixel down (∂y of the first coordinate).</summary>
    internal float DyX => _inverse.M21;

    /// <summary>Gets the change of the second paint-space coordinate for one pixel down (∂y of the second coordinate).</summary>
    internal float DyY => _inverse.M22;

    /// <summary>Creates the mapper of a paint drawn under a transform.</summary>
    /// <param name="paint">The paint, whose transform is composed with <paramref name="currentTransform"/>.</param>
    /// <param name="currentTransform">The transform from the space of the command to the device.</param>
    /// <param name="mapper">The mapper when the method returns <see langword="true"/>; the default mapper otherwise.</param>
    /// <returns><see langword="false"/> when the paint space cannot be inverted and the command must draw nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(Paint paint, Matrix3x2 currentTransform, out PaintSpaceMapper mapper)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (!PaintSpace.TryCompute(paint, currentTransform, out Matrix3x2 paintToDevice))
        {
            mapper = default;
            return false;
        }

        return TryCreate(paintToDevice, out mapper);
    }

    /// <summary>Creates the mapper of a matrix from paint space to the device.</summary>
    /// <param name="paintToDevice">The matrix, paint transform times current transform.</param>
    /// <param name="mapper">The mapper when the method returns <see langword="true"/>; the default mapper otherwise.</param>
    /// <returns><see langword="false"/> when the matrix is not finite or is singular by the rule of <see cref="Affine.TryInvert"/>.</returns>
    internal static bool TryCreate(Matrix3x2 paintToDevice, out PaintSpaceMapper mapper)
    {
        if (!IsFinite(paintToDevice) || !Affine.TryInvert(paintToDevice, out Matrix3x2 inverse))
        {
            mapper = default;
            return false;
        }

        mapper = new PaintSpaceMapper(paintToDevice, inverse);
        return true;
    }

    /// <summary>Maps the centre of a device pixel to paint space.</summary>
    /// <param name="x">The device column of the pixel.</param>
    /// <param name="y">The device row of the pixel.</param>
    /// <param name="paintX">Receives the first paint-space coordinate.</param>
    /// <param name="paintY">Receives the second paint-space coordinate.</param>
    internal void Map(int x, int y, out float paintX, out float paintY)
    {
        float cx = x + 0.5f;
        float cy = y + 0.5f;
        float ox = _inverse.M31;
        float oy = _inverse.M32;
        float xx = cx * _inverse.M11;
        float xy = cx * _inverse.M12;
        float yx = cy * _inverse.M21;
        float yy = cy * _inverse.M22;
        paintX = (ox + xx) + yx;
        paintY = (oy + xy) + yy;
    }

    /// <summary>Maps the centres of the pixels of a row segment to paint space, each one directly and none from its neighbour.</summary>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="paintX">Receives the first paint-space coordinate of each pixel.</param>
    /// <param name="paintY">Receives the second paint-space coordinate of each pixel; at least as long as <paramref name="paintX"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="paintY"/> is shorter than <paramref name="paintX"/>.</exception>
    internal void MapRow(int x, int y, Span<float> paintX, Span<float> paintY)
    {
        if (paintY.Length < paintX.Length)
        {
            throw new ArgumentException("The second coordinate span must be at least as long as the first.", nameof(paintY));
        }

        for (int i = 0; i < paintX.Length; i++)
        {
            Map(x + i, y, out paintX[i], out paintY[i]);
        }
    }

    private static bool IsFinite(Matrix3x2 m)
    {
        return float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
            && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);
    }
}
