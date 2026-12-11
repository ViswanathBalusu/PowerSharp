// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The outline of one glyph in font units (chapter 12 section 3.3, FR-LYT-023): a <see cref="GraphicsPath"/> of closed contours
/// with quadratic segments for TrueType outlines and cubic segments for CFF outlines, composites already flattened with their
/// transforms.
/// </summary>
/// <remarks>
/// <para>
/// Coordinates are in the units of the font (<c>head.unitsPerEm</c> to the em) with the y axis pointing up, as the font stores them;
/// the caller scales and flips. A glyph without contours, such as a space, and a glyph that is damaged beyond repair have the empty
/// outline. The outline is immutable and thread-safe.
/// </para>
/// </remarks>
public sealed class GlyphOutline
{
    internal GlyphOutline(GraphicsPath path)
    {
        Path = path;
    }

    /// <summary>Gets the outline without contours, which draws nothing.</summary>
    public static GlyphOutline Empty { get; } = new GlyphOutline(GraphicsPath.Empty);

    /// <summary>Gets the contours of the glyph: each starts with a move, ends with a close, and has line, quadratic or cubic segments in between.</summary>
    public GraphicsPath Path { get; }

    /// <summary>Gets the tight bounds of the outline in font units, from its end points and the extrema of its curves; the default rectangle when <see cref="IsEmpty"/>.</summary>
    public RectangleF Bounds => Path.Bounds;

    /// <summary>Gets a value indicating whether the outline has no contours.</summary>
    public bool IsEmpty => Path.IsEmpty;
}
