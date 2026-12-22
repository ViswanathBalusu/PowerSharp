// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The texts that PowerPoint, not the file, gives to a chart (FR-CHR-013, FR-CHR-072). The defaults are English; give translations to draw them in another
/// language.
/// </summary>
public sealed record ChartStrings
{
    /// <summary>Gets the English texts.</summary>
    public static ChartStrings Default { get; } = new();

    /// <summary>Gets the automatic title of a chart with several series.</summary>
    public string ChartTitle { get; init; } = "Chart Title";

    /// <summary>Gets the title of an axis whose title has no text.</summary>
    public string AxisTitle { get; init; } = "Axis Title";

    /// <summary>Gets the name of the slice that stands for the second plot of a pie of pie.</summary>
    public string OtherSlice { get; init; } = "Other";

    /// <summary>Gets the name of the rising columns of a waterfall chart.</summary>
    public string Increase { get; init; } = "Increase";

    /// <summary>Gets the name of the falling columns of a waterfall chart.</summary>
    public string Decrease { get; init; } = "Decrease";

    /// <summary>Gets the name of the total columns of a waterfall chart.</summary>
    public string Total { get; init; } = "Total";

    /// <summary>Gets the name of the line of a Pareto chart.</summary>
    public string ParetoLine { get; init; } = "Pareto";

    /// <summary>Gets the text of a legend entry: that of the model, or the translation of an automatic one.</summary>
    internal string GetText(LegendItem item)
    {
        return item.Source switch
        {
            LegendItemSource.WaterfallIncrease => Increase,
            LegendItemSource.WaterfallDecrease => Decrease,
            LegendItemSource.WaterfallTotal => Total,
            _ => item.Text,
        };
    }
}
