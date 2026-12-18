// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Export;

/// <summary>The side of the focus rectangle on which a <see cref="RectGradientWedge"/> lies (spec 27 section 6.6).</summary>
public enum RectGradientWedgeSide
{
    /// <summary>The wedge left of the focus rectangle; its color depends on x only.</summary>
    Left = 0,

    /// <summary>The wedge right of the focus rectangle; its color depends on x only.</summary>
    Right = 1,

    /// <summary>The wedge above the focus rectangle; its color depends on y only.</summary>
    Top = 2,

    /// <summary>The wedge below the focus rectangle; its color depends on y only.</summary>
    Bottom = 3,
}

/// <summary>
/// One of the up to four wedges of a rectangle gradient: a polygon and the axis of the axial gradient that colors it
/// (spec 27 section 6.6, FR-PDF-117).
/// </summary>
/// <remarks>
/// <para>
/// The axis runs from the point where t = 0 (on the focus rectangle) to the point where t = 1 (on the bounds); the axial
/// shading beyond the axis is padded, so t stays 0 on the far side of the start and 1 beyond the end. The axis is
/// perpendicular to the wedge's inner edge, so the color of the wedge depends on one coordinate only.
/// </para>
/// <para>
/// The polygon has three to four vertices, with the order of the table in spec 27 section 6.6, and is expressed in the
/// space of the focus rectangle and bounds that were decomposed.
/// </para>
/// </remarks>
public sealed class RectGradientWedge
{
    internal RectGradientWedge(RectGradientWedgeSide side, PointF[] polygon, PointF axisStart, PointF axisEnd)
    {
        Side = side;
        Polygon = Array.AsReadOnly(polygon);
        AxisStart = axisStart;
        AxisEnd = axisEnd;
    }

    /// <summary>Gets the side of the focus rectangle on which the wedge lies.</summary>
    public RectGradientWedgeSide Side { get; }

    /// <summary>Gets the wedge polygon, extended to the cover bounds and widened by the overlap with its neighbours; three or four vertices.</summary>
    public IReadOnlyList<PointF> Polygon { get; }

    /// <summary>Gets the point on the focus rectangle where t = 0.</summary>
    public PointF AxisStart { get; }

    /// <summary>Gets the point on the bounds where t = 1.</summary>
    public PointF AxisEnd { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Side} wedge, {Polygon.Count} vertices, axis ({AxisStart.X}, {AxisStart.Y}) to ({AxisEnd.X}, {AxisEnd.Y})");
    }
}
