// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// The transform of a group shape exactly as its file declares it (<c>a:xfrm</c> of <c>p:grpSpPr</c>, <c>CT_GroupTransform2D</c>;
/// ECMA-376 Part 1 §20.1.7.5, spec 09 section 5.4, FR-SHP-050, SR-SHP-041): the components of <see cref="DeclaredTransform"/>
/// plus the child coordinate space (<c>a:chOff</c> and <c>a:chExt</c>) that maps the group's children onto its frame. Every
/// component is nullable so that a partial <c>a:xfrm</c> round-trips.
/// </summary>
/// <remarks>
/// The rotation is kept as given (FR-SHP-052). The validation of the properties is that of <see cref="DeclaredTransform"/>:
/// the offsets are within <c>ST_Coordinate</c> and the extents within <c>ST_PositiveCoordinate</c> (IR-SHP-011); a child
/// extent of zero is valid here and is repaired, with PS0904, when the transform of the children is computed.
/// </remarks>
public sealed record DeclaredGroupTransform
{
    private readonly Point2D? _offset;
    private readonly Size2D? _extent;
    private readonly Point2D? _childOffset;
    private readonly Size2D? _childExtent;

    /// <summary>Initializes a group transform from its declared components.</summary>
    /// <param name="offset">The top-left corner of the group frame (<c>a:off</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="extent">The width and height of the group frame (<c>a:ext</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="childOffset">The top-left corner of the child coordinate space (<c>a:chOff</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="childExtent">The width and height of the child coordinate space (<c>a:chExt</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="rotation">The clockwise rotation (<c>rot</c>) as read, or <see langword="null"/> when not declared.</param>
    /// <param name="flipHorizontal">The <c>flipH</c> attribute, or <see langword="null"/> when not declared.</param>
    /// <param name="flipVertical">The <c>flipV</c> attribute, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An offset is outside <c>ST_Coordinate</c>, or an extent is negative or above <c>ST_PositiveCoordinate</c>.
    /// </exception>
    public DeclaredGroupTransform(
        Point2D? offset,
        Size2D? extent,
        Point2D? childOffset,
        Size2D? childExtent,
        Angle? rotation,
        bool? flipHorizontal,
        bool? flipVertical)
    {
        _offset = TransformValidation.CheckOffset(offset, nameof(offset));
        _extent = TransformValidation.CheckExtent(extent, nameof(extent));
        _childOffset = TransformValidation.CheckOffset(childOffset, nameof(childOffset));
        _childExtent = TransformValidation.CheckExtent(childExtent, nameof(childExtent));
        Rotation = rotation;
        FlipHorizontal = flipHorizontal;
        FlipVertical = flipVertical;
    }

    /// <summary>Gets the declared top-left corner of the group frame (<c>a:off</c>), or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside <c>ST_Coordinate</c> (setter).</exception>
    public Point2D? Offset
    {
        get => _offset;
        init => _offset = TransformValidation.CheckOffset(value, nameof(Offset));
    }

    /// <summary>Gets the declared width and height of the group frame (<c>a:ext</c>), or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or above <c>ST_PositiveCoordinate</c> (setter).</exception>
    public Size2D? Extent
    {
        get => _extent;
        init => _extent = TransformValidation.CheckExtent(value, nameof(Extent));
    }

    /// <summary>Gets the declared top-left corner of the child coordinate space (<c>a:chOff</c>), or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside <c>ST_Coordinate</c> (setter).</exception>
    public Point2D? ChildOffset
    {
        get => _childOffset;
        init => _childOffset = TransformValidation.CheckOffset(value, nameof(ChildOffset));
    }

    /// <summary>Gets the declared width and height of the child coordinate space (<c>a:chExt</c>), or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or above <c>ST_PositiveCoordinate</c> (setter).</exception>
    public Size2D? ChildExtent
    {
        get => _childExtent;
        init => _childExtent = TransformValidation.CheckExtent(value, nameof(ChildExtent));
    }

    /// <summary>Gets the declared rotation exactly as read (<c>rot</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public Angle? Rotation { get; init; }

    /// <summary>Gets the declared <c>flipH</c>, or <see langword="null"/> when the attribute is absent.</summary>
    public bool? FlipHorizontal { get; init; }

    /// <summary>Gets the declared <c>flipV</c>, or <see langword="null"/> when the attribute is absent.</summary>
    public bool? FlipVertical { get; init; }

    /// <summary>Gets a value indicating whether no component is declared (an empty <c>a:xfrm</c>).</summary>
    public bool IsEmpty =>
        Offset is null && Extent is null && ChildOffset is null && ChildExtent is null
        && Rotation is null && FlipHorizontal is null && FlipVertical is null;
}
