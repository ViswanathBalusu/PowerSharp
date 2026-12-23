// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Scales the axes and measures the bands of their labels and titles around the inner plot area (T17.04.03, spec 17 section 6.2.3). The bands are those that
/// were measured in PowerPoint: tick marks make no difference, and an axis that runs through the plot area needs a band only for what reaches out of it.
/// </summary>
internal sealed class AxisBandMeasurer
{
    private readonly ChartRenderInput _input;
    private readonly ChartTextMeasurer _text;
    private readonly ChartRenderParameters _parameters;
    private readonly ChartRect _outer;
    private readonly double _overhang;
    private readonly TickLabelPlacer _labels;
    private readonly Dictionary<ChartAxisInput, ValueTickLabeler> _labelers = [];
    private readonly ImmutableArray<ChartAxisInput> _axes;
    private readonly ChartLayoutTrace? _trace;

    internal AxisBandMeasurer(ChartRenderInput input, ChartTextMeasurer text, PlotAreaTarget target, ChartRenderParameters parameters, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        _input = input;
        _text = text;
        _outer = target.Bounds;
        _overhang = target.Overhang;
        _labels = new TickLabelPlacer(text, parameters.Layout);
        _parameters = parameters;
        _trace = trace;
        _axes = [.. input.Axes.Where(ChartTagging.IsDrawn)];
    }

    /// <summary>Gets or sets the size of the plot area without the space for the ends of labels. Labels are fitted to it, or those that need space at the ends would no longer fit for it.</summary>
    internal (double Width, double Height)? FitSize { get; set; }

    /// <summary>Gets how far below the plot area the text of the last measured labels starts, or 0 when there are none.</summary>
    internal double BottomLabelStart { get; private set; }

    /// <summary>Gets or sets the length of the axis of values in the picture of a 3D chart, or <see langword="null"/> when it is that of the plot area.</summary>
    internal double? ValueLength { get; set; }

    /// <summary>Gets a value indicating whether the chart has axes to scale.</summary>
    internal bool HasAxes => _input.Axes.Any(static axis => axis.Role is AxisRole.PrimaryCategory or AxisRole.PrimaryValue);

    /// <summary>Scales the axes for an inner plot area.</summary>
    internal AxisSet Scale(ChartRect inner)
    {
        return AxisSetBuilder.Build(
            new AxisSetInput(
                [.. _input.Groups.Select(static group => new AxisGroupInput(
                    [.. group.Series.Select(static series => new AxisSeriesInput(series.Values, series.X, series.HasTextX))],
                    group.IsSecondary,
                    group.Stacking,
                    group.Kind is ChartGroupKind.Bar or ChartGroupKind.Bar3D,
                    group.ValueRange)
                {
                    BubbleScale = group.Options is BubbleGroupOptions bubbles ? bubbles.Scale : 0,
                })],
                GetCategoryAxis(AxisRole.PrimaryCategory, inner) ?? new CategoryAxisInput(GetAutomatic(isHorizontal: true)),
                GetValueAxis(AxisRole.PrimaryValue) ?? GetAutomatic(isHorizontal: false),
                GetCategoryAxis(AxisRole.SecondaryCategory, inner),
                GetValueAxis(AxisRole.SecondaryValue),
                _input.FindAxis(AxisRole.Series) is { } depth ? new AxisInput(depth.Options, GetExtent(depth, 0), depth.IsDeleted) : null,
                new DateSerialCalendar(_input.Date1904),
                _input.Groups.Any(static group => group.Kind == ChartGroupKind.Radar)),
            _parameters.AxisScaling,
            _trace);
    }

