// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

// The shading of a gradient fill (spec 10 section 3.3, FR-FMT-022, FR-FMT-023): a linear shading along an angle (a:lin) or a
// path shading from a focus rectangle outward (a:path). A gradient without a shading child has a null shading, which resolves
// to linear shading at 0 degrees unscaled (FR-FMT-027).

/// <summary>
/// How the stops of a <see cref="GradientFill"/> are laid out (<c>a:lin</c> or <c>a:path</c>): <see cref="LinearShading"/> or
/// <see cref="PathShading"/>. The hierarchy is closed and the records are immutable with value equality.
/// </summary>
/// <remarks>Maps to <c>a:lin</c> and <c>a:path</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record GradientShading
{
    private protected GradientShading()
    {
    }
}

/// <summary>
/// Linear shading (<c>a:lin</c>, FR-FMT-022): the stops run along an angle measured clockwise from the positive x-axis in the
/// y-down slide space. The angle is kept as declared, from 0 up to 21,599,999 (<c>ST_PositiveFixedAngle</c>); the
/// <c>scaled</c> flag is <see langword="null"/> when the file does not declare it, which resolves to <see langword="false"/>
/// (FR-FMT-026).
/// </summary>
/// <remarks>Maps to <c>a:lin</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record LinearShading : GradientShading
{
    private readonly Angle _angle;

    /// <summary>Initializes a linear shading.</summary>
    /// <param name="angle">The direction of the stop axis, from 0 up to 21,599,999 units of 1/60,000 degree.</param>
    /// <param name="scaled">Whether the angle scales with the aspect ratio of the fill box, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="angle"/> is negative or a full turn or more.</exception>
    /// <remarks>Part of the mapping of <c>a:lin</c> (ECMA-376 Part 1).</remarks>
    public LinearShading(Angle angle, bool? scaled)
    {
        ValidateAngle(angle, nameof(angle));
        _angle = angle;
        Scaled = scaled;
    }

    /// <summary>Gets the direction of the stop axis, from 0 up to 21,599,999 units.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is negative or a full turn or more.</exception>
    /// <remarks>Part of the mapping of <c>a:lin</c> (ECMA-376 Part 1).</remarks>
    public Angle Angle
    {
        get => _angle;
        init
        {
            ValidateAngle(value, nameof(value));
            _angle = value;
        }
    }

    /// <summary>Gets whether the angle scales with the aspect ratio of the fill box, or <see langword="null"/> when the file does not declare it.</summary>
    /// <remarks>Part of the mapping of <c>a:lin</c> (ECMA-376 Part 1).</remarks>
    public bool? Scaled { get; init; }

    /// <summary>Deconstructs the shading into its members.</summary>
    /// <param name="angle">The direction of the stop axis.</param>
    /// <param name="scaled">The declared <c>scaled</c> flag.</param>
    /// <remarks>Part of the mapping of <c>a:lin</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out Angle angle, out bool? scaled)
    {
        angle = _angle;
        scaled = Scaled;
    }

    private static void ValidateAngle(Angle angle, string paramName)
    {
        if (angle.Units < 0 || angle.Units >= Angle.FullCircleUnits)
        {
            throw new ArgumentOutOfRangeException(paramName, angle, "A linear gradient angle is from 0 up to 21,599,999 units of 1/60,000 degree.");
        }
    }
}

/// <summary>
/// Path shading (<c>a:path</c>, FR-FMT-023): the first stop lies at the focus rectangle and the last at the far boundary of
/// the tile rectangle, in the shape of <see cref="Kind"/>.
/// </summary>
/// <param name="Kind">The path shape: <see cref="PathShadeKind.Circle"/>, <see cref="PathShadeKind.Rectangle"/> or <see cref="PathShadeKind.Shape"/>; <see cref="PathShadeKind.Unknown"/> for a token that is not in the schema.</param>
/// <param name="FocusRect">The focus rectangle (<c>a:fillToRect</c>) as insets of the tile rectangle, or <see langword="null"/> when the file declares none.</param>
/// <remarks>Maps to <c>a:path</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record PathShading(PathShadeKind Kind, RelativeRect? FocusRect) : GradientShading;

/// <summary>The path shape of a <see cref="PathShading"/> (<c>ST_PathShadeType</c>).</summary>
/// <remarks>Maps to ST_PathShadeType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PathShadeKind
{
    /// <summary>The stops follow circles around the focus (<c>circle</c>).</summary>
    /// <remarks>A value of ST_PathShadeType (ECMA-376 Part 1).</remarks>
    Circle,

    /// <summary>The stops follow rectangles around the focus (<c>rect</c>).</summary>
    /// <remarks>A value of ST_PathShadeType (ECMA-376 Part 1).</remarks>
    Rectangle,

    /// <summary>The stops follow the outline of the shape (<c>shape</c>).</summary>
    /// <remarks>A value of ST_PathShadeType (ECMA-376 Part 1).</remarks>
    Shape,

    /// <summary>A token that is not an <c>ST_PathShadeType</c> value.</summary>
    /// <remarks>A value of ST_PathShadeType (ECMA-376 Part 1).</remarks>
    Unknown,
}
