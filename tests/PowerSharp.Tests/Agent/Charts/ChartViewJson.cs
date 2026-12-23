// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>The <c>chart</c> member of the DeckView of a deck.</summary>
internal static class ChartViewJson
{
    public static Chart Sample()
    {
        Chart chart = DataCharts.Small();
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Bottom);
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.MajorUnit = 2;
        _ = chart.Series[0].AddTrendline(TrendlineType.Linear);
        return chart;
    }

    public static string Deck(Chart chart, DetailLevel level)
    {
        return chart.Presentation!.Describe(new DescribeOptions(level)).ToJson();
    }

    public static JsonElement Of(Chart chart, DetailLevel level)
    {
        using var document = JsonDocument.Parse(Deck(chart, level));
        return Find(document.RootElement)!.Value.Clone();
    }

    private static JsonElement? Find(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty member in element.EnumerateObject())
            {
                if (member.Name == "chart" && member.Value.ValueKind == JsonValueKind.Object)
                {
                    return member.Value;
                }

                if (Find(member.Value) is { } found)
                {
                    return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (Find(item) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }
}
