// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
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

    /// <summary>Gets what stands in the place of a region map that cannot be drawn.</summary>
    public string MapUnavailable { get; init; } = "The map data of this chart is not available.";

    /// <summary>Gets the last row of a table of the data that leaves values out; <c>{count}</c> stands for their number.</summary>
    public string MoreValues { get; init; } = "{count} more values";

    /// <summary>Gets the names of the display units of value axes.</summary>
    public ChartDisplayUnitStrings DisplayUnits { get; init; } = ChartDisplayUnitStrings.Default;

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

/// <summary>The names of the display units of value axes (FR-CHR-063), as PowerPoint writes them in English.</summary>
public sealed record ChartDisplayUnitStrings
{
    /// <summary>Gets the English names.</summary>
    public static ChartDisplayUnitStrings Default { get; } = new();

    /// <summary>Gets the name of the unit of 100.</summary>
    public string Hundreds { get; init; } = "Hundreds";

    /// <summary>Gets the name of the unit of 1,000.</summary>
    public string Thousands { get; init; } = "Thousands";

    /// <summary>Gets the name of the unit of 10,000.</summary>
    public string TenThousands { get; init; } = "x 10000";

    /// <summary>Gets the name of the unit of 100,000.</summary>
    public string HundredThousands { get; init; } = "x 100000";

    /// <summary>Gets the name of the unit of 1,000,000.</summary>
    public string Millions { get; init; } = "Millions";

    /// <summary>Gets the name of the unit of 10,000,000.</summary>
    public string TenMillions { get; init; } = "x 10000000";

    /// <summary>Gets the name of the unit of 100,000,000.</summary>
    public string HundredMillions { get; init; } = "x 100000000";

    /// <summary>Gets the name of the unit of 1,000,000,000.</summary>
    public string Billions { get; init; } = "Billions";

    /// <summary>Gets the name of the unit of 1,000,000,000,000.</summary>
    public string Trillions { get; init; } = "Trillions";

    /// <summary>Gets the name of the unit of a hundredth.</summary>
    public string Percentage { get; init; } = "%";

    /// <summary>Gets the name of a built-in unit, or the factor of a unit of its own.</summary>
    internal string GetName(BuiltInDisplayUnit? unit, double? custom)
    {
        return unit switch
        {
            BuiltInDisplayUnit.Hundreds => Hundreds,
            BuiltInDisplayUnit.Thousands => Thousands,
            BuiltInDisplayUnit.TenThousands => TenThousands,
            BuiltInDisplayUnit.HundredThousands => HundredThousands,
            BuiltInDisplayUnit.Millions => Millions,
            BuiltInDisplayUnit.TenMillions => TenMillions,
            BuiltInDisplayUnit.HundredMillions => HundredMillions,
            BuiltInDisplayUnit.Billions => Billions,
            BuiltInDisplayUnit.Trillions => Trillions,
            BuiltInDisplayUnit.Percentage => Percentage,
            _ => string.Create(CultureInfo.InvariantCulture, $"x {custom ?? 1}"),
        };
    }
}
