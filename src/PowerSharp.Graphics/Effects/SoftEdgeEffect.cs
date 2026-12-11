// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

#pragma warning disable PSR003 // Lengths are float points of the display list (spec 03 section 4.5, IR-DLS-008), not Length values.
namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A feathered edge (spec 03 section 4.5, FR-DLS-043): the content's alpha eroded by the radius and feathered, so that the
/// content fades out toward its outline.
/// </summary>
public sealed record SoftEdgeEffect : Effect
{
    /// <summary>Creates a soft edge and validates the radius.</summary>
    /// <param name="radius">The radius in page points by which the edge is eroded and feathered; not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="radius"/> is negative, NaN or infinite.</exception>
    public SoftEdgeEffect(float radius)
    {
        EffectChecks.RequireNonNegative(radius, nameof(radius));
        Radius = radius;
    }

    /// <summary>Gets the radius in page points.</summary>
    public float Radius { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.SoftEdge;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>SoftEdgeEffect radius 5</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"SoftEdgeEffect radius {Radius}");
    }
}
