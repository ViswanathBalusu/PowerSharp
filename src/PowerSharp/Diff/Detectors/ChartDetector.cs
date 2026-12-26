// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Diffing;

/// <summary>
/// Compares the type, title, legend, axes, categories and series of two matched charts (T40.40.01). The refs of a change are those of the frame; its property path starts with the
/// chart steps of a ref (spec 16 section 12.2), such as <c>chart/series:1/point:4</c> for the value of a point or <c>chart/axis:value/title</c>.
/// </summary>
/// <remarks>
/// Series are paired by their name, then by their values, then by their place, so a series that was inserted does not make those behind it differ. The numbers in a path are places
/// in the after chart; only a series that was removed has its place in the before chart.
/// </remarks>
internal sealed class ChartDetector : IChangeDetector<ChartFrame>
{
    // When more points differ, or their number does, the values of the series are one change.
    internal const int MaxPointChanges = 16;

    private static readonly (AxisRole Role, string Step)[] s_axes =
    [
        (AxisRole.PrimaryCategory, "chart/axis:category"),
        (AxisRole.PrimaryValue, "chart/axis:value"),
        (AxisRole.SecondaryCategory, "chart/axis:secondaryCategory"),
        (AxisRole.SecondaryValue, "chart/axis:secondaryValue"),
        (AxisRole.Series, "chart/axis:series"),
    ];

    public void Detect(ChartFrame before, ChartFrame after, DiffOptions options, ICollection<DiffChange> changes)
    {
        Chart was = before.Chart;
        Chart now = after.Chart;
        var sink = new ChangeSink(changes, DiffElementKind.Chart, ElementRef.Of(before), ElementRef.Of(after));
        sink.Text("chart/type", was.Type.ToString(), now.Type.ToString());
        sink.Text("chart/family", was.Traits.Family.ToString(), now.Traits.Family.ToString());
        sink.Content("chart/title", was.GetEffectiveTitle(), now.GetEffectiveTitle(), options);
        sink.Text("chart/legend", was.Legend?.Position.ToString(), now.Legend?.Position.ToString());
        foreach ((AxisRole role, string step) in s_axes)
        {
            CompareAxes(was.PlotArea.GetAxis(role), now.PlotArea.GetAxis(role), step, was.Type == now.Type, options, sink);
        }

        IReadOnlyList<ChartSeries> old = was.Series;
        IReadOnlyList<ChartSeries> young = now.Series;
        if (old.Count > 0 && young.Count > 0 && !IsXy(old[0]) && !IsXy(young[0]) && !AreEqual(old[0].Categories, young[0].Categories))
        {
            sink.Json("chart/categories", ValuesOf(old[0].Categories), ValuesOf(young[0].Categories));
        }

        int[] partners = Pair(old, young, options);
        for (int i = 0; i < young.Count; i++)
        {
            string path = Step("chart/series:", i);
            if (partners[i] < 0)
            {
                sink.Json(path, ChangeSink.Quote(null), Describe(young[i]));
                continue;
            }

            CompareSeries(old[partners[i]], young[i], path, (was.Type, now.Type), options, sink);
        }

        for (int i = 0; i < old.Count; i++)
        {
            if (!partners.Contains(i))
            {
                sink.Json(Step("chart/series:", i), Describe(old[i]), ChangeSink.Quote(null));
            }
        }

        if (options.IncludeFormatting)
        {
            CompareFormatting(was, now, partners, sink);
        }
    }

