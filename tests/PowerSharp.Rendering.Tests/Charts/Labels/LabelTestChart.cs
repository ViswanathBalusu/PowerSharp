// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>Labels of the charts of <see cref="FamilyTestChart"/>. A label with n characters has a box of 5 · n + 6 by 15 points.</summary>
internal static class LabelTestChart
{
    public static ChartFamilyContext NewContext(ChartTestDeck deck, ChartGroup group)
    {
        ChartRenderInput input = ChartRenderInputBuilder.Build(group.Chart);
        return new ChartFamilyContext(input, input.Groups[0], deck.LayOut(group.Chart, input), ChartRenderParameters.Default, deck.NewMeasurer(group.Chart));
    }

    public static PlacedDataLabels Place(ChartTestDeck deck, ChartGroup group)
    {
        ChartFamilyContext context = NewContext(deck, group);
        return PlacedDataLabels.Create(context, context.Group.Renderer!.Locate(context)!);
    }

    /// <summary>Gets the texts of the first series.</summary>
    public static string[] Texts(ChartGroup group)
    {
        return [.. ChartRenderInputBuilder.Build(group.Chart).Groups[0].Series[0].Labels?.Labels.Select(static label => label.Text.Text) ?? []];
    }

    public static DataLabelSettings ShowValues(ChartSeries series, DataLabelPosition? position = null)
    {
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowValue = true;
        labels.LoadPosition(position);
        return labels;
    }

    /// <summary>Writes the text, the left and the top of each box.</summary>
    public static string List(PlacedDataLabels labels)
    {
        return string.Join('|', labels.Labels.Select(static label => string.Create(CultureInfo.InvariantCulture, $"{label.Text.Text.Input.Text}@{Round(label.Text.Bounds.X)},{Round(label.Text.Bounds.Y)}")));
    }

    private static double Round(double value)
    {
        return Math.Round(value, 1) + 0.0;
    }
}
