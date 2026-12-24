// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A geometry evaluated for one shape size (spec 09 section 3.6, IR-SHP-007): its paths in shape-local EMU with arcs converted to
/// cubic Béziers, their tight bounds, and the value of every built-in guide, adjust value and guide.
/// </summary>
/// <remarks>
/// <para>
/// The result of <see cref="GeometryEvaluator.Evaluate"/>; it is immutable and safe to share between threads. Callers cache it
/// under the geometry and the size (spec 09 section 6.4).
/// </para>
/// <para>
/// Besides the paths it carries the connection sites (<see cref="ConnectionSites"/>), the adjust handles (<see cref="Handles"/>)
/// and the text rectangle (<see cref="TextRect"/>), all in shape-local EMU and computed from the same guide values. The sites and
/// the handles are computed the first time they are read, so a renderer that reads only the paths does not pay for them; the
/// values never change.
/// </para>
/// The values of the guides, paths, connection sites, adjust handles and text rectangle of <c>a:prstGeom</c> or <c>a:custGeom</c> (ECMA-376 Part 1, section 20.1.9) for one size.
/// </remarks>
public sealed class EvaluatedGeometry
{
    private readonly GuideProgram _program;
    private readonly GeometryBody? _body;
    private readonly IReadOnlyList<GeometryGuide>? _adjustValues;
    private double[]? _slots;
    private readonly double _width;
    private readonly double _height;
    private IReadOnlyList<EvaluatedConnectionSite>? _sites;
    private IReadOnlyList<EvaluatedHandle>? _handles;

    internal EvaluatedGeometry(
        GuideProgram program,
        GeometryBody? body,
        double[]? slots,
        double width,
        double height,
        EvaluatedPath[] paths,
        EvaluatedRect pathBounds)
    {
        _program = program;
        _body = body;
        _slots = slots;
        _width = width;
        _height = height;
        Paths = new ReadOnlyCollection<EvaluatedPath>(paths);
        PathBounds = pathBounds;
    }

    /// <summary>Creates the result for a preset without the values of its guides, which are computed again when something needs them.</summary>
    /// <param name="program">The guides of the preset.</param>
    /// <param name="body">The geometry of the preset.</param>
    /// <param name="adjustValues">The adjustments, which nobody changes.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="paths">The evaluated paths.</param>
    /// <param name="pathBounds">The bounds of the paths.</param>
    internal EvaluatedGeometry(
        GuideProgram program,
        GeometryBody body,
        IReadOnlyList<GeometryGuide>? adjustValues,
        double width,
        double height,
        EvaluatedPath[] paths,
        EvaluatedRect pathBounds)
        : this(program, body, (double[]?)null, width, height, paths, pathBounds)
    {
        _adjustValues = adjustValues;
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
    /// Gets the connection sites (<c>a:cxnLst</c>) in list order, in shape-local EMU with their outward directions; the position of
    /// a site is its site index (FR-SHP-135). Empty when the geometry has none (FR-SHP-167) or exceeds a geometry limit.
    /// </summary>
    public IReadOnlyList<EvaluatedConnectionSite> ConnectionSites
    {
        get
        {
            IReadOnlyList<EvaluatedConnectionSite>? sites = Volatile.Read(ref _sites);
            if (sites is null)
            {
                sites = _body is null ? Array.Empty<EvaluatedConnectionSite>() : Array.AsReadOnly(SiteEvaluator.Evaluate(_body, Slots));
                sites = Interlocked.CompareExchange(ref _sites, sites, null) ?? sites;
            }

            return sites;
        }
    }

    /// <summary>
    /// Gets the adjust handles (<c>a:ahLst</c>) in list order: the position of each in shape-local EMU, the adjust values it is bound
    /// to and their evaluated limits (FR-SHP-137). Empty when the geometry has none or exceeds a geometry limit.
    /// </summary>
    public IReadOnlyList<EvaluatedHandle> Handles
    {
        get
        {
            IReadOnlyList<EvaluatedHandle>? handles = Volatile.Read(ref _handles);
            if (handles is null)
            {
                handles = _body is null ? Array.Empty<EvaluatedHandle>() : Array.AsReadOnly(HandleEvaluator.Evaluate(_program, _body, Slots));
                handles = Interlocked.CompareExchange(ref _handles, handles, null) ?? handles;
            }

            return handles;
        }
    }

    /// <summary>
    /// Gets the text rectangle (<c>a:rect</c>) in shape-local EMU, normalized so that left &lt;= right and top &lt;= bottom; the
    /// full shape, from (0, 0) to the width and height, when the geometry defines none (FR-SHP-136).
    /// </summary>
    public EvaluatedRect TextRect => _body is null
        ? TextRectEvaluator.Normalize(0.0, 0.0, _width, _height)
        : TextRectEvaluator.Evaluate(_body, Slots, _width, _height);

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
            ? Slots[slot]
            : throw new ArgumentException($"The geometry has no guide '{name}', and it is not a built-in guide.", nameof(name));
    }

    private double[] Slots
    {
        get
        {
            if (Volatile.Read(ref _slots) is { } known)
            {
                return known;
            }

            double[] slots = new double[_program.SlotCount];
            _ = GeometryEvaluator.EvaluateGuides(_program, slots, _width, _height, _adjustValues, default);
            return Interlocked.CompareExchange(ref _slots, slots, null) ?? slots;
        }
    }
}

#pragma warning disable PSR003 // Evaluated geometry is in fractional shape-local EMU as doubles (spec 09 section 3.6), not Length values.

/// <summary>A rectangle in shape-local EMU, from <see cref="Left"/> to <see cref="Right"/> and <see cref="Top"/> to <see cref="Bottom"/>.</summary>
/// <remarks>A rectangle with computed edges, such as the <c>a:rect</c> text rectangle (ECMA-376 Part 1, section 20.1.9) or the bounds of the paths.</remarks>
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