    private static void CompareAxes(ChartAxis? was, ChartAxis? now, string path, bool hasSameType, DiffOptions options, ChangeSink sink)
    {
        bool isOld = was is { IsDeleted: false };
        bool isYoung = now is { IsDeleted: false };
        sink.Flag(path + "/visible", isOld, isYoung);
        if (!isOld || !isYoung)
        {
            return;
        }

        sink.Content(path + "/title", was!.Title?.GetEffectiveText(), now!.Title?.GetEffectiveText(), options);
        Real(sink, path + "/min", was.Scaling.Minimum, now.Scaling.Minimum);
        Real(sink, path + "/max", was.Scaling.Maximum, now.Scaling.Maximum);
        Real(sink, path + "/logBase", was.Scaling.LogBase, now.Scaling.LogBase);
        sink.Flag(path + "/reversed", was.Scaling.Orientation == AxisOrientation.MaxMin, now.Scaling.Orientation == AxisOrientation.MaxMin);
        Real(sink, path + "/majorUnit", was.MajorUnit, now.MajorUnit);
        Real(sink, path + "/minorUnit", was.MinorUnit, now.MinorUnit);
        sink.Text(path + "/displayUnits", Describe(was.DisplayUnits), Describe(now.DisplayUnits));
        sink.Text(path + "/crosses", Crosses(was), Crosses(now));
        if (!options.IncludeFormatting)
        {
            return;
        }

        if (hasSameType)
        {
            // Another type moves the axes to other sides.
            sink.Text(path + "/position", was.Position.ToString(), now.Position.ToString());
        }

        sink.Text(path + "/numberFormat", was.NumberFormat?.FormatCode, now.NumberFormat?.FormatCode);
        sink.Text(path + "/tickLabelPosition", was.TickLabelPosition.ToString(), now.TickLabelPosition.ToString());
        sink.Text(path + "/majorTickMark", was.MajorTickMark.ToString(), now.MajorTickMark.ToString());
        sink.Text(path + "/minorTickMark", was.MinorTickMark.ToString(), now.MinorTickMark.ToString());
        sink.Flag(path + "/majorGridlines", was.MajorGridlines is not null, now.MajorGridlines is not null);
        sink.Flag(path + "/minorGridlines", was.MinorGridlines is not null, now.MinorGridlines is not null);
        CompareFormats(was.Format, now.Format, path, sink);
        CompareText(was.TextFormat, now.TextFormat, path, sink);
        CompareFormats(was.MajorGridlines?.Format, now.MajorGridlines?.Format, path + "/majorGridlines", sink);
        CompareFormats(was.MinorGridlines?.Format, now.MinorGridlines?.Format, path + "/minorGridlines", sink);
        CompareTitles(was.Title, now.Title, path + "/title", sink);
    }

    private static void CompareSeries(ChartSeries was, ChartSeries now, string path, (ChartType Before, ChartType After) chart, DiffOptions options, ChangeSink sink)
    {
        sink.Content(path + "/name", was.GetEffectiveName(), now.GetEffectiveName(), options);

        // A chart that changed its type gave its series another one, which its own entry says.
        if ((was.Type, now.Type) != chart)
        {
            sink.Text(path + "/type", was.Type.ToString(), now.Type.ToString());
        }

        sink.Text(path + "/axisGroup", was.Group.AxisGroup.ToString(), now.Group.AxisGroup.ToString());
        ComparePoints(was.Values, now.Values, path, "values", string.Empty, sink);
        if (IsXy(was) && IsXy(now))
        {
            ComparePoints(was.XValues, now.XValues, path, "xValues", "/x", sink);
        }

        ComparePoints(was.BubbleSizes, now.BubbleSizes, path, "bubbleSizes", "/bubbleSize", sink);
        ComparePoints(was.Sizes, now.Sizes, path, "sizes", "/size", sink);
        ComparePoints(was.ColorValues, now.ColorValues, path, "colorValues", "/colorValue", sink);
    }

    // The value of a point is at the step of the point; other dimensions have a name behind it.
    private static void ComparePoints(ChartValues? was, ChartValues? now, string series, string all, string property, ChangeSink sink)
    {
        int count = now?.PointCount ?? 0;
        if ((was?.PointCount ?? 0) != count)
        {
            sink.Json(series + "/" + all, ValuesOf(was), ValuesOf(now));
            return;
        }

        var differing = new List<int>();
        for (int i = 0; i < count && differing.Count <= MaxPointChanges; i++)
        {
            if (!AreEqual(was!.GetOrBlank(i), now!.GetOrBlank(i)))
            {
                differing.Add(i);
            }
        }

        if (differing.Count > MaxPointChanges)
        {
            sink.Json(series + "/" + all, ValuesOf(was), ValuesOf(now));
            return;
        }

        foreach (int i in differing)
        {
            sink.Json(Step(series + "/point:", i) + property, ChangeSink.Write(json => WriteValue(json, was!.GetOrBlank(i))), ChangeSink.Write(json => WriteValue(json, now!.GetOrBlank(i))));
        }
    }

    private static void CompareFormatting(Chart was, Chart now, int[] partners, ChangeSink sink)
    {
        sink.Text("chart/style", was.Style.ToString(), now.Style.ToString());
        CompareFormats(was.Format, now.Format, "chart", sink);
        CompareText(was.TextFormat, now.TextFormat, "chart", sink);
        CompareFormats(was.PlotArea.Format, now.PlotArea.Format, "chart/plotArea", sink);
        CompareTitles(was.Title, now.Title, "chart/title", sink);
        if (was.Legend is { } oldLegend && now.Legend is { } youngLegend)
        {
            sink.Flag("chart/legend/overlay", oldLegend.Overlay, youngLegend.Overlay);
            CompareFormats(oldLegend.Format, youngLegend.Format, "chart/legend", sink);
            CompareText(oldLegend.TextFormat, youngLegend.TextFormat, "chart/legend", sink);
        }

        IReadOnlyList<ChartSeries> old = was.Series;
        IReadOnlyList<ChartSeries> young = now.Series;
        for (int i = 0; i < young.Count; i++)
        {
            if (partners[i] >= 0)
            {
                CompareSeriesFormats(old[partners[i]], young[i], Step("chart/series:", i), sink);
            }
        }
    }

