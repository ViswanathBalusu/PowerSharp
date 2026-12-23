// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Charts;

/// <summary>What <see cref="ChartReadability.Evaluate"/> asks of a chart. The defaults are the thresholds of the lint rules PSL1705 to PSL1707.</summary>
public sealed record ChartReadabilityOptions
{
    /// <summary>Gets the options that change nothing.</summary>
    public static ChartReadabilityOptions Default { get; } = new();

    /// <summary>Gets the smallest font size on the slide, in points, that is not too small.</summary>
    public double MinTextSize { get; init; } = 9;

    /// <summary>Gets the contrast ratio that text needs (WCAG 2.2, 1.4.3).</summary>
    public double MinTextContrast { get; init; } = 4.5;

    /// <summary>Gets the contrast ratio that large text needs: 18 points, or 14 points and bold.</summary>
    public double MinLargeTextContrast { get; init; } = 3;

    /// <summary>Gets the smallest difference (CIEDE2000) between the colors of two series.</summary>
    public double MinColorDifference { get; init; } = 10;

    /// <summary>Gets the smallest difference between the colors of two series as people with protanopia or deuteranopia see them.</summary>
    public double MinSimulatedColorDifference { get; init; } = 6;
}
