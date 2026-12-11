// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

#pragma warning disable PSR003 // Evaluated geometry is in fractional shape-local EMU as doubles (spec 09 section 3.6), not Length values.

/// <summary>
/// A connection site of an evaluated geometry (<c>a:cxn</c> of <c>a:cxnLst</c>, ECMA-376 Part 1 section 20.1.9.9; spec 09
/// section 3.6, FR-SHP-135): where a connector can attach and the direction in which it leaves the shape.
/// </summary>
/// <param name="X">The x of the site in shape-local EMU (<c>a:pos@x</c>).</param>
/// <param name="Y">The y of the site in shape-local EMU (<c>a:pos@y</c>).</param>
/// <param name="Direction">
/// The outward direction in radians, from the positive x axis towards the positive y axis (clockwise on the slide), in the range
/// 0 (included) to 2π (excluded): <c>a:cxn@ang</c> in 60,000ths of a degree, taken modulo a full turn. 0 points right, π/2 down,
/// π left and 3π/2 up.
/// </param>
/// <remarks>
/// The position of a site in <see cref="EvaluatedGeometry.ConnectionSites"/> is its site index (<c>a:stCxn@idx</c>,
/// <c>a:endCxn@idx</c>), counted from 0. A value that is not finite (a guide that overflowed) is kept as it was computed.
/// </remarks>
public readonly record struct EvaluatedConnectionSite(double X, double Y, double Direction);
