// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// Receives the outline of a glyph that a Type 2 charstring draws (Adobe Technical Note #5177; chapter 12 FR-LYT-014, FR-LYT-023):
/// contours of lines and cubic Bézier curves in font units, y up, with the glyph origin at (0, 0).
/// </summary>
/// <remarks>
/// Every contour starts with <see cref="MoveTo"/> and ends with <see cref="ClosePath"/>; a contour without a segment is not sent.
/// The coordinates are the 16.16 fixed-point values of the interpreter converted once to <see cref="float"/>, so the same font gives
/// the same calls on every platform. A sink receives either the whole outline of a glyph or nothing (see <see cref="CffTable.TryDrawGlyph"/>).
/// </remarks>
internal interface ICharstringPathSink
{
    /// <summary>Starts a contour at a point.</summary>
    /// <param name="x">The x coordinate in font units.</param>
    /// <param name="y">The y coordinate in font units.</param>
    void MoveTo(float x, float y);

    /// <summary>Adds a straight segment from the current point.</summary>
    /// <param name="x">The x coordinate of the end point in font units.</param>
    /// <param name="y">The y coordinate of the end point in font units.</param>
    void LineTo(float x, float y);

    /// <summary>Adds a cubic Bézier segment from the current point.</summary>
    /// <param name="x1">The x coordinate of the first control point.</param>
    /// <param name="y1">The y coordinate of the first control point.</param>
    /// <param name="x2">The x coordinate of the second control point.</param>
    /// <param name="y2">The y coordinate of the second control point.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    void CubicTo(float x1, float y1, float x2, float y2, float x, float y);

    /// <summary>Closes the current contour back to its start point.</summary>
    void ClosePath();
}
