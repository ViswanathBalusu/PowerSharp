// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Numerics;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// An axis-aligned rectangle in model space with exact <see cref="Length"/> components: the top-left corner and the
/// extents (FR-CORE-080). The default value is the empty rectangle at the origin.
/// </summary>
/// <remarks>
/// <para>
/// The rectangle is half-open: the left and top edges are inside, the right and bottom edges are outside
/// (FR-CORE-082). It is <see cref="IsEmpty"/> when its width or height is zero or negative; an empty rectangle
/// contains nothing, intersects nothing and is ignored by <see cref="Union(Rect2D, Rect2D)"/>. Negative extents
/// are kept as given (a file may contain them); <see cref="Normalize"/> moves the origin so that they become
/// positive. Equality compares the four stored components, so a rectangle with a negative width does not equal its
/// normalized form.
/// </para>
/// <para>
/// <see cref="Right"/>, <see cref="Bottom"/> and every operation built on them use checked arithmetic and throw
/// <see cref="OverflowException"/> when an edge does not fit in 64 bits of EMU (FR-CORE-081); the members never wrap.
/// </para>
/// </remarks>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge; y grows downward.</param>
/// <param name="Width">The extent along x; negative values are kept as given.</param>
/// <param name="Height">The extent along y; negative values are kept as given.</param>
public readonly record struct Rect2D(Length X, Length Y, Length Width, Length Height)
{
    /// <summary>Initializes a rectangle from its top-left corner and its size.</summary>
    /// <param name="location">The top-left corner.</param>
    /// <param name="size">The width and height.</param>
    public Rect2D(Point2D location, Size2D size)
        : this(location.X, location.Y, size.Width, size.Height)
    {
    }

    /// <summary>Gets the left edge, <see cref="X"/>.</summary>
    public Length Left => X;

    /// <summary>Gets the top edge, <see cref="Y"/>.</summary>
    public Length Top => Y;

    /// <summary>Gets the right edge, <c>X + Width</c>, with checked arithmetic.</summary>
    /// <exception cref="OverflowException">The sum does not fit in 64 bits of EMU.</exception>
    public Length Right => X + Width;

    /// <summary>Gets the bottom edge, <c>Y + Height</c>, with checked arithmetic.</summary>
    /// <exception cref="OverflowException">The sum does not fit in 64 bits of EMU.</exception>
    public Length Bottom => Y + Height;

    /// <summary>Gets the top-left corner.</summary>
    public Point2D Location => new Point2D(X, Y);

    /// <summary>Gets the width and height.</summary>
    public Size2D Size => new Size2D(Width, Height);

    /// <summary>
    /// Gets the center, <c>(X + Width / 2, Y + Height / 2)</c>, each component rounded to the nearest EMU with ties away
    /// from zero (FR-CORE-081). The value is computed exactly (as <c>(2 × X + Width) / 2</c> in 128 bits) and rounded once.
    /// </summary>
    /// <exception cref="OverflowException">A rounded component does not fit in 64 bits of EMU.</exception>
    public Point2D Center => new Point2D(Middle(X, Width), Middle(Y, Height));

    /// <summary>Gets a value that tells whether the rectangle has no area: the width or the height is zero or negative.</summary>
    public bool IsEmpty => Width.Emu <= 0 || Height.Emu <= 0;

    /// <summary>Creates a rectangle from its four edges; the width and height are <c>right - left</c> and <c>bottom - top</c>, with checked arithmetic.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The rectangle; its extents are negative when an edge is on the wrong side.</returns>
    /// <exception cref="OverflowException">An extent does not fit in 64 bits of EMU.</exception>
    public static Rect2D FromEdges(Length left, Length top, Length right, Length bottom)
    {
        return new Rect2D(left, top, right - left, bottom - top);
    }

    /// <summary>Returns the rectangle with negative extents turned positive by moving the origin; a normalized rectangle is returned unchanged (FR-CORE-084).</summary>
    /// <returns>The normalized rectangle.</returns>
    /// <exception cref="OverflowException">An extent is <see cref="long.MinValue"/> EMU, whose negation does not fit.</exception>
    public Rect2D Normalize()
    {
        Length x = X;
        Length y = Y;
        Length width = Width;
        Length height = Height;
        if (width.Emu < 0)
        {
            x += width;
            width = -width;
        }

        if (height.Emu < 0)
        {
            y += height;
            height = -height;
        }

        return new Rect2D(x, y, width, height);
    }

    /// <summary>Tells whether the point is inside; the left and top edges are inside, the right and bottom edges are outside (FR-CORE-082).</summary>
    /// <param name="point">The point to test.</param>
    /// <returns><see langword="true"/> when the point is inside a non-empty rectangle.</returns>
    /// <exception cref="OverflowException">The right or bottom edge does not fit in 64 bits of EMU.</exception>
    public bool Contains(Point2D point)
    {
        return point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
    }

    /// <summary>Tells whether another rectangle lies entirely inside this one; an empty rectangle on either side gives <see langword="false"/>.</summary>
    /// <param name="other">The rectangle to test.</param>
    /// <returns><see langword="true"/> when both are non-empty and <paramref name="other"/> does not extend beyond any edge.</returns>
    /// <exception cref="OverflowException">An edge does not fit in 64 bits of EMU.</exception>
    public bool Contains(Rect2D other)
    {
        return !IsEmpty && !other.IsEmpty
            && other.X >= X && other.Right <= Right
            && other.Y >= Y && other.Bottom <= Bottom;
    }

    /// <summary>Tells whether the two rectangles share area; rectangles that only touch at an edge do not, and empty rectangles never do.</summary>
    /// <param name="other">The rectangle to test.</param>
    /// <returns><see langword="true"/> when the intersection has a positive width and height.</returns>
    /// <exception cref="OverflowException">An edge does not fit in 64 bits of EMU.</exception>
    public bool IntersectsWith(Rect2D other)
    {
        return !IsEmpty && !other.IsEmpty
            && X < other.Right && other.X < Right
            && Y < other.Bottom && other.Y < Bottom;
    }

    /// <summary>Returns the intersection of two rectangles, or <see langword="null"/> when it is empty (FR-CORE-083).</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns>The shared area, or <see langword="null"/> when the rectangles do not share area.</returns>
    /// <exception cref="OverflowException">An edge does not fit in 64 bits of EMU.</exception>
    public static Rect2D? Intersect(Rect2D a, Rect2D b)
    {
        if (!a.IntersectsWith(b))
        {
            return null;
        }

        return FromEdges(
            Length.Max(a.X, b.X),
            Length.Max(a.Y, b.Y),
            Length.Min(a.Right, b.Right),
            Length.Min(a.Bottom, b.Bottom));
    }

    /// <summary>Returns the smallest rectangle that contains both operands; an empty operand is ignored and the other one is returned unchanged (FR-CORE-083).</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns>
    /// <paramref name="b"/> when <paramref name="a"/> is empty, otherwise <paramref name="a"/> when
    /// <paramref name="b"/> is empty, otherwise the bounding rectangle of both.
    /// </returns>
    /// <exception cref="OverflowException">An edge or extent does not fit in 64 bits of EMU.</exception>
    public static Rect2D Union(Rect2D a, Rect2D b)
    {
        if (a.IsEmpty)
        {
            return b;
        }

        if (b.IsEmpty)
        {
            return a;
        }

        return FromEdges(
            Length.Min(a.X, b.X),
            Length.Min(a.Y, b.Y),
            Length.Max(a.Right, b.Right),
            Length.Max(a.Bottom, b.Bottom));
    }

    /// <summary>Returns the rectangle moved by the given distances; the size is unchanged.</summary>
    /// <param name="dx">The distance to add to <see cref="X"/>.</param>
    /// <param name="dy">The distance to add to <see cref="Y"/>.</param>
    /// <returns>The moved rectangle.</returns>
    /// <exception cref="OverflowException">A coordinate does not fit in 64 bits of EMU.</exception>
    public Rect2D Offset(Length dx, Length dy)
    {
        return new Rect2D(X + dx, Y + dy, Width, Height);
    }

    /// <summary>Moves each edge outward by its own inset; negative insets move an edge inward and the result may have negative extents (FR-CORE-085).</summary>
    /// <param name="insets">The distance each edge moves outward.</param>
    /// <returns>The grown rectangle.</returns>
    /// <exception cref="OverflowException">A component does not fit in 64 bits of EMU.</exception>
    public Rect2D Inflate(Insets insets)
    {
        return new Rect2D(
            X - insets.Left,
            Y - insets.Top,
            Width + insets.Left + insets.Right,
            Height + insets.Top + insets.Bottom);
    }

    /// <summary>Moves each edge inward by its own inset; the result may have negative extents, which callers check with <see cref="IsEmpty"/> (FR-CORE-085).</summary>
    /// <param name="insets">The distance each edge moves inward.</param>
    /// <returns>The shrunk rectangle.</returns>
    /// <exception cref="OverflowException">A component does not fit in 64 bits of EMU.</exception>
    public Rect2D Deflate(Insets insets)
    {
        return new Rect2D(
            X + insets.Left,
            Y + insets.Top,
            Width - insets.Left - insets.Right,
            Height - insets.Top - insets.Bottom);
    }

    /// <summary>Converts the rectangle to page space: each of <see cref="X"/>, <see cref="Y"/>, <see cref="Width"/> and <see cref="Height"/> with <see cref="Length.ToPagePoints"/> (FR-CORE-088).</summary>
    /// <returns>The rectangle in points, as 32-bit floats.</returns>
    public RectangleF ToPageRect()
    {
        return new RectangleF(X.ToPagePoints(), Y.ToPagePoints(), Width.ToPagePoints(), Height.ToPagePoints());
    }

    /// <summary>Formats the rectangle as <c>(X, Y, Width, Height)</c> in EMU with the invariant culture.</summary>
    /// <returns>The text form, for example <c>(914400, 0, 1828800, 914400)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X.Emu}, {Y.Emu}, {Width.Emu}, {Height.Emu})");
    }

    private static Length Middle(Length origin, Length extent)
    {
        Int128 twice = ((Int128)origin.Emu * 2) + extent.Emu;
        Int128 rounded = Rounding.Divide(twice, 2, RoundingMode.NearestAwayFromZero);
        return new Length(checked((long)rounded));
    }
}
