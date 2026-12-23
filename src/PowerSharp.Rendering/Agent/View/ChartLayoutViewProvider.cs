// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Rendering.View.ChartLayoutViewContracts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.Rendering.View;

/// <summary>Builds <c>chart.layout</c> of a <see cref="DeckView"/>: the numbers of the chart as it is drawn (T17.24.01 to T17.24.03, FR-CHR-170, FR-CHR-171, FR-CHR-179).</summary>
internal static class ChartLayoutViewProvider
{
    /// <summary>Describes a layout.</summary>
    /// <param name="frame">The frame of the chart.</param>
    /// <param name="layout">Its layout.</param>
    /// <param name="detail">The detail level: the boxes and scales from <see cref="DetailLevel.Layout"/>, the colors from <see cref="DetailLevel.Style"/>, the statistics at <see cref="DetailLevel.Full"/>.</param>
    internal static DeckViewObject Describe(ChartFrame frame, ChartLayout layout, DetailLevel detail)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(layout);
        var chart = ElementRef.Of(frame.Chart);
        Rect2D place = frame.GetSlideBounds(BoundsKind.Frame);
        DeckViewValue Place(ChartBox box)
        {
            return Box(box, layout.ChartArea, place);
        }

        Members members = [];
        members.Add("converged", layout.Converged);
        members.Add(new("plotArea", Object([new("inner", Place(layout.PlotAreaInner)), new("outer", Place(layout.PlotAreaOuter))])));
        if (layout.Title is { } title)
        {
            members.Add(new("title", Object([new("box", Place(title.Bounds)), new("lines", DeckViewValue.FromInteger(title.LineCount))])));
        }

        if (layout.Legend is { } legend)
        {
            Members item = [new("box", Place(legend.Bounds)), new("flow", Token(legend.Flow))];
            item.Add("entries", legend.Entries.Count);
            item.Add("truncated", legend.TruncatedEntryCount);
            item.Add("deleted", legend.DeletedEntryCount);
            members.Add(new("legend", Object(item)));
        }

        members.Add(new("axes", DeckViewValue.FromArray(layout.Axes.Select(axis => Axis(axis, chart)))));
        members.Add(new("dataLabels", Labels(layout)));
        members.Add(new("series", DeckViewValue.FromArray(layout.Series.Select(series => Series(series, chart, layout.Run!)))));
        members.Add(new("notes", DeckViewValue.FromArray(layout.Notes.Where(static note => note.Kind != ChartLayoutNoteKind.AltTextGenerated).Select(Note))));
        members.Add(new("readability", Readability(ChartReadability.Evaluate(layout))));
        if (detail >= DetailLevel.Style && ThemeOf(frame, layout.Run!) is { } theme)
        {
            members.Add(new("colors", Colors(layout.Run!, chart, theme)));
        }

        if (detail >= DetailLevel.Full && Statistics(layout.Run!, chart) is { Count: > 0 } statistics)
        {
            members.Add(new("statistics", Object(statistics)));
        }

        if (detail >= DetailLevel.Full && layout.Trace.Count > 0)
        {
            members.Add(new("trace", DeckViewValue.FromArray(layout.Trace.Select(decision => Decision(decision, chart)))));
        }

