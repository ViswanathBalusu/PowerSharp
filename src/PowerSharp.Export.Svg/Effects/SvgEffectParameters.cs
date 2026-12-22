// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg.Effects;

/// <summary>
/// The numbers of the SVG filters, calibrated against the raster backend (spec 29 section 6.5, RR-SVG-003, T29.06.03). A blur of radius ρ has σ = ρ / 2; a glow grows the shape by 0.46 of its
/// radius and blurs it with a sixth; a soft edge shrinks it by 0.885 of its radius and blurs it with a third.
/// </summary>
internal static class SvgEffectParameters
{
    /// <summary>The standard deviation of a blur, an inner shadow and an outer shadow, as a fraction of the blur radius.</summary>
    public const double BlurDeviation = 0.5;

    /// <summary>The dilation of a glow, as a fraction of its radius.</summary>
    public const double GlowDilation = 0.46;

    /// <summary>The standard deviation of a glow, as a fraction of its radius.</summary>
    public const double GlowDeviation = 1d / 6d;

    /// <summary>The erosion of a soft edge, as a fraction of its radius.</summary>
    public const double SoftEdgeErosion = 0.885;

    /// <summary>The standard deviation of a soft edge, as a fraction of its radius.</summary>
    public const double SoftEdgeDeviation = 1d / 3d;

    /// <summary>The radius in points of the smallest glow that is a filter; a smaller one is a raster island (RR-SVG-003).</summary>
    public const float SmallestFilteredGlow = 9f;

    // The half sides of the rectangles whose union stands for a disc of radius 1: they touch it on the axes and at the corners of a regular polygon.
    private static readonly (double X, double Y)[] s_disc = [(1d, 0.199), (0.847, 0.566), (0.566, 0.847), (0.199, 1d)];

    /// <summary>Gets the half sides of the rectangles that <c>feMorphology</c> grows and shrinks with, for a disc of radius 1.</summary>
    public static ReadOnlySpan<(double X, double Y)> Disc => s_disc;
}
