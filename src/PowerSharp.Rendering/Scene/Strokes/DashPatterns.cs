// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Scene;

/// <summary>Dash arrays in points (FR-SCN-100, SR-SCN-014, spec 24 section 6.5.1).</summary>
internal static class DashPatterns
{
    /// <summary>The shortest entry as a share of the width: a dash of no length still has its round caps, and a stroke style accepts no zero.</summary>
    private const float Shortest = 1f / 1024;

    /// <summary>Gets the dash array of a line.</summary>
    /// <param name="dash">The dash; an unknown preset is solid.</param>
    /// <param name="width">The width of the line in points. A hairline is never dashed, as in PowerPoint.</param>
    /// <param name="cap">
    /// The cap. Round caps lie inside the dashes, which are a width shorter. Square caps are drawn at the ends of the line only, as PowerPoint
    /// does, and leave the dashes alone.
    /// </param>
    /// <returns>Alternating dashes and gaps, or an empty array for a solid line.</returns>
    internal static float[] Get(LineDash dash, float width, LineCap cap)
    {
        if (width <= 0)
        {
            return [];
        }

        float[] pattern = dash switch
        {
            PresetDash preset => [.. Preset(preset.Value)],
            CustomDash custom => Custom(custom),
            _ => [],
        };
        float capLength = cap == LineCap.Round ? 1 : 0;
        for (int i = 0; i < pattern.Length; i++)
        {
            float length = i % 2 == 0 ? pattern[i] - capLength : pattern[i] + capLength;
            pattern[i] = Math.Max(length, Shortest) * width;
        }

        return pattern;
    }

    private static ReadOnlySpan<float> Preset(PresetLineDash dash)
    {
        return dash switch
        {
            PresetLineDash.Dot => [1, 3],
            PresetLineDash.Dash => [4, 3],
            PresetLineDash.LargeDash => [8, 3],
            PresetLineDash.DashDot => [4, 3, 1, 3],
            PresetLineDash.LargeDashDot => [8, 3, 1, 3],
            PresetLineDash.LargeDashDotDot => [8, 3, 1, 3, 1, 3],
            PresetLineDash.SystemDash => [3, 1],
            PresetLineDash.SystemDot => [1, 1],
            PresetLineDash.SystemDashDot => [3, 1, 1, 1],
            PresetLineDash.SystemDashDotDot => [3, 1, 1, 1, 1, 1],
            _ => [],
        };
    }

    private static float[] Custom(CustomDash dash)
    {
        // The pairs beyond the limit are preserved, not rendered (spec 10 section 8).
        int count = Math.Min(dash.Stops.Count, ResourceLimits.Server.MaxCustomDashStops);
        float[] pattern = new float[count * 2];
        for (int i = 0; i < count; i++)
        {
            pattern[2 * i] = (float)dash.Stops[i].Dash.ToFraction();
            pattern[(2 * i) + 1] = (float)dash.Stops[i].Space.ToFraction();
        }

        return pattern;
    }
}