        return new DeckViewObject(members);
    }

    // The factors that cost nothing are left out.
    private static DeckViewValue Readability(ChartReadabilityScore score)
    {
        Members members = [];
        members.Add("score", score.Score);
        members.Add(new("factors", DeckViewValue.FromArray(score.Factors.Where(static factor => factor.Penalty > 0).Select(static factor =>
        {
            Members item = [new("name", DeckViewValue.FromToken(factor.Name))];
            item.AddNumber("measured", Math.Round(factor.Measured, 4, MidpointRounding.ToEven));
            item.AddNumber("penalty", Math.Round(factor.Penalty, 2, MidpointRounding.ToEven));
            return Object(item);
        }))));
        return Object(members);
    }

    private static DeckViewValue Decision(ChartLayoutDecision decision, ElementRef chart)
    {
        ElementRef reference = chart;
        foreach (RefStep step in decision.Element)
        {
            reference = reference.Append(step);
        }

        Members measured = [];
        foreach ((string name, double value) in decision.Measured)
        {
            measured.AddNumber(name, value);
        }

        Members members = [new("kind", Token(decision.Kind))];
        members.Add("ref", reference);
        members.Add(new("reason", DeckViewValue.FromToken(decision.Reason)));
        members.Add(new("measured", Object(measured)));
        return Object(members);
    }

    private static DeckViewValue Axis(AxisLayout axis, ElementRef chart)
    {
        AxisScale scale = axis.Scale;
        Members members = [];
        members.Add("ref", chart.Append(RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(axis.Role))));
        members.Add(new("role", DeckViewValue.FromToken(ChartRefFormatter.NameOf(axis.Role))));
        members.AddNumber("min", scale.Minimum);
        members.AddNumber("max", scale.Maximum);
        members.AddNumber("majorUnit", scale.MajorUnit);
        members.AddNumber("minorUnit", scale.MinorUnit);
        if (scale.LogBase is { } logarithm)
        {
            members.AddNumber("logBase", logarithm);
        }

        members.Add("reversed", scale.Reversed);
        members.AddNumber("crossesAt", scale.CrossingValue);
        members.AddNumber("displayUnit", scale.DisplayUnitDivisor);
        Members auto = [];
        auto.Add("min", scale.MinimumIsAuto);
        auto.Add("max", scale.MaximumIsAuto);
        auto.Add("majorUnit", scale.MajorUnitIsAuto);
        auto.Add("minorUnit", scale.MinorUnitIsAuto);
        members.Add(new("auto", Object(auto)));
        members.AddNumber("labelRotation", axis.TickLabelRotation.Degrees);
        members.Add("labelSkip", axis.TickLabelSkip);
        members.Add("labelLines", axis.TickLabelLines);
        members.Add("hiddenLabels", axis.HiddenTickLabelCount);
        return Object(members);
    }

    private static DeckViewValue Labels(ChartLayout layout)
    {
        DataLabelLayout[] drawn = [.. layout.Series.SelectMany(static series => series.Points).Select(static point => point.Label).OfType<DataLabelLayout>()];
        int declared = layout.Run!.Input.Groups.SelectMany(static group => group.Series).Sum(static series => series.Labels?.Labels.Length ?? 0);
        Members members = [];

        // The names of the branches of a treemap or sunburst belong to no point.
        int branches = layout.Run.Groups.Sum(static group => group is { Geometry: PlottedHierarchy hierarchy, Group.Options: HierarchyOptions options } ? hierarchy.LabelNodes.Count(node => !options.Tree.GetChildren(node).IsEmpty) : 0);
        members.Add("drawn", drawn.Length + branches);
        members.Add("hidden", Math.Max(0, declared - drawn.Length - branches));
        members.Add("overlapping", drawn.Count(static label => label.Overlaps));
        return Object(members);
    }

    private static DeckViewValue Series(SeriesLayout series, ElementRef chart, ChartRun run)
    {
        ElementRef reference = chart.Append(RefStep.WithIndex(RefStepKind.Series, series.SeriesIndex));
        int missing = series.Points.Count(static point => point.NotPlotted);
        Members members = [];
        members.Add("ref", reference);
        members.Add("plotted", series.Points.Count - missing);
        members.Add("notPlotted", missing);
        ImmutableArray<TrendlineInput> inputs = run.Input.Groups.SelectMany(static group => group.Series).FirstOrDefault(item => item.Position == series.SeriesIndex)?.Trendlines ?? [];
        DeckViewValue[] lines = [.. series.Trendlines.Select(line => Trendline(line, reference, line.TrendlineIndex < inputs.Length ? inputs[line.TrendlineIndex].Label : null))];
        if (lines.Length > 0)
        {
            members.Add(new("trendlines", DeckViewValue.FromArray(lines)));
        }

        return Object(members);
    }

    // The equation is above R², each in a line of its own, unless the file has a text that replaces them.
    private static DeckViewValue Trendline(TrendlineLayout line, ElementRef series, TrendlineLabelInput? input)
    {
        Members members = [];
        members.Add("ref", series.Append(RefStep.WithIndex(RefStepKind.Trendline, line.TrendlineIndex)));
        members.Add("drawn", line.Bounds is not null);
        if (line.Label is not { } label || input is null)
        {
            return Object(members);
        }

        if (input.Own is not null)
        {
            members.Add(new("text", DeckViewValue.FromText(label.Text)));
            return Object(members);
        }

        // The number format of the label can hold any text of the file (FR-AIX-014).
        string[] parts = label.Text.Split('\n');
        if (input.ShowsEquation)
        {
            members.Add(new("equation", DeckViewValue.FromText(parts[0].TrimEnd('\r'))));
        }

        if (input.ShowsRSquared)
        {
            members.Add(new("rSquared", DeckViewValue.FromText(parts[^1])));
        }

        return Object(members);
    }

    private static DeckViewValue Note(ChartLayoutNote note)
    {
        Members members = [];
        if (note.Code is { } code)
        {
            members.Add(new("code", DeckViewValue.FromToken(code)));
        }

        members.Add(new("kind", Token(note.Kind)));
        members.Add("count", note.Count);
        return Object(members);
    }

    // The input has a theme only when the chart has colors of its own.
    private static EffectiveTheme? ThemeOf(ChartFrame frame, ChartRun run)
    {
        return run.Input.Theme ?? frame.FindAncestor<SlideBase>()?.GetEffectiveTheme();
    }

    private static DeckViewValue Colors(ChartRun run, ElementRef chart, EffectiveTheme theme)
    {
        List<DeckViewValue> series = [];
        List<DeckViewValue> points = [];
        foreach (PlottedSeries plotted in run.Input.Groups.SelectMany(static group => group.Series).OrderBy(static item => item.Position))
        {
            ElementRef reference = chart.Append(RefStep.WithIndex(RefStepKind.Series, plotted.Position));
            series.Add(Colors(reference, plotted.Style, theme));
            if (plotted.Palette.IsDefaultOrEmpty && plotted.Points.IsEmpty)
            {
                continue;
            }

            for (int point = 0; point < Math.Min(plotted.Values.Length, MaxColoredPoints); point++)
            {
                points.Add(Colors(reference.Append(RefStep.WithIndex(RefStepKind.Point, point)), ChartFormatCache.Resolve(plotted, point).Style, theme));
            }
        }

        Members members = [new("series", DeckViewValue.FromArray(series))];
        if (points.Count > 0)
        {
            members.Add(new("points", DeckViewValue.FromArray(points)));
        }

        return Object(members);
    }

    private static DeckViewValue Colors(ElementRef reference, ChartElementStyle style, EffectiveTheme theme)
    {
        Members members = [];
        members.Add("ref", reference);
        members.Add(new("fill", Color(style.Fill, theme)));
        members.Add(new("line", Color(style.Line?.Fill, theme)));
        return Object(members);
    }

    // A fill that has not one color is null.
    private static DeckViewValue Color(Fill? fill, EffectiveTheme theme)
    {
        if (ChartColors.GetSolid(fill) is not { } color)
        {
            return DeckViewValue.Null;
        }

        bool isSlot = color.Kind == ColorKind.Scheme && color.Scheme is not (SchemeColor.Unknown or SchemeColor.PlaceholderColor);
        ColorF drawn = theme.Resolve(color);
        return Object([new("slot", isSlot ? DeckViewValue.FromToken(ColorTokens.GetSchemeToken(color.Scheme)) : DeckViewValue.Null), new("hex", DeckViewValue.FromToken("#" + Hex(drawn.R) + Hex(drawn.G) + Hex(drawn.B)))]);
    }

    private static string Hex(float channel)
    {
        return ((int)Math.Round(Math.Clamp(channel, 0, 1) * 255, MidpointRounding.AwayFromZero)).ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Members Statistics(ChartRun run, ElementRef chart)
    {
        Members members = [];
        bool isCut = false;
        List<DeckViewValue> boxes = [];
        foreach (PlottedGroup group in run.Input.Groups)
        {
            foreach (PlottedSeries series in group.Series)
            {
                ElementRef reference = chart.Append(RefStep.WithIndex(RefStepKind.Series, series.Position));
                if (series.Options is BoxSeriesOptions options)
                {
                    foreach ((BoxStatistics? box, int category) in options.Boxes.Select(static (box, index) => (box, index)))
                    {
                        if (box is null)
                        {
                            continue;
                        }

                        if (boxes.Count == MaxStatistics)
                        {
                            isCut = true;
                            break;
                        }

                        boxes.Add(Quartiles(box, category, reference, run.Input));
                    }
                }
            }

            if (group.Options is BarGroupOptions { Bins: { } bins })
            {
                isCut |= bins.Bins.Count > MaxStatistics;
                Members histogram = [];
                histogram.AddNumber("binWidth", bins.BinWidth);
                histogram.Add(new("bins", DeckViewValue.FromArray(bins.Bins.Take(MaxStatistics).Select(Bin))));
                members.Add(new("histogram", Object(histogram)));
            }

            if (group.Options is BarGroupOptions { Ends: { } ends })
            {
                isCut |= ends.Length > MaxStatistics;
                members.Add(new("waterfall", DeckViewValue.FromArray(ends.Take(MaxStatistics).Select(static (end, point) => Total(end.Start, end.End, point)))));
            }
        }

        if (boxes.Count > 0)
        {
            members.Add(new("boxes", DeckViewValue.FromArray(boxes)));
        }

        if (isCut)
        {
            members.Add("truncated", true);
        }

        return members;
    }

    private static DeckViewValue Quartiles(BoxStatistics box, int category, ElementRef series, ChartRenderInput input)
    {
        Members members = [];
        members.Add("series", series);
        members.Add(new("category", DeckViewValue.FromText(category < input.Categories.Length ? input.Categories[category] : null)));
        members.Add("count", box.Count);
        members.AddNumber("lowerWhisker", box.LowerWhisker);
        members.AddNumber("lowerQuartile", box.LowerQuartile);
        members.AddNumber("median", box.Median);
        members.AddNumber("upperQuartile", box.UpperQuartile);
        members.AddNumber("upperWhisker", box.UpperWhisker);
        members.AddNumber("mean", box.Mean);
        members.Add("outliers", box.Outliers.Count);
        return Object(members);
    }

    private static DeckViewValue Bin(HistogramBin bin)
    {
        Members members = [];
        if (bin.Kind != HistogramBinKind.Interval)
        {
            members.Add(new("kind", Token(bin.Kind)));
        }

        members.AddNumber("start", bin.Start);
        members.AddNumber("end", bin.End);
        members.Add("count", bin.Count);
        return Object(members);
    }

    private static DeckViewValue Total(double start, double end, int point)
    {
        Members members = [];
        members.Add("point", point);
        members.AddNumber("start", start);
        members.AddNumber("end", end);
        return Object(members);
    }
}
