// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a layout decides by itself (spec 17 section 6.17). The names do not change between releases, because agents read them.</summary>
public enum ChartDecisionKind
{
    /// <summary>An automatic bound of an axis was chosen.</summary>
    ScaleRule = 0,

    /// <summary>The major unit of an axis was chosen for the room that its labels have.</summary>
    IntervalBudget = 1,

    /// <summary>The labels of categories were fitted to their axis.</summary>
    LabelStrategy = 2,

    /// <summary>A data label is not drawn.</summary>
    LabelHidden = 3,

    /// <summary>Entries of the legend have no room.</summary>
    LegendTruncated = 4,

    /// <summary>A data label was moved away from others.</summary>
    LabelMoved = 5,

    /// <summary>Something that the file says about places cannot be used (PS1704).</summary>
    LayoutFallback = 6,

    /// <summary>The search for the plot area ended.</summary>
    IterationSummary = 7,

    /// <summary>A limit cut the chart (PS1707).</summary>
    LimitApplied = 8,

    /// <summary>A trendline cannot be computed (PS1703).</summary>
    TrendlineSkipped = 9,
}

/// <summary>A decision of the layout and what led to it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="RefSteps">The steps from the frame to the element, for example <c>chart</c> and <c>axis:value</c>.</param>
/// <param name="Reason">A sentence in English.</param>
/// <param name="Measured">The numbers behind it by name, lengths in points. The guide to chart rendering lists the names of each kind.</param>
public sealed record ChartLayoutDecision(ChartDecisionKind Kind, IReadOnlyList<string> RefSteps, string Reason, IReadOnlyDictionary<string, double> Measured)
{
    /// <summary>Gets the steps behind that to the chart.</summary>
    internal ImmutableArray<RefStep> Element { get; init; } = [];
}

/// <summary>
/// Records what a layout decides (T17.32.01, FR-CHR-210). There is a recorder only when a trace is asked for, and nothing of the layout depends on it (FR-CHR-212). The passes of a layout decide about the same
/// axis again; the last decision counts.
/// </summary>
internal sealed class ChartLayoutTrace
{
    /// <summary>The most decisions of a kind. One more says how many are left out.</summary>
    internal const int MaxPerKind = 1000;

    private readonly List<ChartLayoutDecision> _decisions = [];
    private readonly Dictionary<ChartDecisionKind, int> _counts = [];

    /// <summary>Forgets everything, because a layout starts again, and records the limits that have cut the chart before it.</summary>
    internal void Start(ChartRenderInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _decisions.Clear();
        _counts.Clear();
        foreach (ChartLimitHit hit in input.LimitHits)
        {
            AddLimit(hit);
        }
    }

    /// <summary>Gets the decisions in the order in which they were made.</summary>
    internal ImmutableArray<ChartLayoutDecision> GetDecisions()
    {
        return
        [
            .. _decisions,
            .. _counts.Where(static item => item.Value > MaxPerKind).OrderBy(static item => item.Key)
                .Select(static item => Create(item.Key, [], "There are more decisions of this kind than are listed.", [("leftOut", item.Value - MaxPerKind)])),
        ];
    }

    /// <summary>Records a decision.</summary>
    internal void Add(ChartDecisionKind kind, ImmutableArray<RefStep> element, string reason, params ReadOnlySpan<(string Name, double Value)> measured)
    {
        int count = _counts.GetValueOrDefault(kind) + 1;
        _counts[kind] = count;
        if (count <= MaxPerKind)
        {
            _decisions.Add(Create(kind, element, reason, measured));
        }
    }

    /// <summary>Records a decision about an axis in place of the one of an earlier pass.</summary>
    internal void Set(ChartDecisionKind kind, AxisRole axis, string reason, params ReadOnlySpan<(string Name, double Value)> measured)
    {
        RefStep step = ToStep(axis);
        int known = _decisions.FindIndex(decision => decision.Kind == kind && decision.Element is [var element] && element == step);
        if (known >= 0)
        {
            _decisions.RemoveAt(known);
            _counts[kind]--;
        }

        Add(kind, [step], reason, measured);
    }

    /// <summary>Records what became of a place that the file declares.</summary>
    internal void AddFallback(ManualLayout layout, ManualLayoutResult result, ChartRect chart, params ImmutableArray<RefStep> element)
    {
        ArgumentNullException.ThrowIfNull(layout);
        Add(
            ChartDecisionKind.LayoutFallback,
            element,
            result.Reason ?? string.Empty,
            ("x", layout.X ?? double.NaN),
            ("y", layout.Y ?? double.NaN),
            ("width", layout.Width ?? double.NaN),
            ("height", layout.Height ?? double.NaN),
            ("usedX", result.Rect.X / chart.Width),
            ("usedY", result.Rect.Y / chart.Height),
            ("usedWidth", result.Rect.Width / chart.Width),
            ("usedHeight", result.Rect.Height / chart.Height));
    }

    /// <summary>Records a limit that cut the chart.</summary>
    internal void AddLimit(ChartLimitHit hit)
    {
        Add(ChartDecisionKind.LimitApplied, [], hit.Name + " cuts the chart.", ("limit", hit.Value), ("actual", hit.Actual));
    }

    /// <summary>Records that the label of a point is not drawn.</summary>
    internal void AddHidden(PlottedSeries series, int point, string reason, params ReadOnlySpan<(string Name, double Value)> measured)
    {
        ArgumentNullException.ThrowIfNull(series);
        Add(ChartDecisionKind.LabelHidden, ToPoint(series, point), reason, measured.IsEmpty && point < series.Values.Length ? [("value", series.Values.Span[point])] : measured);
    }

    /// <summary>Gets the step to an axis.</summary>
    internal static RefStep ToStep(AxisRole axis)
    {
        return RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(axis));
    }

    /// <summary>Gets the steps to a point.</summary>
    internal static ImmutableArray<RefStep> ToPoint(PlottedSeries series, int point)
    {
        ArgumentNullException.ThrowIfNull(series);
        return [RefStep.WithIndex(RefStepKind.Series, series.Position), RefStep.WithIndex(RefStepKind.Point, point)];
    }

    // A number that is not finite is not there: it says nothing, and JSON has none.
    private static ChartLayoutDecision Create(ChartDecisionKind kind, ImmutableArray<RefStep> element, string reason, ReadOnlySpan<(string Name, double Value)> measured)
    {
        var numbers = new OrderedDictionary<string, double>(measured.Length, StringComparer.Ordinal);
        foreach ((string name, double value) in measured)
        {
            if (double.IsFinite(value))
            {
                numbers.Add(name, value);
            }
        }

        return new ChartLayoutDecision(kind, [RefStep.Create(RefStepKind.Chart).ToString(), .. element.Select(static step => step.ToString())], reason, new ReadOnlyDictionary<string, double>(numbers)) { Element = element };
    }
}
