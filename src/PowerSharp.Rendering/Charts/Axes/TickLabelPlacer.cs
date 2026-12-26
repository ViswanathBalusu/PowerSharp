// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The measured labels of an axis of some length.</summary>
internal sealed record TickLabelPlan
{
    internal required ChartAxisInput Axis { get; init; }

    internal required AxisPositionMapper Mapper { get; init; }

    /// <summary>Gets the texts of all categories or ticks.</summary>
    internal required IReadOnlyList<string> Texts { get; init; }

    /// <summary>Gets the values of the ticks, or <see langword="null"/> for categories.</summary>
    internal double[]? Ticks { get; init; }

    internal required CategoryLabelFit Fit { get; init; }

    /// <summary>Gets the distance of the labels from the axis.</summary>
    internal required double Gap { get; init; }

    /// <summary>Gets the space beside the axis, without the title.</summary>
    internal required double Band { get; init; }

    /// <summary>Gets the outer levels, or <see langword="null"/>.</summary>
    internal OuterLevels? Outer { get; init; }

    /// <summary>Gets how far the first labels reach out at the left or at the bottom.</summary>
    internal double Start { get; init; }

    /// <summary>Gets how far the last labels reach out at the right or at the top.</summary>
    internal double End { get; init; }
}

/// <summary>Where the labels of an axis are.</summary>
/// <param name="Side">The side of their line at which they are.</param>
/// <param name="Line">The place of the line across the axis: that of the axis itself, or an edge of the plot area.</param>
internal readonly record struct TickLabelLine(AxisPosition Side, double Line);

/// <summary>Measures the labels of an axis and places them (T17.08.04, FR-CHR-059, FR-CHR-060, FR-CHR-064), as measured in PowerPoint.</summary>
internal sealed class TickLabelPlacer
{
    private readonly ChartLayoutParameters _parameters;
    private readonly CategoryLabelFitter _fitter;

    internal TickLabelPlacer(ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        _parameters = parameters;
        _fitter = new CategoryLabelFitter(text);
    }

    /// <summary>Measures the labels of an axis.</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="mapper">The places along it.</param>
    /// <param name="texts">The labels of all categories, or of the ticks.</param>
    /// <param name="ticks">The values of the ticks, or <see langword="null"/> for categories.</param>
    /// <param name="levels">The outer levels of the categories.</param>
    /// <param name="outerLength">The length of the outer plot area along the axis.</param>
    /// <param name="maxBand">The most space of category labels.</param>
    /// <param name="endTexts">The labels of the first and the last tick without a display unit, which are what PowerPoint keeps space for.</param>
    /// <param name="fitScale">How much longer the axis is to which the labels are fitted.</param>
    internal TickLabelPlan Measure(ChartAxisInput axis, AxisPositionMapper mapper, IReadOnlyList<string> texts, double[]? ticks, ImmutableArray<ImmutableArray<CategoryGroup>> levels, double outerLength, double maxBand, (string First, string Last)? endTexts = null, double fitScale = 1)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(texts);
        (double ascent, double descent) = _fitter.GetFont(axis.Text);
        bool isCategory = axis.Kind != AxisKind.Value;
        double gap = _parameters.AxisLabelGap + (axis.IsHorizontal
            ? _parameters.HorizontalAxisLabelGapAscents * ascent
            : (_parameters.VerticalAxisLabelGapAscents * ascent) + (_parameters.VerticalAxisLabelGapDescents * descent));
        if (isCategory)
        {
            gap += _parameters.LabelOffsetGapLineHeights * (ascent + descent) * ((axis.LabelOffset / 100.0) - 1);
        }

        if (!isCategory || ticks is null && mapper.SlotCount == 0)
        {
            return MeasureValues(axis, mapper, texts, ticks, gap, endTexts);
        }

