// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Tells which kinds of shape are rendered with their rotation and flips (spec 09 section 6.17, FR-SHP-060, RR-SHP-013, T09.06.05). The others, the
/// table, the chart, SmartArt, the legacy diagram and the unknown graphic frame, keep <c>rot</c>, <c>flipH</c> and <c>flipV</c> of <c>p:xfrm</c> as
/// data only: the effective frame reports them, while the placement on the slide, the bounds and the rendering ignore them, and the writer adds none
/// that was not read (SR-SHP-080).
/// </summary>
/// <remarks>
/// Section 6.17 does not list ink actions, the camera feed, the unknown content part and the unknown shape. They count as supported: the first three are
/// pictures or content parts, as the listed picture and ink are, and an unknown shape has no transform.
/// </remarks>
internal static class RotationSupport
{
    /// <summary>Returns whether the rotation and flips of a kind are rendered.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="false"/> for tables, charts, SmartArt, legacy diagrams and unknown graphic frames.</returns>
    public static bool Supports(ShapeKind kind)
    {
        return kind is not (ShapeKind.Table or ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.LegacyDiagram or ShapeKind.UnknownGraphicFrame);
    }

    /// <summary>Returns the frame with which a shape is placed and rendered: its effective frame, without rotation and flips when its kind does not support them.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="frame">The effective frame of the shape.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static ShapeFrame GetRenderedFrame(Shape shape, ShapeFrame frame)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return Supports(shape.Kind) ? frame : new ShapeFrame(frame.X, frame.Y, frame.Width, frame.Height, Angle.Zero, false, false);
    }
}
