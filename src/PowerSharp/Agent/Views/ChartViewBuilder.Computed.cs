// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What only a layout engine knows of a chart: <c>layoutAvailable</c> and <c>layout</c> (FR-CHR-170, FR-CHR-172).</summary>
internal sealed partial class ChartViewBuilder
{
    private static DeckViewValue WithComputedLayout(DeckViewValue chart, ChartFrame frame, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Layout)
        {
            return chart;
        }

        DeckViewObject? layout = builder.Options.Layout?.DescribeChart(frame, builder.Detail, CancellationToken.None);
        var available = DeckViewValue.FromBoolean(layout is not null);
        return DeckViewValue.FromObject(layout is null
            ? new DeckViewObject([.. chart.AsObject().Members, new("layoutAvailable", available)])
            : new DeckViewObject([.. chart.AsObject().Members, new("layoutAvailable", available), new("layout", DeckViewValue.FromObject(layout))]));
    }
}