        bool hasRows = ticks is null && !axis.JoinsLevels && levels.Length > 0;
        IReadOnlyList<string> labels = ticks is null && axis.JoinsLevels && levels.Length > 0 ? MultiLevelLabelLayout.Join([.. texts], levels) : texts;
        double padding = levels.Length > 0 && ticks is null ? _parameters.LabelLevelPadding : _parameters.AxisLabelPadding;
        double row = _fitter.GetLineHeight(axis.Text) + gap + _parameters.LabelLevelPadding;
        double most = Math.Max(maxBand - gap - padding - (hasRows ? levels.Length * row : 0), _fitter.GetLineHeight(axis.Text));
        double slot = ticks is { Length: > 1 } ? Math.Abs(mapper.PositionOf(ticks[^1]) - mapper.PositionOf(ticks[0])) / (ticks.Length - 1) : mapper.SlotLength;
        var request = new CategoryLabelRequest(labels, axis.Text, slot * fitScale, axis.IsHorizontal, most, axis.LabelSkip, CanSlant: !hasRows, CanWrap: ticks is null);
        bool isExtended = _parameters.CategoryLabelLengthFraction > 0 && axis.IsHorizontal && !hasRows && axis.LabelSkip is null && !new ChartTextInput(string.Empty, axis.Text).HasRotation;
        CategoryLabelFit fit = isExtended ? _fitter.FitExtended(request, _parameters) : _fitter.Fit(request);
        double depth = fit.Extent + gap + padding;
        OuterLevels? outer = hasRows ? MultiLevelLabelLayout.LayOut(levels, axis.Text, mapper, axis.IsHorizontal, depth, gap, _parameters.LabelLevelPadding, maxBand, _fitter) : null;
        (double start, double end) = GetEnds(axis, mapper, labels, fit, outerLength);
        return new TickLabelPlan
        {
            Axis = axis,
            Mapper = mapper,
            Texts = labels,
            Ticks = ticks,
            Fit = fit,
            Gap = gap,
            Band = outer?.Depth ?? depth,
            Outer = outer,
            Start = start,
            End = end,
        };
    }

    /// <summary>Places the labels beside their line.</summary>
    /// <param name="plan">The labels.</param>
    /// <param name="line">Where they are.</param>
    /// <param name="inner">The inner plot area.</param>
    internal ImmutableArray<ChartPlacedText> Place(TickLabelPlan plan, TickLabelLine line, ChartRect inner)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ChartAxisInput axis = plan.Axis;
        int skip = plan.Ticks is null ? plan.Mapper.GetStep(plan.Fit.Skip) : plan.Fit.Skip;
        int start = plan.Ticks is null ? plan.Mapper.First % skip : 0;
        int hidden = Math.Max(0, plan.Texts.Count - ((plan.Texts.Count - start + skip - 1) / skip));
        ImmutableArray<ChartPlacedText>.Builder placed = ImmutableArray.CreateBuilder<ChartPlacedText>(plan.Texts.Count - hidden + (plan.Outer?.Labels.Length ?? 0));
        for (int i = start; i < plan.Texts.Count; i += skip)
        {
            ChartTextBlock block = _fitter.GetBlock(plan.Texts[i], axis.Text, plan.Fit, axis.IsHorizontal ? axis.LabelAlignment : LabelAlignment.Center);
            double position = plan.Mapper.PositionOf(plan.Ticks is { } ticks ? ticks[i] : i);
            if (axis.Kind != AxisKind.Value)
            {
                position += GetShift(axis, block, plan.Mapper.SlotLength);
            }

            ChartTick tick = plan.Ticks is { } values ? new ChartTick(axis.Role, i, values[i], 0, skip, hidden) : new ChartTick(axis.Role, i - plan.Mapper.First, i + 1 - plan.Mapper.First, 0, skip, hidden);
            placed.Add(PlaceAt(block, axis.IsHorizontal, line, inner, position, plan.Gap + (i / skip % 2 == 0 ? plan.Fit.RowOffset : 0), true) with { Tick = tick });
        }

        foreach (OuterLabel label in plan.Outer?.Labels ?? [])
        {
            placed.Add(PlaceAt(label.Text, axis.IsHorizontal, line, inner, label.Center, label.Offset, false) with { Tick = new ChartTick(axis.Role, label.Index, label.First + 1 - plan.Mapper.First, label.Level) });
        }

        return placed.DrainToImmutable();
    }

    /// <summary>Gets the lines between the groups of categories. Between two categories there is one only when the axis has tick marks.</summary>
    internal ImmutableArray<AxisDivider> GetDividers(TickLabelPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Outer is not { } outer)
        {
            return [];
        }

        if (plan.Axis.MajorMark == TickMark.None)
        {
            return outer.Dividers;
        }

        double depth = plan.Fit.Extent + plan.Gap + _parameters.LabelLevelPadding;
        var known = outer.Dividers.Select(static divider => divider.Position).ToHashSet();
        return [.. outer.Dividers, .. plan.Mapper.GetMajorMarks(plan.Axis.MarkSkip).Where(mark => !known.Contains(mark)).Select(mark => new AxisDivider(mark, depth))];
    }

    // Values have a label at each tick, on one line and in the middle of it.
    private TickLabelPlan MeasureValues(ChartAxisInput axis, AxisPositionMapper mapper, IReadOnlyList<string> texts, double[]? ticks, double gap, (string First, string Last)? endTexts)
    {
        double rotation = new ChartTextInput(string.Empty, axis.Text).RotationDegrees;
        bool isUpright = Math.Abs(rotation % 180) == 90;
        var fit = new CategoryLabelFit(rotation, 1, 0, double.PositiveInfinity, 1);
        double extent = 0;
        foreach (string text in CategoryLabelFitter.GetLongest(texts))
        {
            ChartTextBlock block = _fitter.GetBlock(text, axis.Text, fit);

            // Beside a vertical axis, texts that stand upright get the space of lying ones.
            extent = Math.Max(extent, axis.IsHorizontal ? block.Height : isUpright ? block.TextWidth : block.Width);
        }

        (string first, string last) = endTexts ?? (texts.Count > 0 ? (texts[0], texts[^1]) : (string.Empty, string.Empty));
        double low = GetHalf(first);
        double high = GetHalf(last);
        if (mapper.IsReversed)
        {
            (low, high) = (high, low);
        }

        return new TickLabelPlan
        {
            Axis = axis,
            Mapper = mapper,
            Texts = texts,
            Ticks = ticks,
            Fit = fit with { Extent = extent },
            Gap = gap,
            Band = texts.Count == 0 ? 0 : extent + gap + _parameters.AxisLabelPadding,
            Start = low,
            End = high,
        };

        double GetHalf(string text)
        {
            ChartTextBlock block = _fitter.GetBlock(text, axis.Text, fit);
            return axis.IsHorizontal ? isUpright ? 0 : block.Width / 2 : block.Height / 2;
        }
    }

    // Half of a slot of the outer area belongs to the first and to the last label. A turned one is at one side of its tick, whichever side of the axis it is at.
    private (double Start, double End) GetEnds(ChartAxisInput axis, AxisPositionMapper mapper, IReadOnlyList<string> texts, CategoryLabelFit fit, double outerLength)
    {
        if (texts.Count == 0)
        {
            return default;
        }

        double free = mapper.IsBetween ? (outerLength + (2 * _parameters.AxisBandOverhang)) / mapper.SlotCount / 2 : 0;
        ChartTextBlock first = _fitter.GetBlock(texts[0], axis.Text, fit);
        ChartTextBlock last = _fitter.GetBlock(texts[^1], axis.Text, fit);
        if (mapper.IsReversed)
        {
            (first, last) = (last, first);
        }

        (double sine, double cosine) = DeterministicMath.SinCos(fit.Rotation * Math.PI / 180);
        double along = Math.Abs(axis.IsHorizontal ? cosine : sine);
        if (Math.Abs(sine) < 1e-3)
        {
            return axis.IsHorizontal ? (Math.Max(0, (first.TextWidth / 2) - free), Math.Max(0, (last.TextWidth / 2) - free)) : default;
        }

        if (Math.Abs(cosine) < 1e-3)
        {
            return axis.IsHorizontal ? default : (Math.Max(0, (first.TextWidth / 2) - free), Math.Max(0, (last.TextWidth / 2) - free));
        }

        // The other end needs the height of the text.
        return fit.Rotation < 0
            ? (Math.Max(0, (first.TextWidth * along) - free), Math.Max(0, (last.TextHeight * along) - free))
            : (Math.Max(0, (first.TextHeight * along) - free), Math.Max(0, (last.TextWidth * along) - free));
    }

    // The shift of a label to the left or right edge of its slot; along a vertical axis the left one is below.
    private static double GetShift(ChartAxisInput axis, ChartTextBlock block, double slot)
    {
        if (axis.LabelAlignment == LabelAlignment.Center)
        {
            return 0;
        }

        (double sine, double cosine) = DeterministicMath.SinCos(block.RotationDegrees * Math.PI / 180);
        cosine = Math.Abs(cosine);
        bool isLeft = axis.LabelAlignment == LabelAlignment.Left;
        if (axis.IsHorizontal && Math.Abs(sine) > 1e-3 && cosine > 1e-3)
        {
            // As measured at -45 degrees: the end at the tick is half of the text away from the edge of the slot, and at one side also the height.
            double half = block.TextWidth * cosine / 2;
            double height = isLeft == (sine < 0) ? block.TextHeight * cosine : 0;
            return isLeft ? half + (sine < 0 ? height : 0) - (slot / 2) : (slot / 2) - half - (sine > 0 ? height : 0);
        }

        double shift = Math.Max(0, (slot - (axis.IsHorizontal ? block.Width : block.Height)) / 2);
        return isLeft ? -shift : shift;
    }

    // The end of a turned label that is next to the axis stands at the tick.
    private static ChartPlacedText PlaceAt(ChartTextBlock block, bool isHorizontal, TickLabelLine line, ChartRect inner, double position, double offset, bool isAtTick)
    {
        double turn = block.RotationDegrees * Math.PI / 180;
        (double sine, double cosine) = DeterministicMath.SinCos(turn);
        bool isTurned = isAtTick && Math.Abs(sine) > 1e-3 && Math.Abs(cosine) > 1e-3;
        double half = block.TextWidth / 2;
        double width = block.Width;
        double height = block.Height;
        if (isHorizontal)
        {
            double x = inner.X + position;
            bool isBelow = line.Side != AxisPosition.Top;
            if (isTurned)
            {
                // Below the axis the upper end of the text is next to it: the right one of a text that rises.
                x += half * cosine * ((sine < 0) == isBelow ? -1 : 1);
            }

            return Create(x - (width / 2), isBelow ? line.Line + offset : line.Line - offset - height);
        }

        double y = inner.Bottom - position;
        bool isLeft = line.Side != AxisPosition.Right;
        if (isTurned)
        {
            y += half * sine * (isLeft ? -1 : 1) * Math.Sign(cosine);
        }

        return Create(isLeft ? line.Line - offset - width : line.Line + offset, y - (height / 2));

        ChartPlacedText Create(double left, double top)
        {
            return new ChartPlacedText(block, new ChartRect(left, top, width, height), ChartElementStyle.None);
        }
    }
}
