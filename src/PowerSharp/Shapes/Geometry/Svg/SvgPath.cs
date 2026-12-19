// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Shapes.Geometry;

/// <summary>The kind of an <see cref="SvgPathCommand"/>: the drawing model of SVG path data once relative, horizontal, vertical and smooth forms are resolved.</summary>
internal enum SvgPathCommandKind : byte
{
    /// <summary>Starts a subpath at the end point (<c>M</c>, <c>m</c>, and the implied move after a <c>Z</c>).</summary>
    MoveTo,

    /// <summary>A straight line to the end point (<c>L</c>, <c>l</c>, <c>H</c>, <c>h</c>, <c>V</c>, <c>v</c>).</summary>
    LineTo,

    /// <summary>A quadratic Bézier with one control point (<c>Q</c>, <c>q</c>, <c>T</c>, <c>t</c>).</summary>
    QuadTo,

    /// <summary>A cubic Bézier with two control points (<c>C</c>, <c>c</c>, <c>S</c>, <c>s</c>).</summary>
    CubicTo,

    /// <summary>An elliptical arc in endpoint form (<c>A</c>, <c>a</c>), to be converted by SVG 1.1 Appendix F.6.</summary>
    ArcTo,

    /// <summary>Closes the subpath with a line to its start (<c>Z</c>, <c>z</c>).</summary>
    Close,
}

/// <summary>
/// One command of parsed SVG path data (T09.22.01, FR-SHP-165), in absolute user coordinates. The coordinates a kind does not use are 0.
/// </summary>
/// <param name="Kind">The kind of command.</param>
/// <param name="Offset">The zero-based UTF-16 offset in the data of the command letter, or of the first character of the argument set for a repeated set; for the move that follows a <c>Z</c> by implication, the offset of the command that needed it.</param>
/// <param name="StartX">The x of the current point before the command; for a <see cref="SvgPathCommandKind.MoveTo"/>, the x of the point it starts from, which a converter may ignore.</param>
/// <param name="StartY">The y of the current point before the command.</param>
/// <param name="X1">The x of the control point of a <see cref="SvgPathCommandKind.QuadTo"/>, of the first control point of a <see cref="SvgPathCommandKind.CubicTo"/>, or the radius <c>rx</c> of an <see cref="SvgPathCommandKind.ArcTo"/> as written (the sign is kept; Appendix F.6.6 takes the absolute value).</param>
/// <param name="Y1">The y of the control point of a quadratic, of the first control point of a cubic, or the radius <c>ry</c> of an arc as written.</param>
/// <param name="X2">The x of the second control point of a <see cref="SvgPathCommandKind.CubicTo"/>, or the <c>x-axis-rotation</c> of an arc in degrees as written.</param>
/// <param name="Y2">The y of the second control point of a <see cref="SvgPathCommandKind.CubicTo"/>.</param>
/// <param name="X">The x of the end point (the start of the subpath for a <see cref="SvgPathCommandKind.Close"/>).</param>
/// <param name="Y">The y of the end point (the start of the subpath for a <see cref="SvgPathCommandKind.Close"/>).</param>
/// <param name="LargeArc">The <c>large-arc-flag</c> of an arc.</param>
/// <param name="Sweep">The <c>sweep-flag</c> of an arc.</param>
internal readonly record struct SvgPathCommand(
    SvgPathCommandKind Kind,
    int Offset,
    double StartX,
    double StartY,
    double X1,
    double Y1,
    double X2,
    double Y2,
    double X,
    double Y,
    bool LargeArc = false,
    bool Sweep = false)
{
    /// <summary>Gets the radius <c>rx</c> of an arc, as written.</summary>
    internal double RadiusX => X1;

    /// <summary>Gets the radius <c>ry</c> of an arc, as written.</summary>
    internal double RadiusY => Y1;

    /// <summary>Gets the <c>x-axis-rotation</c> of an arc in degrees, as written.</summary>
    internal double RotationDegrees => X2;
}

/// <summary>
/// Parsed SVG path data (T09.22.01): the commands in order, in absolute coordinates, with the relative, horizontal, vertical and smooth
/// forms resolved by <see cref="SvgPathParser"/>.
/// </summary>
/// <remarks>
/// Every subpath starts with a <see cref="SvgPathCommandKind.MoveTo"/>: a drawing command that follows a <c>Z</c> directly begins at the
/// start of the closed subpath (SVG 1.1 section 8.3.3), and the parser writes that move out. A repeated <c>Z</c> is written once.
/// </remarks>
internal sealed class SvgPath
{
    internal SvgPath(IReadOnlyList<SvgPathCommand> commands, int sourceCommandCount)
    {
        Commands = commands;
        SourceCommandCount = sourceCommandCount;
    }

    /// <summary>Gets the commands in order; empty for empty path data.</summary>
    internal IReadOnlyList<SvgPathCommand> Commands { get; }

    /// <summary>Gets the number of commands the data wrote, which FR-SHP-306 limits: each set of arguments, including each repetition of an implicit one, and each <c>Z</c>.</summary>
    internal int SourceCommandCount { get; }
}
