// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A geometry evaluated for one shape size (spec 09 section 3.6, IR-SHP-007): its paths in shape-local EMU with arcs converted to
/// cubic Béziers, their tight bounds, and the value of every built-in guide, adjust value and guide.
/// </summary>
/// <remarks>
/// The result of <see cref="GeometryEvaluator.Evaluate"/>; it is immutable and safe to share between threads. Callers cache it
/// under the geometry and the size (spec 09 section 6.4).
/// </remarks>
public sealed class EvaluatedGeometry
{
    private readonly GuideProgram _program;
    private readonly double[] _slots;

    internal EvaluatedGeometry(GuideProgram program, double[] slots, EvaluatedPath[] paths, EvaluatedRect pathBounds)
    {
        _program = program;
        _slots = slots;
        Paths = new ReadOnlyCollection<EvaluatedPath>(paths);
        PathBounds = pathBounds;
    }

    /// <summary>
    /// Gets the paths in definition order, in shape-local EMU. A path whose evaluation gave a coordinate that is not finite is left
    /// out (<c>PS0910</c>, FR-SHP-139); geometry over a geometry limit has no paths (<c>PS0907</c>, FR-SHP-303).
    /// </summary>
    public IReadOnlyList<EvaluatedPath> Paths { get; }

    /// <summary>
    /// Gets the tight bounds of every point of every segment of <see cref="Paths"/>, Bézier extrema included and control points that
    /// the curve does not reach excluded (FR-SHP-140); <see cref="EvaluatedRect.Empty"/> when there is no segment.
    /// </summary>
    public EvaluatedRect PathBounds { get; }

    /// <summary>
    /// Gets the value of a built-in guide (spec 09 section 6.6), adjust value or guide of the geometry; a name defined more than once
    /// has the value of its last definition.
    /// </summary>
    /// <param name="name">The name, for example <c>wd2</c>, <c>adj</c> or <c>x1</c>.</param>
    /// <returns>The value: EMU for coordinates, 60,000ths of a degree for angles.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The geometry defines no guide <paramref name="name"/> and it is not built in.</exception>
    public double GetGuide(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _program.TryGetSlot(name, out int slot)
            ? _slots[slot]
            : throw new ArgumentException($"The geometry has no guide '{name}', and it is not a built-in guide.", nameof(name));
    }
}

#pragma warning disable PSR003 // Evaluated geometry is in fractional shape-local EMU as doubles (spec 09 section 3.6), not Length values.

/// <summary>A rectangle in shape-local EMU, from <see cref="Left"/> to <see cref="Right"/> and <see cref="Top"/> to <see cref="Bottom"/>.</summary>
/// <param name="Left">The smallest x.</param>
/// <param name="Top">The smallest y.</param>
/// <param name="Right">The largest x.</param>
/// <param name="Bottom">The largest y.</param>
public readonly record struct EvaluatedRect(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Gets the rectangle at the origin with no extent.</summary>
    public static EvaluatedRect Empty => default;

    /// <summary>Gets the width, <see cref="Right"/> minus <see cref="Left"/>.</summary>
    public double Width => Right - Left;

    /// <summary>Gets the height, <see cref="Bottom"/> minus <see cref="Top"/>.</summary>
    public double Height => Bottom - Top;
}
