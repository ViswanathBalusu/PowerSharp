// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A connection site of custom geometry (<c>a:cxn</c>, ECMA-376 Part 1 section 20.1.9.9): the point where a connector can attach
/// and the angle at which it leaves the shape (spec 09 section 3.5, SR-SHP-056, FR-SHP-167). The sites of a geometry are numbered
/// by their position in <see cref="CustomGeometry.ConnectionSites"/>.
/// </summary>
/// <param name="Angle">The outward direction (<c>ang</c>, <c>ST_AdjAngle</c>): a literal in 60,000ths of a degree or a guide reference.</param>
/// <param name="Position">The position of the site (<c>a:pos</c>).</param>
public readonly record struct ConnectionSite(GeometryValue Angle, GeometryPoint Position);
