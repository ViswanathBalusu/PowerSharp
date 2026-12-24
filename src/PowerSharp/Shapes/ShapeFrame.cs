// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// The effective frame of a shape: where its unrotated bounding box is, how far it is rotated about the center of that box and
/// whether it is mirrored (spec 09 sections 3.4 and 6.2, IR-SHP-006, FR-SHP-051, FR-SHP-052). It is the result of resolving each
/// component of a <see cref="DeclaredTransform"/> through the placeholder chain, so none of its components is missing.
/// </summary>
/// <remarks>
/// <para>
/// The offset (<see cref="X"/>, <see cref="Y"/>) and the extent (<see cref="Width"/>, <see cref="Height"/>) are in EMU in the
/// coordinate space of the shape's parent. <see cref="Rotation"/> is clockwise and normalized to [0, 21,600,000) units, that is
/// 0 up to but not including 360 degrees (FR-SHP-052); the declared value, which a file may give as a negative angle or as one
/// of a full turn or more, stays in <see cref="DeclaredTransform.Rotation"/>. A shape is rotated about the center of its
/// unrotated frame, and a flip mirrors it within that frame before the rotation, so neither changes <see cref="Bounds"/> or
/// <see cref="RotatedBounds"/>.
/// </para>
/// <para>
/// A frame is a value: <c>default</c> is a frame of zero size at the origin without rotation or flips. The constructor
/// validates the numbers like the public setters of the model (IR-SHP-011): the offset must be within <c>ST_Coordinate</c> and
/// the extent within <c>ST_PositiveCoordinate</c>, so a frame is never negative-sized.
/// </para>
/// The offset, extent, rotation and flips of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6), in the coordinates of the parent.
/// </remarks>
public readonly record struct ShapeFrame
{
    /// <summary>Initializes a frame.</summary>
    /// <param name="x">The left edge of the unrotated frame, within <c>ST_Coordinate</c>.</param>
    /// <param name="y">The top edge of the unrotated frame, within <c>ST_Coordinate</c>.</param>
    /// <param name="width">The width of the unrotated frame, within <c>ST_PositiveCoordinate</c> (not negative).</param>
    /// <param name="height">The height of the unrotated frame, within <c>ST_PositiveCoordinate</c> (not negative).</param>
    /// <param name="rotation">The clockwise rotation about the center; any value is accepted and normalized to [0, 21,600,000).</param>
    /// <param name="flipHorizontal"><see langword="true"/> when the shape is mirrored left to right.</param>
    /// <param name="flipVertical"><see langword="true"/> when the shape is mirrored top to bottom.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is outside <c>ST_Coordinate</c>, or <paramref name="width"/> or
    /// <paramref name="height"/> is negative or above <c>ST_PositiveCoordinate</c>; the exception names the parameter.
    /// </exception>
    public ShapeFrame(Length x, Length y, Length width, Length height, Angle rotation, bool flipHorizontal, bool flipVertical)
    {
        X = TransformValidation.CheckCoordinate(x, nameof(x));
        Y = TransformValidation.CheckCoordinate(y, nameof(y));
        Width = TransformValidation.CheckPositiveCoordinate(width, nameof(width));
        Height = TransformValidation.CheckPositiveCoordinate(height, nameof(height));
        Rotation = rotation.Normalize();
        FlipHorizontal = flipHorizontal;
        FlipVertical = flipVertical;
    }

    /// <summary>Gets the left edge of the unrotated frame.</summary>
    public Length X { get; }

    /// <summary>Gets the top edge of the unrotated frame; y grows downward.</summary>
    public Length Y { get; }

    /// <summary>Gets the width of the unrotated frame.</summary>
    public Length Width { get; }

    /// <summary>Gets the height of the unrotated frame.</summary>
    public Length Height { get; }

    /// <summary>Gets the clockwise rotation about the center of the frame, normalized to [0, 21,600,000) units (FR-SHP-052).</summary>
    public Angle Rotation { get; }

    /// <summary>Gets a value indicating whether the shape is mirrored left to right (<c>flipH</c>).</summary>
    public bool FlipHorizontal { get; }

    /// <summary>Gets a value indicating whether the shape is mirrored top to bottom (<c>flipV</c>).</summary>
    public bool FlipVertical { get; }

    /// <summary>Gets the top-left corner of the unrotated frame.</summary>
    public Point2D Offset => new(X, Y);

    /// <summary>Gets the width and height of the unrotated frame.</summary>
    public Size2D Extent => new(Width, Height);

    /// <summary>Gets the unrotated frame as a rectangle.</summary>
    public Rect2D Bounds => new(X, Y, Width, Height);

    /// <summary>
    /// Gets the center of the frame, <c>(X + Width / 2, Y + Height / 2)</c>, each component rounded to the nearest EMU with ties
    /// away from zero. The rotation is about this point, so it is also the center of <see cref="RotatedBounds"/>.
    /// </summary>
    public Point2D Center => Bounds.Center;

    /// <summary>
    /// Gets the smallest axis-aligned rectangle that contains the frame after the rotation about its center. The edges are
    /// computed in double precision from the half extents and <see cref="Angle.SinCos"/> (exact for multiples of 90 degrees),
    /// each rounded to the nearest EMU with ties away from zero; so a rotation by a multiple of 180 degrees gives
    /// <see cref="Bounds"/>, and one by an odd multiple of 90 degrees swaps the extents about the same center. Flips do not
    /// change it.
    /// </summary>
    /// <exception cref="OverflowException">A rotated edge does not fit in 64 bits of EMU.</exception>
    public Rect2D RotatedBounds
    {
        get
        {
            if (Rotation.Units == 0)
            {
                return Bounds;
            }

            (double sin, double cos) = Rotation.SinCos();
            double halfWidth = Width.Emu / 2.0;
            double halfHeight = Height.Emu / 2.0;
            double reachX = Math.Abs(halfWidth * cos) + Math.Abs(halfHeight * sin);
            double reachY = Math.Abs(halfWidth * sin) + Math.Abs(halfHeight * cos);
            double centerX = X.Emu + halfWidth;
            double centerY = Y.Emu + halfHeight;
            return Rect2D.FromEdges(
                RoundEdge(centerX - reachX),
                RoundEdge(centerY - reachY),
                RoundEdge(centerX + reachX),
                RoundEdge(centerY + reachY));
        }
    }

    /// <summary>Returns the components in the order of the constructor.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="rotation">The normalized rotation.</param>
    /// <param name="flipHorizontal">The horizontal flip.</param>
    /// <param name="flipVertical">The vertical flip.</param>
    public void Deconstruct(
        out Length x,
        out Length y,
        out Length width,
        out Length height,
        out Angle rotation,
        out bool flipHorizontal,
        out bool flipVertical)
    {
        x = X;
        y = Y;
        width = Width;
        height = Height;
        rotation = Rotation;
        flipHorizontal = FlipHorizontal;
        flipVertical = FlipVertical;
    }

    private static Length RoundEdge(double value)
    {
        return new Length(checked((long)Math.Round(value, MidpointRounding.AwayFromZero)));
    }
}
