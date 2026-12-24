// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

// The adjust handles of custom geometry (spec 09 section 3.5, SR-SHP-054, SR-SHP-055). The two kinds of the EG_AdjustHandle
// choice are a closed hierarchy: the base constructor is not accessible outside the assembly. The records are immutable and
// carry value equality.

/// <summary>
/// An adjust handle of custom geometry (<c>a:ahLst</c> child, ECMA-376 Part 1 section 20.1.9.1): the point the user drags and
/// the adjust values it changes. A handle is either an <see cref="XYHandle"/> (<c>a:ahXY</c>) or a <see cref="PolarHandle"/>
/// (<c>a:ahPolar</c>).
/// </summary>
[ModelHierarchy]
public abstract record AdjustHandle
{
    private protected AdjustHandle(GeometryPoint position)
    {
        Position = position;
    }

    /// <summary>Gets the position of the handle (<c>a:pos</c>), in the coordinate space of the shape.</summary>
    public GeometryPoint Position { get; init; }
}

/// <summary>
/// A handle that moves two adjust values along the horizontal and vertical axes (<c>a:ahXY</c>). Each axis is bound to the name
/// of an adjust value and limited by a minimum and a maximum; an axis without a name does not change an adjust value.
/// </summary>
/// <remarks><c>a:ahXY</c> (ECMA-376 Part 1, section 20.1.9).</remarks>
/// <param name="Position">The position of the handle (<c>a:pos</c>).</param>
/// <param name="GuideX">The name of the adjust value the horizontal movement changes (<c>gdRefX</c>), or <see langword="null"/>.</param>
/// <param name="MinX">The smallest value of the horizontal axis (<c>minX</c>), or <see langword="null"/> when not declared.</param>
/// <param name="MaxX">The largest value of the horizontal axis (<c>maxX</c>), or <see langword="null"/> when not declared.</param>
/// <param name="GuideY">The name of the adjust value the vertical movement changes (<c>gdRefY</c>), or <see langword="null"/>.</param>
/// <param name="MinY">The smallest value of the vertical axis (<c>minY</c>), or <see langword="null"/> when not declared.</param>
/// <param name="MaxY">The largest value of the vertical axis (<c>maxY</c>), or <see langword="null"/> when not declared.</param>
public sealed record XYHandle(
    GeometryPoint Position,
    string? GuideX,
    GeometryValue? MinX,
    GeometryValue? MaxX,
    string? GuideY,
    GeometryValue? MinY,
    GeometryValue? MaxY) : AdjustHandle(Position);

/// <summary>
/// A handle that moves two adjust values along a radius and an angle around the center of the shape (<c>a:ahPolar</c>). Each
/// part is bound to the name of an adjust value and limited by a minimum and a maximum.
/// </summary>
/// <remarks><c>a:ahPolar</c> (ECMA-376 Part 1, section 20.1.9).</remarks>
/// <param name="Position">The position of the handle (<c>a:pos</c>).</param>
/// <param name="GuideRadius">The name of the adjust value the radial movement changes (<c>gdRefR</c>), or <see langword="null"/>.</param>
/// <param name="MinRadius">The smallest radius (<c>minR</c>), or <see langword="null"/> when not declared.</param>
/// <param name="MaxRadius">The largest radius (<c>maxR</c>), or <see langword="null"/> when not declared.</param>
/// <param name="GuideAngle">The name of the adjust value the angular movement changes (<c>gdRefAng</c>), or <see langword="null"/>.</param>
/// <param name="MinAngle">The smallest angle (<c>minAng</c>, <c>ST_AdjAngle</c>), or <see langword="null"/> when not declared.</param>
/// <param name="MaxAngle">The largest angle (<c>maxAng</c>, <c>ST_AdjAngle</c>), or <see langword="null"/> when not declared.</param>
public sealed record PolarHandle(
    GeometryPoint Position,
    string? GuideRadius,
    GeometryValue? MinRadius,
    GeometryValue? MaxRadius,
    string? GuideAngle,
    GeometryValue? MinAngle,
    GeometryValue? MaxAngle) : AdjustHandle(Position);
