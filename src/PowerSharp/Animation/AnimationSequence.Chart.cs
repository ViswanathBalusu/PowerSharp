// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Animation;

// Effects of the parts of a chart (T20.12.04, FR-ANI-145, SR-ANI-211).
#pragma warning disable RS0026 // The overloads of spec 20 section 3.6 differ in the type of the first arguments; the options are optional in each.
public abstract partial class AnimationSequence
{
    /// <summary>
    /// Adds an effect of a series or a category at the end. It joins the build of the chart that has the same grouping and class of effect and does not animate the part yet, and starts a new build when
    /// there is none. To animate the whole chart in parts, with its axes and its legend, use <see cref="AddEffects(ChartFrame, ChartBuildKind, EffectPresetKey, EffectTrigger, EffectOptions?, bool)"/>.
    /// </summary>
    /// <param name="chart">The chart.</param>
    /// <param name="grouping">Whether the part is a series or a category.</param>
    /// <param name="index">The place of the series in <see cref="Chart.Series"/>, or that of the category.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The chart is not on the page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The chart has no such series or category.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect AddEffect(ChartFrame chart, ChartBuildGrouping grouping, int index, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        ModelProperty.ThrowIfUndefined(grouping, nameof(grouping));
        ArgumentNullException.ThrowIfNull(chart);
        return grouping == ChartBuildGrouping.Series
            ? AddChartPart(chart, ChartBuildKind.Series, new ChartElementSubTarget(SeriesAt(chart, index, nameof(index)).Index, null, ChartBuildStep.Series), preset, trigger, options)
            : AddChartPart(chart, ChartBuildKind.Category, new ChartElementSubTarget(null, CategoryAt(chart.Chart.Series, index, nameof(index)), ChartBuildStep.Category), preset, trigger, options);
    }

    /// <summary>Adds an effect of one point at the end. It joins a build of the chart as an effect of a series does.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="grouping">Whether the points come series by series or category by category.</param>
    /// <param name="seriesIndex">The place of the series in <see cref="Chart.Series"/>.</param>
    /// <param name="categoryIndex">The place of the category.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The chart is not on the page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The chart has no such series or category.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect AddEffect(ChartFrame chart, ChartElementGrouping grouping, int seriesIndex, int categoryIndex, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        ModelProperty.ThrowIfUndefined(grouping, nameof(grouping));
        ArgumentNullException.ThrowIfNull(chart);
        ChartSeries series = SeriesAt(chart, seriesIndex, nameof(seriesIndex));
        int category = CategoryAt([series], categoryIndex, nameof(categoryIndex));
        return grouping == ChartElementGrouping.PointInSeries
            ? AddChartPart(chart, ChartBuildKind.SeriesElement, new ChartElementSubTarget(series.Index, category, ChartBuildStep.PointInSeries), preset, trigger, options)
            : AddChartPart(chart, ChartBuildKind.CategoryElement, new ChartElementSubTarget(series.Index, category, ChartBuildStep.PointInCategory), preset, trigger, options);
    }

    /// <summary>Adds the effects that let a chart come in, or do something else, part by part: one for each part, all with the same preset. The first has the trigger, and each other one starts on a click.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="build">The parts. With <see cref="ChartBuildKind.AllAtOnce"/> there is one effect of the whole chart.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts the first effect.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <param name="animateBackground">Whether the axes, the gridlines and the legend have an effect of their own before the others. Otherwise they are there from the start.</param>
    /// <returns>The effects in order.</returns>
    /// <exception cref="ArgumentException">The chart is not on the page or has no data, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public IReadOnlyList<AnimationEffect> AddEffects(ChartFrame chart, ChartBuildKind build, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null, bool animateBackground = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ModelProperty.ThrowIfUndefined(build, nameof(build));
        if (build == ChartBuildKind.AllAtOnce)
        {
            return [AddEffect(chart, preset, trigger, options)];
        }

        IReadOnlyList<ChartSeries> series = [.. chart.Chart.Series];
        int categories = series.Count == 0 ? 0 : series.Max(static one => one.PointCount);
        IEnumerable<ChartElementSubTarget> parts = build switch
        {
            ChartBuildKind.Series => series.Select(static one => new ChartElementSubTarget(one.Index, null, ChartBuildStep.Series)),
            ChartBuildKind.Category => Enumerable.Range(0, categories).Select(static category => new ChartElementSubTarget(null, category, ChartBuildStep.Category)),
            ChartBuildKind.SeriesElement => series.SelectMany(static one => Enumerable.Range(0, one.PointCount).Select(category => new ChartElementSubTarget(one.Index, category, ChartBuildStep.PointInSeries))),
            _ => Enumerable.Range(0, categories).SelectMany(category => series.Where(one => category < one.PointCount).Select(one => new ChartElementSubTarget(one.Index, category, ChartBuildStep.PointInCategory))),
        };
        List<(ShapeSubTarget Sub, bool IsHead)> steps = [.. parts.Take(MaxParts + 1).Select(static part => ((ShapeSubTarget)part, true))];
        ThrowIfPartsAreWrong(steps.Count, nameof(chart));
        if (animateBackground)
        {
            steps.Insert(0, (new ChartElementSubTarget(null, null, ChartBuildStep.GridLegend), true));
        }

        return InsertParts(chart, steps, id => new GraphicBuild(chart.Id, id) { Chart = new ChartBuildProperties(build, animateBackground ? null : false) }, preset, trigger, options);
    }

    private AnimationEffect AddChartPart(ChartFrame chart, ChartBuildKind kind, ChartElementSubTarget part, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options)
    {
        GraphicBuild? entry = FindBuild(chart, preset.Class, part, build => build.Chart?.Build == kind);
        return InsertParts(chart, [(part, true)], id => entry ?? new GraphicBuild(chart.Id, id) { Chart = new ChartBuildProperties(kind, false) }, preset, trigger, options)[0];
    }

    private static ChartSeries SeriesAt(ChartFrame chart, int index, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, parameter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, chart.Chart.Series.Count, parameter);
        return chart.Chart.Series[index];
    }

    private static int CategoryAt(IReadOnlyList<ChartSeries> series, int index, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, parameter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, series.Count == 0 ? 0 : series.Max(static one => one.PointCount), parameter);
        return index;
    }
}
