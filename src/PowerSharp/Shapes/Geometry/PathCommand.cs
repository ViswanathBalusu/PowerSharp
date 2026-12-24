// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

// The path commands of custom geometry (spec 09 section 3.5, SR-SHP-059). The six kinds of the CT_Path choice are a closed
// hierarchy: the base constructor is not accessible outside the assembly. The records are immutable and carry value equality;
// every coordinate is a literal or a guide reference.

/// <summary>
/// A command of a <see cref="GeometryPath"/> (<c>a:path</c> child, ECMA-376 Part 1 section 20.1.9.15): <see cref="MoveToCommand"/>,
/// <see cref="LineToCommand"/>, <see cref="ArcToCommand"/>, <see cref="QuadraticBezierToCommand"/>,
/// <see cref="CubicBezierToCommand"/> or <see cref="CloseCommand"/>.
/// </summary>
[ModelHierarchy]
public abstract record PathCommand
{
    private protected PathCommand()
    {
    }
}

/// <summary>Starts a new figure at a point (<c>a:moveTo</c>).</summary>
/// <remarks><c>a:moveTo</c> (ECMA-376 Part 1, DrawingML).</remarks>
/// <param name="Point">The start point (<c>a:pt</c>).</param>
public sealed record MoveToCommand(GeometryPoint Point) : PathCommand;

/// <summary>Draws a straight line from the current point (<c>a:lnTo</c>).</summary>
/// <remarks><c>a:lnTo</c> (ECMA-376 Part 1, DrawingML).</remarks>
/// <param name="Point">The end point (<c>a:pt</c>).</param>
public sealed record LineToCommand(GeometryPoint Point) : PathCommand;

/// <summary>
/// Draws an arc of an ellipse that starts at the current point (<c>a:arcTo</c>). The angles are in 60,000ths of a degree; the
/// swing is positive clockwise.
/// </summary>
/// <remarks><c>a:arcTo</c> (ECMA-376 Part 1, section 20.1.9.3).</remarks>
/// <param name="WidthRadius">The horizontal radius of the ellipse (<c>wR</c>).</param>
/// <param name="HeightRadius">The vertical radius of the ellipse (<c>hR</c>).</param>
/// <param name="StartAngle">The angle of the current point on the ellipse (<c>stAng</c>, <c>ST_AdjAngle</c>).</param>
/// <param name="SwingAngle">The angle the arc sweeps (<c>swAng</c>, <c>ST_AdjAngle</c>).</param>
public sealed record ArcToCommand(GeometryValue WidthRadius, GeometryValue HeightRadius, GeometryValue StartAngle, GeometryValue SwingAngle) : PathCommand;

/// <summary>Draws a quadratic Bezier curve from the current point (<c>a:quadBezTo</c>).</summary>
/// <remarks><c>a:quadBezTo</c> (ECMA-376 Part 1, DrawingML).</remarks>
/// <param name="Control">The control point (the first <c>a:pt</c>).</param>
/// <param name="End">The end point (the second <c>a:pt</c>).</param>
public sealed record QuadraticBezierToCommand(GeometryPoint Control, GeometryPoint End) : PathCommand;

/// <summary>Draws a cubic Bezier curve from the current point (<c>a:cubicBezTo</c>).</summary>
/// <remarks><c>a:cubicBezTo</c> (ECMA-376 Part 1, section 20.1.9.7).</remarks>
/// <param name="Control1">The first control point (the first <c>a:pt</c>).</param>
/// <param name="Control2">The second control point (the second <c>a:pt</c>).</param>
/// <param name="End">The end point (the third <c>a:pt</c>).</param>
public sealed record CubicBezierToCommand(GeometryPoint Control1, GeometryPoint Control2, GeometryPoint End) : PathCommand;

/// <summary>Closes the current figure with a straight line to its start point (<c>a:close</c>). All instances are equal.</summary>
/// <remarks><c>a:close</c> (ECMA-376 Part 1, section 20.1.9.6).</remarks>
public sealed record CloseCommand : PathCommand;
