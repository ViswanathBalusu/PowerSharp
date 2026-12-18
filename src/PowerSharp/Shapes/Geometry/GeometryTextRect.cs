// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The text rectangle of custom geometry (<c>a:rect</c>, ECMA-376 Part 1 section 20.1.9.22): four edges, each a literal or a
/// guide reference (<c>ST_AdjCoordinate</c>), in the coordinate space of the shape (spec 09 section 3.5, SR-SHP-057). The
/// edges are kept as declared; evaluation normalizes them (FR-SHP-137).
/// </summary>
/// <param name="Left">The left edge (<c>l</c>).</param>
/// <param name="Top">The top edge (<c>t</c>).</param>
/// <param name="Right">The right edge (<c>r</c>).</param>
/// <param name="Bottom">The bottom edge (<c>b</c>).</param>
public sealed record GeometryTextRect(GeometryValue Left, GeometryValue Top, GeometryValue Right, GeometryValue Bottom);
