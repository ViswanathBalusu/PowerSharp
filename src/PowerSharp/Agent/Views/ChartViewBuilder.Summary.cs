// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary><c>chart.summary</c> of the detail level Full (FR-CHM-393, FR-CHM-424).</summary>
internal sealed partial class ChartViewBuilder
{
    private static void AddSummary(Members members, Chart chart, bool withTable)
    {
        ChartSummary summary = chart.CreateSummary();
        Members item = [new("type", DeckViewValue.FromText(summary.TypePhrase)), new("altText", DeckViewValue.FromText(summary.AltText))];
        List<DeckViewValue> series = [];
        foreach (SeriesSummary entry in summary.Series)
        {
            Members figures = [new("name", DeckViewValue.FromText(entry.Name))];
            Add(figures, "count", entry.Count);
            Add(figures, "min", entry.Minimum);
            Add(figures, "max", entry.Maximum);
            Add(figures, "sum", entry.Sum);
            figures.Add(new("trend", Token(entry.Trend)));
            series.Add(Object(figures));
        }

        AddList(item, "series", series);
        if (summary.Truncated)
        {
            Add(item, "truncated", true);
        }

        if (withTable)
        {
            item.Add(new("header", Texts(summary.Table.Header)));
            item.Add(new("rows", DeckViewValue.FromArray([.. summary.Table.Rows.Select(Texts)])));
        }

        members.Add(new("summary", Object(item)));
    }

    private static DeckViewValue Texts(IReadOnlyList<string> texts)
    {
        return DeckViewValue.FromArray([.. texts.Select(static text => DeckViewValue.FromText(text))]);
    }
}
