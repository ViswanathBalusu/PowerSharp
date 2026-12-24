// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

#pragma warning disable PSR003 // Evaluated geometry is in fractional shape-local EMU as doubles (spec 09 section 3.6), not Length values.

/// <summary>
/// An adjust handle of an evaluated geometry (<c>a:ahXY</c> or <c>a:ahPolar</c> of <c>a:ahLst</c>, ECMA-376 Part 1 sections
/// 20.1.9.1 and 20.1.9.2; spec 09 section 3.6, FR-SHP-137): where an editor draws it, which adjust values it moves and between
/// which limits.
/// </summary>
/// <param name="Kind">Whether the handle moves two coordinates (<see cref="HandleKind.XY"/>) or a radius and an angle (<see cref="HandleKind.Polar"/>).</param>
/// <param name="X">The x of the handle in shape-local EMU (<c>a:pos@x</c>).</param>
/// <param name="Y">The y of the handle in shape-local EMU (<c>a:pos@y</c>).</param>
/// <param name="First">
/// The adjust value bound to the x position of an XY handle (<c>gdRefX</c>, <c>minX</c>, <c>maxX</c>) or to the radius of a polar
/// handle (<c>gdRefR</c>, <c>minR</c>, <c>maxR</c>).
/// </param>
/// <param name="Second">
/// The adjust value bound to the y position of an XY handle (<c>gdRefY</c>, <c>minY</c>, <c>maxY</c>) or to the angle of a polar
/// handle (<c>gdRefAng</c>, <c>minAng</c>, <c>maxAng</c>).
/// </param>
/// <remarks>
/// The limits are those the handle offers when it is dragged; evaluation does not apply them to the adjust values (FR-SHP-084).
/// Handles are in <see cref="EvaluatedGeometry.Handles"/> in <c>ahLst</c> order; <see cref="AdjustmentInfo.HandleIndex"/> is a
/// position in that list.
/// </remarks>
public sealed record EvaluatedHandle(HandleKind Kind, double X, double Y, EvaluatedHandleBinding First, EvaluatedHandleBinding Second);

/// <summary>
/// The adjust value one coordinate of an <see cref="EvaluatedHandle"/> is bound to, and the limits of that value (<c>gdRefX</c> with
/// <c>minX</c> and <c>maxX</c>, and the like).
/// </summary>
/// <remarks>The guide that an <c>a:ahXY</c> or <c>a:ahPolar</c> handle changes, with its range (ECMA-376 Part 1, section 20.1.9).</remarks>
/// <param name="Guide">The name of the adjust value, for example <c>adj1</c>, or <see langword="null"/> when the coordinate is not bound.</param>
/// <param name="Minimum">
/// The lower limit, evaluated for the shape size (EMU, or 60,000ths of a degree for an angle), or <see langword="null"/> when the
/// handle states none.
/// </param>
/// <param name="Maximum">The upper limit, evaluated for the shape size, or <see langword="null"/> when the handle states none.</param>
public readonly record struct EvaluatedHandleBinding(string? Guide, double? Minimum, double? Maximum);

/// <summary>The kind of an <see cref="EvaluatedHandle"/>.</summary>
/// <remarks>Whether a handle is an <c>a:ahXY</c> or an <c>a:ahPolar</c> (ECMA-376 Part 1, section 20.1.9).</remarks>
public enum HandleKind
{
    /// <summary>A handle that moves along x and y (<c>a:ahXY</c>).</summary>
    XY,

    /// <summary>A handle that moves by radius and angle (<c>a:ahPolar</c>).</summary>
    Polar,
}
