// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;
using GradientStop = PowerSharp.Graphics.Paints.GradientStop;

namespace PowerSharp.Rendering.Scene;

/// <summary>Resolves the stops of gradients (FR-SCN-094, spec 10 section 6.7).</summary>
internal static class GradientStopMapper
{
    /// <summary>Gets the stops of a gradient sorted by position, with the intermediate stops of its ramp; stops at one position keep their order and make a hard edge.</summary>
    /// <param name="fill">The gradient.</param>
    /// <param name="theme">The effective theme of the page that is drawn, with the placeholder color when the fill comes from a style.</param>
    /// <param name="mode">The mode of the path that is filled.</param>
    /// <param name="ramp">How the colors run between the stops; intermediate stops are inserted to draw it.</param>
    /// <returns>
    /// The stops, or <see langword="null"/> when the gradient has none and draws nothing. A single stop
    /// (<see cref="GradientStops.IsSolid"/>) is a solid fill.
    /// </returns>
    internal static GradientStops? Map(GradientFill fill, EffectiveTheme theme, PathFillMode mode = PathFillMode.Normal, GradientRamp ramp = GradientRamps.Default)
    {
        IReadOnlyList<Formatting.GradientStop> declared = fill.Stops;
        if (declared.Count == 0)
        {
            return null;
        }

        // The stops beyond the limit are preserved, not rendered (spec 10 section 8); the reader reports them.
        var stops = new GradientStop[Math.Min(declared.Count, ResourceLimits.Server.MaxGradientStops)];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new GradientStop((float)declared[i].Position.ToFraction(), PathFillModeColors.Apply(theme.Resolve(declared[i].Color), mode));
        }

        return GradientRamps.Expand(GradientStops.Create(stops), ramp);
    }
}
