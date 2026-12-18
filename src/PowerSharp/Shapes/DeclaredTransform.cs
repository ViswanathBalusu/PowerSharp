// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// The transform of a shape exactly as its file declares it (<c>a:xfrm</c> of <c>p:spPr</c>, <c>p:xfrm</c> of a graphic frame;
/// ECMA-376 Part 1 §20.1.7.6, spec 09 sections 3.4 and 5.4, FR-SHP-050, SR-SHP-040): every component is nullable, so a
/// partial <c>a:xfrm</c> (only <c>a:off</c>, only <c>a:ext</c>, no <c>rot</c>) is kept as it was read and written back as it was
/// found. A component that is <see langword="null"/> is resolved from the placeholder chain when the effective frame is
/// computed (FR-SHP-051); it is not zero.
/// </summary>
/// <remarks>
/// <para>
/// The rotation is kept as given, whatever its value: a negative angle or one of a full turn or more is a declared value that
/// round-trips (FR-SHP-052, SR-SHP-044); only <see cref="ShapeFrame.Rotation"/> is normalized. A record is immutable; change a
/// component with <c>transform with { Offset = … }</c>.
/// </para>
/// <para>
/// Every property setter validates its value like the public setters of the model (IR-SHP-011): the offset is within
/// <c>ST_Coordinate</c> and the extent within <c>ST_PositiveCoordinate</c> (no extent is negative). A reader clamps values of a
/// damaged file before it creates the record, and reports PS0909.
/// </para>
/// </remarks>
public sealed record DeclaredTransform
{
    private readonly Point2D? _offset;
    private readonly Size2D? _extent;

    /// <summary>Initializes a transform from its declared components.</summary>
    /// <param name="offset">The top-left corner of the frame (<c>a:off</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="extent">The width and height of the frame (<c>a:ext</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="rotation">The clockwise rotation (<c>rot</c>) as read, or <see langword="null"/> when not declared.</param>
    /// <param name="flipHorizontal">The <c>flipH</c> attribute, or <see langword="null"/> when not declared.</param>
    /// <param name="flipVertical">The <c>flipV</c> attribute, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A coordinate of <paramref name="offset"/> is outside <c>ST_Coordinate</c>, or an extent of <paramref name="extent"/> is
    /// negative or above <c>ST_PositiveCoordinate</c>.
    /// </exception>
    public DeclaredTransform(Point2D? offset, Size2D? extent, Angle? rotation, bool? flipHorizontal, bool? flipVertical)
    {
        _offset = TransformValidation.CheckOffset(offset, nameof(offset));
        _extent = TransformValidation.CheckExtent(extent, nameof(extent));
        Rotation = rotation;
        FlipHorizontal = flipHorizontal;
        FlipVertical = flipVertical;
    }

    /// <summary>Gets the declared top-left corner (<c>a:off</c>), or <see langword="null"/> when the element has none.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside <c>ST_Coordinate</c> (setter).</exception>
    public Point2D? Offset
    {
        get => _offset;
        init => _offset = TransformValidation.CheckOffset(value, nameof(Offset));
    }

    /// <summary>Gets the declared width and height (<c>a:ext</c>), or <see langword="null"/> when the element has none.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or above <c>ST_PositiveCoordinate</c> (setter).</exception>
    public Size2D? Extent
    {
        get => _extent;
        init => _extent = TransformValidation.CheckExtent(value, nameof(Extent));
    }

    /// <summary>Gets the declared rotation exactly as read (<c>rot</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public Angle? Rotation { get; init; }

    /// <summary>Gets the declared <c>flipH</c>, or <see langword="null"/> when the attribute is absent.</summary>
    public bool? FlipHorizontal { get; init; }

    /// <summary>Gets the declared <c>flipV</c>, or <see langword="null"/> when the attribute is absent.</summary>
    public bool? FlipVertical { get; init; }

    /// <summary>Gets a value indicating whether no component is declared (an empty <c>a:xfrm</c>).</summary>
    public bool IsEmpty => Offset is null && Extent is null && Rotation is null && FlipHorizontal is null && FlipVertical is null;
}

/// <summary>The checks shared by the transform value types (IR-SHP-011).</summary>
internal static class TransformValidation
{
    /// <summary>Checks that a point lies within <c>ST_Coordinate</c> on both axes.</summary>
    /// <param name="value">The point, or <see langword="null"/>.</param>
    /// <param name="paramName">The name of the parameter or property.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside <c>ST_Coordinate</c>.</exception>
    public static Point2D? CheckOffset(Point2D? value, string paramName)
    {
        if (value is { } point)
        {
            _ = CheckCoordinate(point.X, paramName);
            _ = CheckCoordinate(point.Y, paramName);
        }

        return value;
    }

    /// <summary>Checks that a size is within <c>ST_PositiveCoordinate</c> on both axes.</summary>
    /// <param name="value">The size, or <see langword="null"/>.</param>
    /// <param name="paramName">The name of the parameter or property.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or above <c>ST_PositiveCoordinate</c>.</exception>
    public static Size2D? CheckExtent(Size2D? value, string paramName)
    {
        if (value is { } size)
        {
            _ = CheckPositiveCoordinate(size.Width, paramName);
            _ = CheckPositiveCoordinate(size.Height, paramName);
        }

        return value;
    }

    /// <summary>Checks that a length is within <c>ST_Coordinate</c>.</summary>
    /// <param name="value">The length.</param>
    /// <param name="paramName">The name of the parameter or property.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is outside <c>ST_Coordinate</c>.</exception>
    public static Length CheckCoordinate(Length value, string paramName)
    {
        if (!value.IsCoordinate)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value.Emu,
                "A coordinate is within ST_Coordinate, " + Length.MinCoordinate.Emu + " to " + Length.MaxCoordinate.Emu + " EMU.");
        }

        return value;
    }

    /// <summary>Checks that a length is within <c>ST_PositiveCoordinate</c>: not negative and not above the largest coordinate.</summary>
    /// <param name="value">The length.</param>
    /// <param name="paramName">The name of the parameter or property.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or above <c>ST_PositiveCoordinate</c>.</exception>
    public static Length CheckPositiveCoordinate(Length value, string paramName)
    {
        if (value.Emu < 0 || value.Emu > Length.MaxCoordinate.Emu)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                value.Emu,
                "An extent is within ST_PositiveCoordinate, 0 to " + Length.MaxCoordinate.Emu + " EMU.");
        }

        return value;
    }
}
