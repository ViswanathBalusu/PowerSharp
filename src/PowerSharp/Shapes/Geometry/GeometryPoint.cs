// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A point of custom geometry: the two coordinates of an <c>a:pt</c> (<c>ST_AdjCoordinate</c>, ECMA-376 Part 1 section 20.1.9.17),
/// each a literal or a guide reference (spec 09 section 3.5, SR-SHP-059). The default value is (0, 0).
/// </summary>
/// <param name="X">The horizontal coordinate (<c>x</c>).</param>
/// <param name="Y">The vertical coordinate (<c>y</c>).</param>
public readonly record struct GeometryPoint(GeometryValue X, GeometryValue Y);
