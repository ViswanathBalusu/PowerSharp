// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>Makes the frame of a new chart from a specification (FR-CHM-400); the frame is on no slide yet.</summary>
internal static class ChartSpecFactory
{
    public static ChartFrame Create(ChartSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ChartSpecData data = spec.Data ?? throw new ArgumentException("A new chart needs data.", nameof(spec));
        if (data.Series is not { Count: > 0 } series)
        {
            throw new ArgumentException("There is no series.", nameof(spec));
        }

        // A combination chart is made with the type of its first series; the writer gives the others theirs.
        ChartType type = spec.Type is ChartType.Combination or ChartType.Unknown ? series[0].Type ?? ChartType.ClusteredColumn : spec.Type;
        ChartTypeTraits traits = ChartTypes.GetTraits(type);
        List<NewChartSeries> made = new(series.Count);
        for (int i = 0; i < series.Count; i++)
        {
            ChartSpecSeries item = series[i];
            IReadOnlyList<double?> values = item.Values ?? item.Sizes ?? throw new ArgumentException("Every series needs values or sizes.", nameof(spec));
            made.Add(new NewChartSeries(item.Name ?? string.Create(CultureInfo.InvariantCulture, $"Series {i + 1}"), values, traits.UsesBubbleSizes ? item.BubbleSizes : null));
        }

        var content = new NewChartData(made);
        if (traits.UsesXValues)
        {
            IReadOnlyList<double?> x = series[0].XValues ?? throw new ArgumentException("A chart of the type " + type + " needs X values.", nameof(spec));
            content = content with { XValues = [.. x.Select(static value => value ?? 0)] };
        }
        else if (data.Levels is { Count: > 0 } levels)
        {
            content = content with { Levels = levels };
        }
        else if (data.Categories is { } categories)
        {
            content = content with { Levels = [categories] };
        }

        ChartFrame frame = ChartFactory.Create(type, content);
        ChartSpecWriter.Write(spec, frame.Chart);
        return frame;
    }
}
