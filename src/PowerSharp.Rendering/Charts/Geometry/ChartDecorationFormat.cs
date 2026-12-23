// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>The automatic formats of the lines and bars between the points, as measured in PowerPoint with the Office theme and style 2.</summary>
internal static class ChartDecorationFormat
{
    private static readonly Fill s_text = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Text1));

    /// <summary>Gets a line of half a point in the color of text.</summary>
    internal static LineProperties Hairline { get; } = new(Length.FromPoints(0.5), fill: s_text);

    /// <summary>Gets the line around an inverted bar that has none.</summary>
    internal static LineProperties InvertedOutline { get; } = new(Length.FromPoints(0.75), fill: s_text);

    /// <summary>Gets the format of series lines, drop lines and high-low lines.</summary>
    internal static ChartElementStyle Lines { get; } = new(null, Hairline);

    /// <summary>Gets the format of the bars of categories that end higher than they begin.</summary>
    internal static ChartElementStyle UpBars { get; } = new(Shade(0.976), Hairline);

    /// <summary>Gets the format of the other bars.</summary>
    internal static ChartElementStyle DownBars { get; } = new(Shade(0.247), Hairline);

    private static SolidFill Shade(double light)
    {
        return Fill.Solid(ColorSpec.FromScheme(SchemeColor.Text1)
            .AddTransform(ColorTransform.LuminanceModulation(Ratio.FromFraction(1 - light)))
            .AddTransform(ColorTransform.LuminanceOffset(Ratio.FromFraction(light))));
    }
}