    private static void CompareSeriesFormats(ChartSeries was, ChartSeries now, string path, ChangeSink sink)
    {
        CompareFormats(was.Format, now.Format, path, sink);
        CompareMarkers(was.Marker, now.Marker, path + "/marker", sink);
        sink.Flag(path + "/smooth", was.Smooth, now.Smooth);
        sink.Number(path + "/explosion", was.Explosion, now.Explosion);
        sink.Text(path + "/dataLabels", Describe(was.DataLabels), Describe(now.DataLabels));

        // Both lists are in the order of the points.
        IReadOnlyList<DataPointFormat> old = was.PointFormats;
        IReadOnlyList<DataPointFormat> young = now.PointFormats;
        for (int i = 0, j = 0; i < old.Count || j < young.Count;)
        {
            int left = i < old.Count ? old[i].Index : int.MaxValue;
            int right = j < young.Count ? young[j].Index : int.MaxValue;
            DataPointFormat? a = left <= right ? old[i++] : null;
            DataPointFormat? b = right <= left ? young[j++] : null;
            string point = Step(path + "/point:", Math.Min(left, right));
            CompareFormats(a?.Format, b?.Format, point, sink);
            CompareMarkers(a?.Marker, b?.Marker, point + "/marker", sink);
            sink.Number(point + "/explosion", a?.Explosion, b?.Explosion);
        }
    }

    private static void CompareTitles(ChartTitle? was, ChartTitle? now, string path, ChangeSink sink)
    {
        if (was is not null && now is not null)
        {
            sink.Flag(path + "/overlay", was.Overlay, now.Overlay);
            CompareFormats(was.Format, now.Format, path, sink);
            CompareText(was.TextFormat, now.TextFormat, path, sink);
        }
    }

    private static void CompareMarkers(Marker? was, Marker? now, string path, ChangeSink sink)
    {
        sink.Text(path, was?.Symbol.ToString(), now?.Symbol.ToString());
        sink.Number(path + "/size", was?.Size, now?.Size);
        CompareFormats(was?.Format, now?.Format, path, sink);
    }

    private static void CompareFormats(ChartElementFormat? was, ChartElementFormat? now, string path, ChangeSink sink)
    {
        sink.Add(!Equals(was?.Fill, now?.Fill), path + "/fill", ShapeDetector.Describe(was?.Fill), ShapeDetector.Describe(now?.Fill));
        sink.Add(!Equals(was?.Line, now?.Line), path + "/line", ShapeDetector.Describe(was?.Line), ShapeDetector.Describe(now?.Line));
        sink.Add(!Equals(was?.Effects, now?.Effects), path + "/effects", ShapeDetector.Describe(was?.Effects), ShapeDetector.Describe(now?.Effects));
    }

    private static void CompareText(ChartTextFormat was, ChartTextFormat now, string path, ChangeSink sink)
    {
        if (RunPropertiesComparer.Default.DifferencesOf(was.DefaultRun, now.DefaultRun).Count > 0)
        {
            (JsonElement before, JsonElement after) = TextDetector.Formats(was.DefaultRun, now.DefaultRun);
            sink.Json(path + "/text", before, after);
        }
    }

    // The result has for each after series the place of its partner, or -1.
    private static int[] Pair(IReadOnlyList<ChartSeries> before, IReadOnlyList<ChartSeries> after, DiffOptions options)
    {
        int[] partners = new int[after.Count];
        Array.Fill(partners, -1);
        var free = new SortedSet<int>(Enumerable.Range(0, before.Count));

        // Series of one name are paired in their order.
        var byName = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
        for (int i = 0; i < before.Count; i++)
        {
            string name = ChangeSink.Normalize(before[i].GetEffectiveName(), options)!;
            if (!byName.TryGetValue(name, out Queue<int>? places))
            {
                byName.Add(name, places = new Queue<int>());
            }

            places.Enqueue(i);
        }

        for (int i = 0; i < after.Count; i++)
        {
            if (byName.TryGetValue(ChangeSink.Normalize(after[i].GetEffectiveName(), options)!, out Queue<int>? places) && places.TryDequeue(out int place))
            {
                partners[i] = place;
                _ = free.Remove(place);
            }
        }

        // What is left was renamed, added or removed. Values that nothing changed name the series; else its place does.
        for (int i = 0; i < after.Count && free.Count > 0; i++)
        {
            if (partners[i] < 0 && free.FirstOrDefault(place => before[place].Values.PointCount > 0 && AreEqual(before[place].Values, after[i].Values), -1) is int place and >= 0)
            {
                partners[i] = place;
                _ = free.Remove(place);
            }
        }

        for (int i = 0; i < after.Count; i++)
        {
            if (partners[i] < 0 && free.Remove(i))
            {
                partners[i] = i;
            }
        }

        return partners;
    }

