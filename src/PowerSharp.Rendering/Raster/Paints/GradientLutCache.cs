// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The gradient tables of one page, built once per paint ID (spec 25 section 4.7, FR-RAS-135, T25.03.02): a gradient that many fills and
/// strokes use pays for its 1,024 interpolations once.
/// </summary>
/// <remarks>
/// <para>
/// The cache belongs to the render of one page. The paint table of a display list never changes, so a <see cref="PaintId"/> always stands
/// for the same paint and the table is a function of the stops, the interpolation space and the alpha mode of that paint alone; the
/// transform, the extend mode and the geometry of the paint are not part of it, so they never invalidate an entry. A cache must not be
/// shared between pages, whose paint IDs mean different paints.
/// </para>
/// <para>
/// A cache is not synchronized: the raster backend renders a page on one thread, like the shaders that read the tables
/// (<see cref="Compositing.ISpanShader"/>). The tables themselves are immutable and may be read from any thread.
/// </para>
/// </remarks>
internal sealed class GradientLutCache
{
    private readonly Dictionary<int, GradientLut> _tables = new();

    /// <summary>Gets the number of tables built so far.</summary>
    internal int Count => _tables.Count;

    /// <summary>Gets the stops, the interpolation space and the alpha mode of a gradient paint.</summary>
    /// <param name="paint">A paint.</param>
    /// <param name="stops">Receives the stops of a gradient paint; <see langword="null"/> otherwise.</param>
    /// <param name="space">Receives the interpolation space of a gradient paint.</param>
    /// <param name="alphaInterpolation">Receives the alpha mode of a gradient paint.</param>
    /// <returns><see langword="true"/> for the linear, radial, rectangle, shape and sweep gradients; <see langword="false"/> for every other paint.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal static bool TryGetGradient(Paint paint, out GradientStops? stops, out GradientSpace space, out AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(paint);
        switch (paint)
        {
            case LinearGradientPaint linear:
                stops = linear.Stops;
                space = linear.Space;
                alphaInterpolation = linear.AlphaInterpolation;
                return true;
            case RadialGradientPaint radial:
                stops = radial.Stops;
                space = radial.Space;
                alphaInterpolation = radial.AlphaInterpolation;
                return true;
            case RectGradientPaint rect:
                stops = rect.Stops;
                space = rect.Space;
                alphaInterpolation = rect.AlphaInterpolation;
                return true;
            case ShapeGradientPaint shape:
                stops = shape.Stops;
                space = shape.Space;
                alphaInterpolation = shape.AlphaInterpolation;
                return true;
            case SweepGradientPaint sweep:
                stops = sweep.Stops;
                space = sweep.Space;
                alphaInterpolation = sweep.AlphaInterpolation;
                return true;
            default:
                stops = null;
                space = default;
                alphaInterpolation = default;
                return false;
        }
    }

    /// <summary>Gets the table of a gradient paint, building it on first use.</summary>
    /// <param name="id">The ID of the paint in the paint table of the page.</param>
    /// <param name="paint">The paint that <paramref name="id"/> stands for.</param>
    /// <param name="table">Receives the table when the method returns <see langword="true"/>; <see langword="null"/> otherwise.</param>
    /// <returns><see langword="false"/> when the paint is not a gradient.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    internal bool TryGetOrCreate(PaintId id, Paint paint, out GradientLut? table)
    {
        if (!TryGetGradient(paint, out GradientStops? stops, out GradientSpace space, out AlphaInterpolation alphaInterpolation))
        {
            table = null;
            return false;
        }

        table = GetOrCreate(id, stops!, space, alphaInterpolation);
        return true;
    }

    /// <summary>Gets the table of a paint ID, building it from the given stops on first use.</summary>
    /// <param name="id">The ID of the paint in the paint table of the page.</param>
    /// <param name="stops">The normalized stops of the paint; ignored when the table exists.</param>
    /// <param name="space">The interpolation space of the paint; ignored when the table exists.</param>
    /// <param name="alphaInterpolation">The alpha mode of the paint; ignored when the table exists.</param>
    /// <returns>The table of the paint.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    internal GradientLut GetOrCreate(PaintId id, GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (!_tables.TryGetValue(id.Index, out GradientLut? table))
        {
            table = GradientLut.Create(stops, space, alphaInterpolation);
            _tables.Add(id.Index, table);
        }

        return table;
    }

    /// <summary>Drops every table, at the end of the page.</summary>
    internal void Clear()
    {
        _tables.Clear();
    }
}
