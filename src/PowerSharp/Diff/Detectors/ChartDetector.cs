// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;

namespace PowerSharp.Diffing;

/// <summary>Compares the type, title, legend and series (names, categories, values) of two matched charts. Series are paired by their place.</summary>
internal sealed class ChartDetector : IChangeDetector<ChartFrame>
{
    public void Detect(ChartFrame before, ChartFrame after, DiffOptions options, ICollection<DiffChange> changes)
    {
        Chart was = before.Chart;
        Chart now = after.Chart;
        var sink = new ChangeSink(changes, DiffElementKind.Chart, ElementRef.Of(before), ElementRef.Of(after));
        sink.Text("chartType", was.Type.ToString(), now.Type.ToString());
        sink.Content("title", was.GetEffectiveTitle(), now.GetEffectiveTitle(), options);
        sink.Text("legend", was.Legend?.Position.ToString(), now.Legend?.Position.ToString());

        IReadOnlyList<ChartSeries> old = was.Series;
        IReadOnlyList<ChartSeries> young = now.Series;
        sink.Number("seriesCount", old.Count, young.Count);
        if (old.Count > 0 && young.Count > 0)
        {
            sink.Json("categories", ValuesOf(old[0].Categories), ValuesOf(young[0].Categories));
        }

        for (int i = 0; i < Math.Min(old.Count, young.Count); i++)
        {
            string series = string.Create(CultureInfo.InvariantCulture, $"series[{i}]");
            sink.Content(series + ".name", old[i].GetEffectiveName(), young[i].GetEffectiveName(), options);
            sink.Json(series + ".values", ValuesOf(old[i].Values), ValuesOf(young[i].Values));
            if (old[i].BubbleSizes is not null || young[i].BubbleSizes is not null)
            {
                sink.Json(series + ".bubbleSizes", ValuesOf(old[i].BubbleSizes), ValuesOf(young[i].BubbleSizes));
            }
        }
    }

    private static JsonElement ValuesOf(ChartValues? values)
    {
        return ChangeSink.Write(json =>
        {
            json.WriteStartArray();
            for (int i = 0; i < (values?.PointCount ?? 0); i++)
            {
                ChartValue value = values![i];
                if (value.Kind == ChartValueKind.Number && double.IsFinite(value.Number))
                {
                    json.WriteNumberValue(value.Number);
                }
                else if (value == ChartValue.Blank)
                {
                    json.WriteNullValue();
                }
                else
                {
                    json.WriteStringValue(value.ToString());
                }
            }

            json.WriteEndArray();
        });
    }
}
