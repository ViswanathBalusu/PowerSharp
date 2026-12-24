// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// One evaluated path of a geometry: a renderable outline in shape-local EMU with its fill source and stroke flag (spec 09
/// section 3.6, FR-SHP-131 and FR-SHP-134). This is PowerSharp's equivalent of a "shape element".
/// </summary>
/// <remarks>One <c>a:path</c> of <c>a:pathLst</c> (ECMA-376 Part 1, section 20.1.9.15) with its values computed.</remarks>
/// <param name="Fill">How the path is filled (<c>a:path@fill</c>, default <see cref="PathFillMode.Normal"/>).</param>
/// <param name="Stroke">Whether the shape outline is drawn along the path (<c>a:path@stroke</c>, default <see langword="true"/>).</param>
/// <param name="ExtrusionOk">Whether a 3-D extrusion may use the path (<c>a:path@extrusionOk</c>, default <see langword="true"/>).</param>
/// <param name="Segments">
/// The segments in order. Every figure starts with <see cref="SegmentKind.MoveTo"/> (an implied one at (0, 0) or at the start of
/// the figure that a <see cref="SegmentKind.Close"/> ended, when the definition draws without moving first), and arcs are
/// converted to cubic Béziers of at most 90 degrees each.
/// </param>
public sealed record EvaluatedPath(PathFillMode Fill, bool Stroke, bool ExtrusionOk, IReadOnlyList<EvaluatedSegment> Segments);

/// <summary>
/// One segment of an evaluated path, in shape-local EMU (spec 09 section 3.6). <see cref="SegmentKind.MoveTo"/> and
/// <see cref="SegmentKind.LineTo"/> use the point (<see cref="X1"/>, <see cref="Y1"/>); <see cref="SegmentKind.QuadTo"/> the
/// control point 1 and the end point 2; <see cref="SegmentKind.CubicTo"/> the control points 1 and 2 and the end point 3;
/// <see cref="SegmentKind.Close"/> none. The coordinates a kind does not use are 0.
/// </summary>
/// <remarks>One command of an <c>a:path</c> (ECMA-376 Part 1, section 20.1.9.15) with its points computed; arcs of <c>a:arcTo</c> are Bézier segments.</remarks>
/// <param name="Kind">The kind of segment.</param>
/// <param name="X1">The x of the first point.</param>
/// <param name="Y1">The y of the first point.</param>
/// <param name="X2">The x of the second point.</param>
/// <param name="Y2">The y of the second point.</param>
/// <param name="X3">The x of the third point.</param>
/// <param name="Y3">The y of the third point.</param>
public readonly record struct EvaluatedSegment(SegmentKind Kind, double X1, double Y1, double X2, double Y2, double X3, double Y3);

/// <summary>The kind of an <see cref="EvaluatedSegment"/>.</summary>
/// <remarks>The commands of <c>a:path</c> (ECMA-376 Part 1, section 20.1.9.15) that are left after arcs became Bézier segments.</remarks>
public enum SegmentKind
{
    /// <summary>Starts a figure at point 1.</summary>
    MoveTo,

    /// <summary>A straight line to point 1.</summary>
    LineTo,

    /// <summary>A quadratic Bézier with control point 1 to point 2.</summary>
    QuadTo,

    /// <summary>A cubic Bézier with control points 1 and 2 to point 3.</summary>
    CubicTo,

    /// <summary>Closes the figure with a line back to its start.</summary>
    Close,
}
