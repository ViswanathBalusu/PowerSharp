// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Primitives.Geometry;

/// <summary>
/// An axis-aligned rectangle in page space, in points (1/72 inch), stored as 32-bit floats (spec 03 section 3,
/// FR-CORE-087). The default value is the empty rectangle at the origin.
/// </summary>
/// <remarks>
/// <para>
/// The rectangle is half-open like <c>Rect2D</c>: the left and top edges are inside, the right and bottom edges
/// are outside. A rectangle is <see cref="IsEmpty"/> when its width or height is zero, negative or NaN; empty
/// rectangles contain nothing, intersect nothing and are ignored by <see cref="Union(RectangleF, RectangleF)"/>.
/// </para>
/// <para>
/// Negative extents are kept as given; <see cref="Normalize"/> moves the origin so that the extents become
/// positive. Equality compares the four stored components, so a rectangle with a negative width does not equal its
/// normalized form. NaN and infinities are stored and propagate like in <see cref="PointF"/>; <see cref="IsFinite"/>
/// reports them. Only the extents decide <see cref="IsEmpty"/>: a NaN width or height is empty, while a NaN position is not,
/// so <see cref="Contains(PointF)"/>, <see cref="IntersectsWith(RectangleF)"/> and <see cref="Intersect(RectangleF, RectangleF)"/>
/// give <see langword="false"/> or <see langword="null"/> for it (every comparison with NaN is false) and
/// <see cref="Union(RectangleF, RectangleF)"/> propagates the NaN.
/// </para>
/// <para>
/// The arithmetic is unchecked 32-bit float arithmetic; edges that overflow the float range become infinite.
/// The type does not depend on <c>System.Drawing</c>.
/// </para>
/// </remarks>
/// <param name="X">The left edge in points.</param>
/// <param name="Y">The top edge in points; y grows downward.</param>
/// <param name="Width">The extent along x in points.</param>
/// <param name="Height">The extent along y in points.</param>
public readonly record struct RectangleF(float X, float Y, float Width, float Height)
{
    /// <summary>Initializes a rectangle from its top-left corner and its size.</summary>
    /// <param name="location">The top-left corner.</param>
    /// <param name="size">The width and height.</param>
    public RectangleF(PointF location, SizeF size)
        : this(location.X, location.Y, size.Width, size.Height)
    {
    }

    /// <summary>Gets the left edge, <see cref="X"/>.</summary>
    public float Left => X;

    /// <summary>Gets the top edge, <see cref="Y"/>.</summary>
    public float Top => Y;

    /// <summary>Gets the right edge, <c>X + Width</c>.</summary>
    public float Right => X + Width;

    /// <summary>Gets the bottom edge, <c>Y + Height</c>.</summary>
    public float Bottom => Y + Height;

    /// <summary>Gets the top-left corner.</summary>
    public PointF Location => new PointF(X, Y);

    /// <summary>Gets the width and height.</summary>
    public SizeF Size => new SizeF(Width, Height);

    /// <summary>Gets the center, <c>(X + Width / 2, Y + Height / 2)</c>.</summary>
    public PointF Center => new PointF(X + (Width / 2f), Y + (Height / 2f));

    /// <summary>Gets a value that tells whether the rectangle has no area: the width or the height is zero, negative or NaN.</summary>
    public bool IsEmpty => !(Width > 0f && Height > 0f);

    /// <summary>Gets a value that tells whether all four components are finite (neither NaN nor infinite).</summary>
    public bool IsFinite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Width) && float.IsFinite(Height);

    /// <summary>Creates a rectangle from its four edges; the width and height are <c>right - left</c> and <c>bottom - top</c>.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The rectangle; its extents are negative when an edge is on the wrong side.</returns>
    public static RectangleF FromEdges(float left, float top, float right, float bottom)
    {
        return new RectangleF(left, top, right - left, bottom - top);
    }

    /// <summary>Returns the rectangle with negative extents turned positive by moving the origin; a normalized rectangle is returned unchanged.</summary>
    /// <returns>The normalized rectangle.</returns>
    public RectangleF Normalize()
    {
        float x = X;
        float y = Y;
        float width = Width;
        float height = Height;
        if (width < 0f)
        {
            x += width;
            width = -width;
        }

        if (height < 0f)
        {
            y += height;
            height = -height;
        }

        return new RectangleF(x, y, width, height);
    }

    /// <summary>Tells whether the point is inside; the left and top edges are inside, the right and bottom edges are outside.</summary>
    /// <param name="point">The point to test.</param>
    /// <returns><see langword="true"/> when the point is inside a non-empty rectangle.</returns>
    public bool Contains(PointF point)
    {
        return point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
    }

    /// <summary>Tells whether another rectangle lies entirely inside this one; an empty rectangle on either side gives <see langword="false"/>.</summary>
    /// <param name="other">The rectangle to test.</param>
    /// <returns><see langword="true"/> when both are non-empty and <paramref name="other"/> does not extend beyond any edge.</returns>
    public bool Contains(RectangleF other)
    {
        return !IsEmpty && !other.IsEmpty
            && other.X >= X && other.Right <= Right
            && other.Y >= Y && other.Bottom <= Bottom;
    }

    /// <summary>Tells whether the two rectangles share area; rectangles that only touch at an edge do not, and empty rectangles never do.</summary>
    /// <param name="other">The rectangle to test.</param>
    /// <returns><see langword="true"/> when the intersection has a positive width and height.</returns>
    public bool IntersectsWith(RectangleF other)
    {
        return !IsEmpty && !other.IsEmpty
            && X < other.Right && other.X < Right
            && Y < other.Bottom && other.Y < Bottom;
    }

    /// <summary>Returns the intersection of two rectangles, or <see langword="null"/> when it is empty.</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns>The shared area, or <see langword="null"/> when the rectangles do not share area.</returns>
    public static RectangleF? Intersect(RectangleF a, RectangleF b)
    {
        if (!a.IntersectsWith(b))
        {
            return null;
        }

        float left = Math.Max(a.X, b.X);
        float top = Math.Max(a.Y, b.Y);
        float right = Math.Min(a.Right, b.Right);
        float bottom = Math.Min(a.Bottom, b.Bottom);
        return FromEdges(left, top, right, bottom);
    }

    /// <summary>Returns the smallest rectangle that contains both operands; an empty operand is ignored and the other one is returned unchanged.</summary>
    /// <param name="a">The first rectangle.</param>
    /// <param name="b">The second rectangle.</param>
    /// <returns>
    /// <paramref name="b"/> when <paramref name="a"/> is empty, otherwise <paramref name="a"/> when
    /// <paramref name="b"/> is empty, otherwise the bounding rectangle of both.
    /// </returns>
    public static RectangleF Union(RectangleF a, RectangleF b)
    {
        if (a.IsEmpty)
        {
            return b;
        }

        if (b.IsEmpty)
        {
            return a;
        }

        float left = Math.Min(a.X, b.X);
        float top = Math.Min(a.Y, b.Y);
        float right = Math.Max(a.Right, b.Right);
        float bottom = Math.Max(a.Bottom, b.Bottom);
        return FromEdges(left, top, right, bottom);
    }

    /// <summary>Returns the rectangle moved by the given distances; the size is unchanged.</summary>
    /// <param name="dx">The distance to add to <see cref="X"/>.</param>
    /// <param name="dy">The distance to add to <see cref="Y"/>.</param>
    /// <returns>The moved rectangle.</returns>
    public RectangleF Offset(float dx, float dy)
    {
        return new RectangleF(X + dx, Y + dy, Width, Height);
    }

    /// <summary>Moves each edge outward by its own amount; the result may have negative extents for negative amounts.</summary>
    /// <param name="left">The amount to move the left edge to the left.</param>
    /// <param name="top">The amount to move the top edge up.</param>
    /// <param name="right">The amount to move the right edge to the right.</param>
    /// <param name="bottom">The amount to move the bottom edge down.</param>
    /// <returns>The grown rectangle.</returns>
    public RectangleF Inflate(float left, float top, float right, float bottom)
    {
        return new RectangleF(X - left, Y - top, Width + left + right, Height + top + bottom);
    }

    /// <summary>Moves the left and right edges outward by <paramref name="horizontal"/> and the top and bottom edges outward by <paramref name="vertical"/>.</summary>
    /// <param name="horizontal">The amount for the left and right edges.</param>
    /// <param name="vertical">The amount for the top and bottom edges.</param>
    /// <returns>The grown rectangle.</returns>
    public RectangleF Inflate(float horizontal, float vertical)
    {
        return Inflate(horizontal, vertical, horizontal, vertical);
    }

    /// <summary>Moves each edge inward by its own amount; the result may have negative extents, which callers check with <see cref="IsEmpty"/>.</summary>
    /// <param name="left">The amount to move the left edge to the right.</param>
    /// <param name="top">The amount to move the top edge down.</param>
    /// <param name="right">The amount to move the right edge to the left.</param>
    /// <param name="bottom">The amount to move the bottom edge up.</param>
    /// <returns>The shrunk rectangle.</returns>
    public RectangleF Deflate(float left, float top, float right, float bottom)
    {
        return new RectangleF(X + left, Y + top, Width - left - right, Height - top - bottom);
    }

    /// <summary>Moves the left and right edges inward by <paramref name="horizontal"/> and the top and bottom edges inward by <paramref name="vertical"/>.</summary>
    /// <param name="horizontal">The amount for the left and right edges.</param>
    /// <param name="vertical">The amount for the top and bottom edges.</param>
    /// <returns>The shrunk rectangle.</returns>
    public RectangleF Deflate(float horizontal, float vertical)
    {
        return Deflate(horizontal, vertical, horizontal, vertical);
    }

    /// <summary>Formats the rectangle as <c>(X, Y, Width, Height)</c> with the invariant culture and the shortest round-trippable digits.</summary>
    /// <returns>The text form, for example <c>(10, 20, 300, 150)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X}, {Y}, {Width}, {Height})");
    }
}
