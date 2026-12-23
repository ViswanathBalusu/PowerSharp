// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The backdrop plane of a 3D scene (<c>a:backdrop</c>, FR-FMT-183, SR-FMT-103): an anchor point and the normal and up vectors
/// of the plane, in EMU.
/// </summary>
/// <remarks>The values are kept as declared. Two backdrops are equal when anchor, normal and up are equal.</remarks>
/// <param name="Anchor">The anchor point (<c>a:anchor</c>).</param>
/// <param name="Normal">The normal vector (<c>a:norm</c>).</param>
/// <param name="Up">The up vector (<c>a:up</c>).</param>
public sealed record Backdrop3D(Point3D Anchor, Vector3D Normal, Vector3D Up);

/// <summary>A point in 3D space (<c>CT_Point3D</c>, <c>x</c>, <c>y</c> and <c>z</c> of <c>ST_Coordinate</c>), in EMU.</summary>
/// <param name="X">The x coordinate.</param>
/// <param name="Y">The y coordinate.</param>
/// <param name="Z">The z coordinate.</param>
/// <remarks>Maps to CT_Point3D (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct Point3D(Length X, Length Y, Length Z);

/// <summary>A vector in 3D space (<c>CT_Vector3D</c>, <c>dx</c>, <c>dy</c> and <c>dz</c> of <c>ST_Coordinate</c>), in EMU.</summary>
/// <param name="Dx">The x component.</param>
/// <param name="Dy">The y component.</param>
/// <param name="Dz">The z component.</param>
/// <remarks>Maps to CT_Vector3D (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct Vector3D(Length Dx, Length Dy, Length Dz);
