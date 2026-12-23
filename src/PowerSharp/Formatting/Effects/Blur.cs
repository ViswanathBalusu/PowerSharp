// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The blur effect of a shape (<c>a:blur</c>, FR-FMT-127, SR-FMT-062). The image-effect twin inside <c>a:blip</c> is a separate
/// record.
/// </summary>
/// <param name="Radius">The blur radius (<c>rad</c>, <c>ST_PositiveCoordinate</c>, default 0).</param>
/// <param name="Grow">Whether the bounds grow by the radius so that the blur is not clipped (<c>grow</c>, default <see langword="true"/>).</param>
/// <remarks>Maps to <c>a:blur</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record Blur(Length Radius, bool Grow = true)
{
    /// <summary>Gets the blur with every attribute at its schema default: radius 0 and growing bounds.</summary>
    /// <remarks>Part of the mapping of <c>a:blur</c> (ECMA-376 Part 1).</remarks>
    public static Blur Default { get; } = new(Length.Zero);
}