    private static bool IsXy(ChartSeries series)
    {
        return series.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
    }

    private static bool AreEqual(ChartValues? was, ChartValues? now)
    {
        int count = was?.PointCount ?? 0;
        int levels = was?.LevelCount ?? 0;
        if ((now?.PointCount ?? 0) != count || (count > 0 && now!.LevelCount != levels))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            for (int level = 0; level < levels; level++)
            {
                if (!AreEqual(was!.GetValue(i, level), now!.GetValue(i, level)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The number format of a value is no part of it.
    private static bool AreEqual(ChartValue was, ChartValue now)
    {
        return was.Kind == now.Kind && (was.Kind == ChartValueKind.Number ? was.Number.Equals(now.Number) : string.Equals(was.ToString(), now.ToString(), StringComparison.Ordinal));
    }

    private static JsonElement Describe(ChartSeries series)
    {
        return ChangeSink.Write(json =>
        {
            json.WriteStartObject();
            json.WriteString("name", series.GetEffectiveName());
            json.WriteString("type", series.Type.ToString());
            json.WritePropertyName("values");
            WriteValues(json, series.Values.PointCount == 0 && series.Sizes is { } sizes ? sizes : series.Values);
            json.WriteEndObject();
        });
    }

    private static string? Describe(DisplayUnits? units)
    {
        return units is null ? null : units.BuiltIn?.ToString() ?? units.Custom?.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string? Describe(DataLabelSettings? labels)
    {
        if (labels is null)
        {
            return null;
        }

        (bool? Shows, string Name)[] parts =
        [
            (labels.ShowSeriesName, "series name"),
            (labels.ShowCategoryName, "category name"),
            (labels.ShowValue, "value"),
            (labels.ShowPercentage, "percentage"),
            (labels.ShowBubbleSize, "bubble size"),
        ];
        string shown = string.Join(", ", parts.Where(static part => part.Shows == true).Select(static part => part.Name));
        return (shown.Length == 0 ? "none" : shown) + (labels.Position is { } position ? " at " + position : string.Empty);
    }

    private static string Crosses(ChartAxis axis)
    {
        return axis.CrossesAt?.ToString("R", CultureInfo.InvariantCulture) ?? axis.Crosses.ToString();
    }

    private static string Step(string prefix, int index)
    {
        return prefix + index.ToString(CultureInfo.InvariantCulture);
    }

    private static void Real(ChangeSink sink, string path, double? was, double? now)
    {
        if (!Nullable.Equals(was, now))
        {
            sink.Json(path, Of(was), Of(now));
        }

        static JsonElement Of(double? value)
        {
            return ChangeSink.Write(json =>
            {
                if (value is { } number && double.IsFinite(number))
                {
                    json.WriteNumberValue(number);
                }
                else
                {
                    json.WriteNullValue();
                }
            });
        }
    }

    private static JsonElement ValuesOf(ChartValues? values)
    {
        return ChangeSink.Write(json => WriteValues(json, values));
    }

    // A category of several levels is the array of its labels, from the innermost one.
    private static void WriteValues(Utf8JsonWriter json, ChartValues? values)
    {
        json.WriteStartArray();
        for (int i = 0; i < (values?.PointCount ?? 0); i++)
        {
            if (values!.LevelCount <= 1)
            {
                WriteValue(json, values.GetOrBlank(i));
                continue;
            }

            json.WriteStartArray();
            for (int level = 0; level < values.LevelCount; level++)
            {
                WriteValue(json, values.GetValue(i, level));
            }

            json.WriteEndArray();
        }

        json.WriteEndArray();
    }

    private static void WriteValue(Utf8JsonWriter json, ChartValue value)
    {
        if (value.Kind == ChartValueKind.Number && double.IsFinite(value.Number))
        {
            json.WriteNumberValue(value.Number);
        }
        else if (value.Kind == ChartValueKind.Blank)
        {
            json.WriteNullValue();
        }
        else
        {
            json.WriteStringValue(value.ToString());
        }
    }
}
