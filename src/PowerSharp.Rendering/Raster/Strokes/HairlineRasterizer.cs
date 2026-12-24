// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Raster.Strokes;

/// <summary>
/// Turns a hairline, a stroke of width 0, into a device-space outline one device pixel wide (spec 25 section 4.6, FR-RAS-111,
/// RR-RAS-006, FR-RAS-114, T25.02.02).
/// </summary>
/// <remarks>
/// <para>
/// <b>Band.</b> The centreline is flattened in device space at the device tolerance of 0.1 pixel (<see cref="DeviceFlattener.Tolerance"/>)
/// and every segment is expanded to a band <see cref="Hairline.DeviceWidth"/> pixel wide centred on it, by the shared stroker with a
/// device-space style of width 1, flat caps and miter joins with the miter limit of the hairline's style, so that a join whose
/// 1 ÷ sin(θ ÷ 2) exceeds the limit is a bevel. Because the band is built after the transform, its width is one pixel under every
/// scale, rotation and skew. The caps and joins of the hairline's own style are not used (FR-RAS-111): at one pixel they have no
/// visible extent, and flat caps keep the coverage inside the end points.
/// </para>
/// <para>
/// <b>Dashes.</b> A dashed hairline is dashed in user space first, so that dash and gap lengths stay in points and scale with the
/// transform: the centreline is flattened in user space at the stroke tolerance 0.1 ÷ s_max (<see cref="StrokeTolerance"/>), split
/// by the <see cref="Dasher"/> from the dash offset, and the dash points are mapped to device space, where every dash is drawn as a
/// hairline with flat ends.
/// </para>
/// <para>
/// <b>Fill.</b> The outline is made of closed contours that all wind the same way and is filled with the non-zero rule like any
/// stroke outline, with analytic coverage, or 0/1 coverage when antialiasing is off. The points are mapped with the arithmetic of
/// <see cref="Flattener"/> and <see cref="DeviceFlattener"/>, in <see cref="double"/> and rounded to <see cref="float"/> once.
/// </para>
/// <para>
/// <b>Allocation.</b> The centreline and dash buffers are rented from the memory budget when the first hairline is drawn and kept
/// from hairline to hairline; the device style is kept for the last miter limit, so a page allocates nothing per hairline once the
/// buffers have grown (NFR-RAS-003). An instance belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class HairlineRasterizer : IDisposable
{
    // The size of the first centreline and dash buffers: 256 points, 2 KiB; 16 subpaths or dashes.
    private const int InitialPoints = 256;
    private const int InitialRuns = 16;

    private readonly OutlineBuffer<Vector2> _centreline;
    private readonly OutlineBuffer<FlatSubpath> _subpaths;
    private readonly OutlineBuffer<Vector2> _dashPoints;
    private readonly OutlineBuffer<DashRun> _dashes;
    private StrokeStyle? _deviceStyle;

    /// <summary>Initializes a rasterizer whose buffers are rented from a budget.</summary>
    /// <param name="budget">The resource budget of the render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal HairlineRasterizer(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _centreline = new OutlineBuffer<Vector2>(budget, InitialPoints);
        _subpaths = new OutlineBuffer<FlatSubpath>(budget, InitialRuns);
        _dashPoints = new OutlineBuffer<Vector2>(budget, InitialPoints);
        _dashes = new OutlineBuffer<DashRun>(budget, InitialRuns);
    }

    /// <summary>
    /// Gets the device-space style of the band of a hairline: <see cref="Hairline.DeviceWidth"/> wide, flat caps, miter joins with the
    /// miter limit of the hairline's style and no dashes.
    /// </summary>
    /// <param name="style">The style of the hairline.</param>
    /// <returns>The style of its band.</returns>
    internal StrokeStyle DeviceStyle(StrokeStyle style)
    {
        StrokeStyle? cached = _deviceStyle;
        if (cached is null || BitConverter.SingleToInt32Bits(cached.MiterLimit) != BitConverter.SingleToInt32Bits(style.MiterLimit))
        {
            cached = new StrokeStyle(Hairline.DeviceWidth, StrokeCap.Flat, StrokeJoin.Miter, style.MiterLimit);
            _deviceStyle = cached;
        }

        return cached;
    }

    /// <summary>Writes the device-space outline of a hairline: closed contours to fill with the non-zero rule under the identity.</summary>
    /// <param name="path">The centreline in user space.</param>
    /// <param name="style">The style of the hairline: its miter limit, dash array and dash offset are used.</param>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <param name="userTolerance">The user-space flattening tolerance of a dashed centreline, 0.1 ÷ s_max.</param>
    /// <param name="points">Receives the device-space points of the outline.</param>
    /// <param name="contours">Receives the contours of the outline.</param>
    /// <param name="box">The pixels that are drawn, outside which dashes of a long path are left out; <see langword="null"/> to keep every dash.</param>
    /// <exception cref="ArgumentException">The outline leaves the range of a <see cref="float"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The buffers do not fit in the memory budget.</exception>
    internal void Outline(Path path, StrokeStyle style, in Matrix3x2 transform, float userTolerance, OutlineBuffer<Vector2> points, OutlineBuffer<FlatSubpath> contours, HandlerGuards.PixelBox? box = null)
    {
        StrokeStyle band = DeviceStyle(style);
        _centreline.Clear();
        _subpaths.Clear();
        if (!style.IsDashed)
        {
            Flattener.Flatten(path, transform, DeviceFlattener.Tolerance, _centreline, _subpaths);
            Stroker.StrokePolylines(_centreline.WrittenSpan, _subpaths.WrittenSpan, band, Matrix3x2.Identity, DeviceFlattener.Tolerance, points, contours);
            return;
        }

        _dashPoints.Clear();
        _dashes.Clear();
        Flattener.Flatten(path, userTolerance, _centreline, _subpaths);

        // The band reaches half a pixel from the centreline, and further at a miter.
        DashClip? clip = box is not { } drawn ? null : StrokeRasterizer.ClipFor(drawn, 0.5 * Hairline.DeviceWidth * Math.Max(style.MiterLimit, 1.5f), in transform);
        _ = Dasher.Dash(_centreline.WrittenSpan, _subpaths.WrittenSpan, style.DashArray, style.DashOffset, clip, _dashPoints, _dashes);
        if (_dashes.Count == 0)
        {
            return;
        }

        MapInPlace(_dashPoints.WrittenSpan, transform);
        Stroker.StrokeDashes(_dashPoints.WrittenSpan, _dashes.WrittenSpan, band, Matrix3x2.Identity, DeviceFlattener.Tolerance, points, contours);
    }

    /// <summary>Returns the buffers to the budget.</summary>
    public void Dispose()
    {
        _dashes.Dispose();
        _dashPoints.Dispose();
        _subpaths.Dispose();
        _centreline.Dispose();
    }

    // Maps user-space points to device space with the arithmetic of the Flattener: in double, rounded to float once.
    private static void MapInPlace(Span<Vector2> points, in Matrix3x2 m)
    {
        if (m.IsIdentity)
        {
            return;
        }

        for (int i = 0; i < points.Length; i++)
        {
            double x = points[i].X;
            double y = points[i].Y;
            double mx = ((x * m.M11) + (y * m.M21)) + m.M31;
            double my = ((x * m.M12) + (y * m.M22)) + m.M32;
            points[i] = new Vector2((float)mx, (float)my);
        }
    }
}
