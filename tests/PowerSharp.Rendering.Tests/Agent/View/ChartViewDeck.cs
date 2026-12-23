// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Charts;

namespace PowerSharp.Rendering.Tests.Agent.View;

/// <summary>Gets the chart object of the first slide out of the JSON of a view.</summary>
internal static class ChartViewDeck
{
    internal static JsonElement Describe(ChartTestDeck deck, DetailLevel detail)
    {
        using var measurement = new LayoutMeasurement(null, deck.Fonts);
        return Parse(deck.Presentation.Describe(new DescribeOptions(detail) { Layout = new RenderingLayoutProvider(measurement) }));
    }

    internal static JsonElement Parse(DeckView view)
    {
        return Find(JsonElement.Parse(view.ToJson())) ?? throw new AssertFailedException("No chart in " + view.ToJson());
    }

    // The chart object is the only one with the member "dataSource".
    private static JsonElement? Find(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("dataSource", out _))
            {
                return element;
            }

            return element.EnumerateObject().Select(static member => Find(member.Value)).FirstOrDefault(static found => found is not null);
        }

        return element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().Select(Find).FirstOrDefault(static found => found is not null) : null;
    }
}
