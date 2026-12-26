// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Paints;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <see cref="RectGradientPaint"/> (spec 25 section 4.7 and section 6.5, FR-RAS-133, T25.03.05): the OOXML
/// <c>path="rect"</c> gradient, the max-norm distance from the focus rectangle normalized between the focus rectangle and the bounds.
/// </summary>
/// <remarks>
/// <para>
/// <b>Parameter.</b> With the focus rectangle F and the bounds B in paint space and the paint-space point (x, y) of a pixel centre
/// (<see cref="PaintSpaceMapper"/>): <c>t_x = (F.left − x) ÷ (F.left − B.left)</c> when x &lt; F.left, <c>(x − F.right) ÷ (B.right − F.right)</c>
/// when x &gt; F.right and 0 otherwise, <c>t_y</c> likewise with the top and the bottom, and <c>t = clamp(max(t_x, t_y), 0, 1)</c>. The edges
/// and the two denominators of each axis are computed once per command in <see cref="double"/> and rounded to <see cref="float"/>; per
/// pixel one difference, one division and the comparisons run in <see cref="float"/>. Each axis value is clamped to 1 before the maximum,
/// which gives the same t. The pixel takes entry <see cref="GradientLut.IndexOf"/> of the gradient table; the paint has no extend mode.
/// </para>
/// <para>
/// <b>Degenerate rooms.</b> A denominator of 0 (a focus edge on the matching edge of the bounds) gives 1 on that side (spec 25 section 6.5),
/// the limit of the ratio for a room that tends to 0. A negative denominator, where the focus edge lies beyond the matching bound because
/// <c>fillToRect</c> of OOXML placed it there, also gives 1, as the reference evaluator of S03.04 does; section 6.5 is silent on it.
/// </para>
/// <para>A paint-space coordinate that is NaN (only when the coordinates overflow a <see cref="float"/>) contributes 0.</para>
/// </remarks>
internal sealed class RectGradientShader : ISpanShader
{
    private readonly PaintSpaceMapper _mapper;
    private readonly GradientLut _table;
    private readonly GradientKernels.RectAxis _x;
    private readonly GradientKernels.RectAxis _y;
    private readonly bool _wide;

    private RectGradientShader(RectGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels)
    {
        _mapper = mapper;
        _table = table;
        _wide = kernels >= SimdKernelSet.Vector256;
        _x = CreateAxis(paint.Focus.X, paint.Focus.Width, paint.Bounds.X, paint.Bounds.Width);
        _y = CreateAxis(paint.Focus.Y, paint.Focus.Height, paint.Bounds.Y, paint.Bounds.Height);
    }

    /// <inheritdoc/>
    public bool IsOpaque => _table.IsOpaque;

    /// <summary>Creates the source that draws a rect gradient.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="mapper">The mapper from the device to the paint space of <paramref name="paint"/>.</param>
    /// <param name="table">The gradient table of the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="kernels">The kernels that evaluate the pixels; every set writes the same bytes.</param>
    /// <returns>The shader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> or <paramref name="table"/> is <see langword="null"/>.</exception>
    internal static SpanSource Create(RectGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(table);
        return SpanSource.FromShader(new RectGradientShader(paint, mapper, table, kernels));
    }

    /// <summary>Gets the gradient parameter of a paint-space point.</summary>
    /// <param name="x">The first paint-space coordinate.</param>
    /// <param name="y">The second paint-space coordinate.</param>
    /// <returns>t in [0, 1].</returns>
    internal float Parameter(float x, float y)
    {
        float tx = Ratio(in _x, x);
        float ty = Ratio(in _y, y);
        return tx >= ty ? tx : ty;
    }

    /// <inheritdoc/>
    public void Shade(int x, int y, Span<byte> destination)
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(destination);
        ReadOnlySpan<uint> table = MemoryMarshal.Cast<byte, uint>(_table.Entries);
        int i = _wide ? GradientKernels.RectVector256(in _mapper, in _x, in _y, x, y, pixels, table) : 0;
        for (; i < pixels.Length; i++)
        {
            _mapper.Map(x + i, y, out float paintX, out float paintY);
            pixels[i] = table[GradientLut.IndexOf(Parameter(paintX, paintY))];
        }
    }

    private static GradientKernels.RectAxis CreateAxis(float focusStart, float focusSize, float boundsStart, float boundsSize)
    {
        double focusMin = focusStart;
        double focusMax = focusMin + focusSize;
        double boundsMin = boundsStart;
        double boundsMax = boundsMin + boundsSize;
        return new GradientKernels.RectAxis((float)focusMin, (float)focusMax, (float)(focusMin - boundsMin), (float)(boundsMax - focusMax));
    }

    // 0 within the focus extent, else the distance past the nearer focus edge over the room on that side, at most 1; 1 when the room
    // is 0 or negative.
    private static float Ratio(in GradientKernels.RectAxis axis, float value)
    {
        float distance;
        float room;
        if (value < axis.FocusMin)
        {
            distance = axis.FocusMin - value;
            room = axis.RoomMin;
        }
        else if (value > axis.FocusMax)
        {
            distance = value - axis.FocusMax;
            room = axis.RoomMax;
        }
        else
        {
            return 0f;
        }

        if (!(room > 0f))
        {
            return 1f;
        }

        float ratio = distance / room;
        return ratio < 1f ? ratio : 1f;
    }
}