    /// <summary>Measures the bands around an inner plot area, without the titles, and how far the first and the last labels reach out of the outer plot area.</summary>
    internal (ChartInsets Bands, ChartInsets Ends) Measure(ChartRect inner, AxisSet axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        var bands = new Bands();
        var ends = new Bands();
        BottomLabelStart = 0;
        foreach (ChartAxisInput axis in _axes)
        {
            if (GetPlan(axis, inner, axes) is not { } plan)
            {
                continue;
            }

            (AxisPosition side, double inside) = GetSide(axis, axes, inner);
            bands.Add(side, plan.Band - inside);
            if (side == AxisPosition.Bottom)
            {
                BottomLabelStart = Math.Max(BottomLabelStart, plan.Gap + _parameters.Layout.AxisLabelPadding - inside);
            }

            // The labels of a vertical axis of values may reach over the outer area like a band.
            double free = !axis.IsHorizontal && axis.Kind == AxisKind.Value ? _overhang : 0;
            ends.Add(axis.IsHorizontal ? AxisPosition.Left : AxisPosition.Bottom, plan.Start - free);
            ends.Add(axis.IsHorizontal ? AxisPosition.Right : AxisPosition.Top, plan.End - free);
        }

        return (bands.ToInsets(), ends.ToInsets());
    }

    /// <summary>Places the lines and the labels of all axes around the final inner plot area.</summary>
    /// <param name="inner">The area.</param>
    /// <param name="axes">The scaled axes.</param>
    /// <param name="hasTable">Whether the header of a data table stands for the labels of the categories below the plot area.</param>
    internal ImmutableArray<ChartPlacedAxis> Place(ChartRect inner, AxisSet axes, bool hasTable = false)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ImmutableArray<ChartPlacedAxis>.Builder placed = ImmutableArray.CreateBuilder<ChartPlacedAxis>();
        foreach (ChartAxisInput axis in _input.Axes.Where(static axis => axis.Role != AxisRole.Series).OrderBy(static axis => axis.Role))
        {
            if (Resolve(axes, axis.Role) is not { } resolved)
            {
                continue;
            }

            (AxisPosition side, double inside) = GetSide(axis, axes, inner);
            double fraction = GetCrossing(axis, axes);
            double line = axis.IsHorizontal ? inner.Bottom - (fraction * inner.Height) : inner.X + (fraction * inner.Width);
            var labels = new TickLabelLine(side, side switch
            {
                AxisPosition.Left => inner.X + inside,
                AxisPosition.Right => inner.Right,
                AxisPosition.Top => inner.Y,
                _ => inner.Bottom - inside,
            });
            bool isInTable = hasTable && axis.IsHorizontal && axis.Kind != AxisKind.Value;
            TickLabelPlan? plan = ChartTagging.IsDrawn(axis) && !isInTable ? GetPlan(axis, inner, axes) : null;
            Record(plan);
            placed.Add(new ChartPlacedAxis(
                axis,
                GetMapper(axis, resolved, inner),
                line,
                fraction >= 1,
                labels,
                plan is null ? [] : _labels.Place(plan, labels, inner),
                plan is null ? [] : _labels.GetDividers(plan)));
        }

        return placed.ToImmutable();
    }

    /// <summary>Lays out an axis alone, at the left or at the bottom of an area that starts at 0 and is as large as the axis is long.</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="axes">The scales.</param>
    /// <param name="length">The length.</param>
    /// <returns>The places on the axis, where it and its labels cross the other axis as a share of that one, and the labels; <see langword="null"/> without a scale.</returns>
    internal (AxisPositionMapper Mapper, double Crossing, double LabelsAt, ImmutableArray<ChartPlacedText> Labels)? LayOut(ChartAxisInput axis, AxisSet axes, double length)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(axes);
        if (Resolve(axes, axis.Role) is not { } resolved)
        {
            return null;
        }

        var area = new ChartRect(0, 0, length, length);
        double crossing = GetCrossing(axis, axes);
        double labelsAt = axis.Labels is TickLabelPosition.Low or TickLabelPosition.High
            ? GetSide(axis, axes, area).Side is AxisPosition.Top or AxisPosition.Right ? 1 : 0
            : crossing;
        TickLabelPlan? plan = ChartTagging.IsDrawn(axis) ? GetPlan(axis, area, axes) : null;
        Record(plan);
        TickLabelLine line = axis.IsHorizontal ? new TickLabelLine(AxisPosition.Bottom, length) : new TickLabelLine(AxisPosition.Left, 0);
        return (GetMapper(axis, resolved, area), crossing, labelsAt, plan is null ? [] : _labels.Place(plan, line, area));
    }

    /// <summary>Gets the labels of the values of a radar chart with their places between the middle and the end of a spoke.</summary>
    internal IReadOnlyList<(string Text, double Fraction, double Value)> GetSpokeLabels(ChartAxisInput axis, AxisSet axes)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(axes);
        if (axis.Labels == TickLabelPosition.None || Resolve(axes, axis.Role) is not { Scale: { } scale } resolved)
        {
            return [];
        }

        var mapper = new AxisPositionMapper(resolved, 1, axis.CrossBetween, axis.Options.IsReversed, new DateSerialCalendar(_input.Date1904));
        double[] ticks = mapper.GetTickValues();
        return [.. GetLabeler(axis).GetLabels(ticks, scale).Select((label, i) => (label, mapper.PositionOf(ticks[i]), ticks[i]))];
    }

    /// <summary>Gets the side at which the title of an axis is: that of the axis, also when the labels are at the other one.</summary>
    internal AxisPosition GetTitleSide(ChartAxisInput axis, AxisSet axes, ChartRect inner)
    {
        ArgumentNullException.ThrowIfNull(axis);
        return GetSide(axis with { Labels = TickLabelPosition.NextTo }, axes, inner).Side;
    }

    /// <summary>Gets the side at which the labels of an axis are, and how far inside the plot area the axis runs.</summary>
    internal (AxisPosition Side, double Inside) GetSide(ChartAxisInput axis, AxisSet axes, ChartRect inner)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(axes);
        AxisPosition near = axis.IsHorizontal ? AxisPosition.Bottom : AxisPosition.Left;
        AxisPosition far = axis.IsHorizontal ? AxisPosition.Top : AxisPosition.Right;
        AxisRole crossedRole = GetCrossedRole(axis.Role);
        if (Resolve(axes, crossedRole) is not { } crossed)
        {
            return (axis.Position, 0);
        }

        bool isReversed = crossed.Scale?.IsReversed ?? _input.FindAxis(crossedRole)?.Options.IsReversed ?? false;
        if (axis.Labels is TickLabelPosition.Low or TickLabelPosition.High)
        {
            return ((axis.Labels == TickLabelPosition.High) != isReversed ? far : near, 0);
        }

        double fraction = GetCrossing(axis, axes);
        if (axis.IsHorizontal && _input.Space?.View == ChartView.Above)
        {
            // Every value of a chart seen from above is at the same edge.
            return (near, 0);
        }

        return fraction >= 1 ? (far, 0) : (near, fraction * (axis.IsHorizontal ? inner.Height : inner.Width));
    }

    private static AxisRole GetCrossedRole(AxisRole role)
    {
        return role switch
        {
            AxisRole.PrimaryCategory => AxisRole.PrimaryValue,
            AxisRole.PrimaryValue => AxisRole.PrimaryCategory,
            AxisRole.SecondaryCategory => AxisRole.SecondaryValue,
            _ => AxisRole.SecondaryCategory,
        };
    }

    private TickLabelPlan? GetPlan(ChartAxisInput axis, ChartRect inner, AxisSet axes)
    {
        if (axis.Labels == TickLabelPosition.None || axis.Role == AxisRole.Series || Resolve(axes, axis.Role) is not { } resolved)
        {
            return null;
        }

        AxisPositionMapper mapper = GetMapper(axis, resolved, inner);
        (double along, double across) = axis.IsHorizontal ? (_outer.Width, _outer.Height) : (_outer.Height, _outer.Width);
        double most = _parameters.Layout.MaxCategoryBandFraction * (across + (axis.IsHorizontal ? _overhang : -_overhang));
        if (resolved.Scale is not { } scale)
        {
            most = axis.IsHorizontal && _parameters.Layout.CategoryLabelLengthFraction is > 0 and var fraction ? fraction * across : most;
            double length = axis.IsHorizontal ? inner.Width : inner.Height;
            double fitted = Math.Max(length, (axis.IsHorizontal ? FitSize?.Width : FitSize?.Height) ?? 0);
            return _labels.Measure(axis, mapper, _input.Categories, null, _input.CategoryLevels, along, most, fitScale: length > 0 ? fitted / length : 1);
        }

        double[] ticks = mapper.GetTickValues();
        ValueTickLabeler labeler = GetLabeler(axis);
        (string, string)? ends = ticks.Length > 0 && scale.DisplayUnitDivisor != 1 && axis.IsHorizontal ? (labeler.GetLabel(ticks[0]), labeler.GetLabel(ticks[^1])) : null;
        return _labels.Measure(axis, mapper, labeler.GetLabels(ticks, scale), ticks, [], along, most, ends);
    }

    private void Record(TickLabelPlan? plan)
    {
        if (_trace is null || plan is not { Axis: { Kind: not AxisKind.Value } axis, Fit: { Strategy: not CategoryLabelStrategy.None } fit })
        {
            return;
        }

        _trace.Set(
            ChartDecisionKind.LabelStrategy,
            axis.Role,
            fit.Strategy switch
            {
                CategoryLabelStrategy.Lying => "The labels lie, and break between words.",
                CategoryLabelStrategy.Slanted => "The widest word is wider than the room of a label, and the labels are turned by 45 degrees.",
                CategoryLabelStrategy.Upright => "The room of a label is too small for turning it by 45 degrees, and the labels are upright.",
                CategoryLabelStrategy.Declared => "The file says how the labels are turned.",
                CategoryLabelStrategy.Beside => "The labels lie beside the vertical axis.",
                _ => "The labels follow the rules of the newer kinds of charts.",
            },
            ("step", (int)fit.Strategy),
            ("slot", fit.Slot),
            ("widest", fit.Widest),
            ("lineHeight", fit.LineHeight),
            ("skip", fit.Skip),
            ("rotation", fit.Rotation));
    }

    private AxisPositionMapper GetMapper(ChartAxisInput axis, ResolvedAxis resolved, ChartRect inner)
    {
        return GetMapper(axis.Role, resolved, axis.IsHorizontal ? inner.Width : inner.Height);
    }

    // Whether an axis crosses between two categories is a property of the value axis (SR-CHR-029).
    private AxisPositionMapper GetMapper(AxisRole role, ResolvedAxis resolved, double length)
    {
        AxisRole values = role is AxisRole.PrimaryCategory or AxisRole.PrimaryValue ? AxisRole.PrimaryValue : AxisRole.SecondaryValue;
        ChartAxisInput? axis = _input.FindAxis(role);
        CrossBetween between = (_input.FindAxis(values) ?? axis)?.CrossBetween ?? CrossBetween.Between;
        return new AxisPositionMapper(resolved, length, between, axis?.Options.IsReversed ?? false, new DateSerialCalendar(_input.Date1904))
        {
            First = role == AxisRole.PrimaryCategory ? _input.ExtraCategories.Before : 0,
        };
    }

    private ValueTickLabeler GetLabeler(ChartAxisInput axis)
    {
        if (!_labelers.TryGetValue(axis, out ValueTickLabeler? labeler))
        {
            labeler = new ValueTickLabeler(axis.FormatCode, _input.Date1904);
            _labelers.Add(axis, labeler);
        }

        return labeler;
    }

    private static ResolvedAxis? Resolve(AxisSet axes, AxisRole role)
    {
        return role switch
        {
            AxisRole.PrimaryCategory => axes.PrimaryCategory,
            AxisRole.PrimaryValue => axes.PrimaryValue,
            AxisRole.SecondaryCategory => axes.SecondaryCategory,
            AxisRole.SecondaryValue => axes.SecondaryValue,
            _ => axes.SeriesAxis,
        };
    }

    // Where an axis crosses the other one of its pair, as the share of the length of that one from the left or from below.
    private double GetCrossing(ChartAxisInput axis, AxisSet axes)
    {
        AxisRole role = GetCrossedRole(axis.Role);
        return Resolve(axes, role) is { } crossed
            ? Math.Clamp(GetMapper(role, crossed, 1).CrossingOf(axis.Crosses, axis.CrossesAt), 0, 1)
            : axis.Position is AxisPosition.Top or AxisPosition.Right ? 1 : 0;
    }

    private double GetWidest(IReadOnlyList<string> labels, ChartTextStyle style)
    {
        return CategoryLabelFitter.GetLongest(labels).Select(label => GetWidth(label, style)).DefaultIfEmpty(0).Max();
    }

    private double GetWidth(string label, ChartTextStyle style)
    {
        return _text.MeasureLabel(label, style).TextWidth;
    }

    /// <summary>Gets the height of a line of labels.</summary>
    internal double GetLineHeight(ChartTextStyle style)
    {
        return _text.MeasureLabel("0", style).TextHeight;
    }

    private AxisInput? GetValueAxis(AxisRole role)
    {
        return _input.FindAxis(role) is { } axis
            ? new AxisInput(axis.Options, GetExtent(axis, GetLineHeight(axis.Text), ValueLength ?? (axis.IsHorizontal ? _outer.Width : _outer.Height)), axis.IsDeleted)
            : null;
    }

    private CategoryAxisInput? GetCategoryAxis(AxisRole role, ChartRect inner)
    {
        if (_input.FindAxis(role) is not { } axis)
        {
            return null;
        }

        bool isDate = axis.Kind == AxisKind.Date && !_input.CategoryNumbers.IsEmpty;
        double length = isDate
            ? axis.IsHorizontal ? inner.Width : inner.Height
            : axis.IsHorizontal ? _outer.Width : _outer.Height;
        double extent = GetLineHeight(axis.Text);
        if (isDate && axis.IsHorizontal)
        {
            double[] numbers = [.. _input.CategoryNumbers.ToArray().Where(double.IsFinite)];
            extent = numbers.Length == 0 ? extent : GetWidest([GetLabeler(axis).GetLabel(numbers.Min()), GetLabeler(axis).GetLabel(numbers.Max())], axis.Text);
        }

        CategoryScaleKind kind = isDate ? CategoryScaleKind.Date : axis.Kind == AxisKind.Value ? CategoryScaleKind.Value : CategoryScaleKind.Text;
        return new CategoryAxisInput(new AxisInput(axis.Options, GetExtent(axis, extent, length), axis.IsDeleted), kind, isDate ? _input.CategoryNumbers : default, axis.Role == AxisRole.PrimaryCategory ? _input.ExtraCategories.Before + _input.ExtraCategories.After : 0);
    }

    private AxisExtent GetExtent(ChartAxisInput axis, double labelExtent, double length = 0)
    {
        ValueTickLabeler labeler = GetLabeler(axis);
        return new AxisExtent(length, labelExtent, axis.IsHorizontal, axis.Text.Size)
        {
            LabelWidth = value => GetWidth(labeler.GetLabel(value, axis.Options.DisplayUnitDivisor), axis.Text),
        };
    }

    // A pair of axes that the file does not have scales as if it were deleted.
    private AxisInput GetAutomatic(bool isHorizontal)
    {
        return new AxisInput(AxisScaleOptions.Automatic, new AxisExtent(isHorizontal ? _outer.Width : _outer.Height, 12, isHorizontal, 10), IsDeleted: true);
    }

    private sealed class Bands
    {
        private double _left;
        private double _top;
        private double _right;
        private double _bottom;

        internal void Add(AxisPosition side, double band)
        {
            switch (side)
            {
                case AxisPosition.Left:
                    _left = Math.Max(_left, band);
                    break;
                case AxisPosition.Right:
                    _right = Math.Max(_right, band);
                    break;
                case AxisPosition.Top:
                    _top = Math.Max(_top, band);
                    break;
                default:
                    _bottom = Math.Max(_bottom, band);
                    break;
            }
        }

        internal ChartInsets ToInsets()
        {
            return new ChartInsets(_left, _top, _right, _bottom);
        }
    }
}
