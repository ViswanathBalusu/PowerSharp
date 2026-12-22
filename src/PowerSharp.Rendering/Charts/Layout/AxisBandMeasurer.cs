// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Scales the axes and measures the bands of their labels and titles around the inner plot area (T17.04.03, spec 17 section 6.2.3). The bands are those that
/// were measured in PowerPoint: tick marks make no difference, and an axis that runs through the plot area needs a band only for what reaches out of it.
/// </summary>
internal sealed class AxisBandMeasurer
{
    // Of more labels than this only the longest are measured.
    private const int MaxMeasuredLabels = 256;

    private readonly ChartRenderInput _input;
    private readonly ChartTextMeasurer _text;
    private readonly ChartRenderParameters _parameters;
    private readonly ChartRect _chart;
    private readonly ChartRect _outer;
    private readonly ImmutableArray<ChartAxisInput> _axes;

    internal AxisBandMeasurer(ChartRenderInput input, ChartTextMeasurer text, ChartRect chart, ChartRect outer, ChartRenderParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        _input = input;
        _text = text;
        _chart = chart;
        _outer = outer;
        _parameters = parameters;
        _axes = [.. input.Axes.Where(ChartTagging.IsDrawn)];
    }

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
                    group.Kind is ChartGroupKind.Bar or ChartGroupKind.Bar3D))],
                GetCategoryAxis(AxisRole.PrimaryCategory, inner) ?? new CategoryAxisInput(GetAutomatic(isHorizontal: true)),
                GetValueAxis(AxisRole.PrimaryValue) ?? GetAutomatic(isHorizontal: false),
                GetCategoryAxis(AxisRole.SecondaryCategory, inner),
                GetValueAxis(AxisRole.SecondaryValue),
                _input.FindAxis(AxisRole.Series) is { } depth ? new AxisInput(depth.Options, GetExtent(depth, 0), depth.IsDeleted) : null,
                new DateSerialCalendar(_input.Date1904),
                _input.Groups.Any(static group => group.Kind == ChartGroupKind.Radar)),
            _parameters.AxisScaling);
    }

    /// <summary>Measures the bands around an inner plot area, without the titles, and how far the first and the last label of horizontal axes reach out at its sides.</summary>
    internal (ChartInsets Bands, ChartInsets Ends) Measure(ChartRect inner, AxisSet axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        var bands = new Bands();
        var ends = new Bands();
        foreach (ChartAxisInput axis in _axes)
        {
            if (axis.Labels == TickLabelPosition.None || axis.Role == AxisRole.Series || Resolve(axes, axis.Role) is not { } resolved)
            {
                continue;
            }

            (AxisPosition side, double inside) = GetSide(axis, axes, inner);
            double font = axis.Text.Size;
            if (axis.IsHorizontal)
            {
                (double height, double firstWidth, double lastWidth) = MeasureHorizontal(axis, resolved, inner);
                double band = height + _parameters.Layout.AxisLabelPadding + (_parameters.Layout.HorizontalAxisLabelGapEm * font);
                bands.Add(side, Math.Min(band, MaxBand(axis, _chart.Height)) - inside);
                ends.Add(AxisPosition.Left, firstWidth / 2);
                ends.Add(AxisPosition.Right, lastWidth / 2);
            }
            else
            {
                double width = GetWidest(GetLabels(axis, resolved), axis.Text);
                double band = width + _parameters.Layout.AxisLabelPadding + (_parameters.Layout.VerticalAxisLabelGapEm * font);
                bands.Add(side, Math.Min(band, MaxBand(axis, _chart.Width)) - inside);
                if (resolved.Scale is not null)
                {
                    double half = GetLineHeight(axis.Text) / 2;
                    bands.Add(AxisPosition.Top, half);
                    bands.Add(AxisPosition.Bottom, half);
                }
            }
        }

        return (bands.ToInsets(), ends.ToInsets());
    }

    /// <summary>Gets the side at which the labels and the title of an axis are, and how far inside the plot area the axis runs.</summary>
    internal (AxisPosition Side, double Inside) GetSide(ChartAxisInput axis, AxisSet axes, ChartRect inner)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(axes);
        AxisPosition near = axis.IsHorizontal ? AxisPosition.Bottom : AxisPosition.Left;
        AxisPosition far = axis.IsHorizontal ? AxisPosition.Top : AxisPosition.Right;
        AxisRole crossedRole = axis.Role switch
        {
            AxisRole.PrimaryCategory => AxisRole.PrimaryValue,
            AxisRole.PrimaryValue => AxisRole.PrimaryCategory,
            AxisRole.SecondaryCategory => AxisRole.SecondaryValue,
            _ => AxisRole.SecondaryCategory,
        };
        if (Resolve(axes, crossedRole) is not { } crossed)
        {
            return (axis.Position, 0);
        }

        bool isReversed = crossed.Scale?.IsReversed ?? _input.FindAxis(crossedRole)?.Options.IsReversed ?? false;
        if (axis.Labels is TickLabelPosition.Low or TickLabelPosition.High)
        {
            return ((axis.Labels == TickLabelPosition.High) != isReversed ? far : near, 0);
        }

        double fraction = Math.Clamp(GetCrossing(axis, crossed, crossedRole, isReversed), 0, 1);
        return fraction >= 1 ? (far, 0) : (near, fraction * (axis.IsHorizontal ? inner.Height : inner.Width));
    }

    /// <summary>Gets the texts of the labels of an axis.</summary>
    internal IReadOnlyList<string> GetLabels(ChartAxisInput axis, ResolvedAxis resolved)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(resolved);
        if (resolved.Scale is not { } scale)
        {
            return _input.Categories;
        }

        double[] ticks = scale switch
        {
            { BaseTimeUnit: not null } => DateAxisScaler.MajorTicks(scale, new DateSerialCalendar(_input.Date1904)),
            { LogBase: not null } => LogAxisScaler.MajorTicks(scale),
            _ => NiceNumbers.Ticks(scale.Minimum, scale.Maximum, scale.MajorUnit),
        };
        var code = NumberFormatCode.Parse(axis.FormatCode);
        return Array.ConvertAll(ticks, tick => FormatTick(tick, scale.DisplayUnitDivisor, code));
    }

    private static string FormatTick(double tick, double divisor, NumberFormatCode code)
    {
        return NumberFormatter.Format(DisplayUnitDivisors.LabelValue(tick, divisor), code, NumberFormatContext.Default).Text;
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

    /// <summary>Gets where an axis crosses another one, as the share of the length of that one from the left or from below.</summary>
    private double GetCrossing(ChartAxisInput axis, ResolvedAxis crossed, AxisRole crossedRole, bool isReversed)
    {
        if (crossed.Scale is not { } scale)
        {
            if (crossed.Count == 0)
            {
                return isReversed ? 1 : 0;
            }

            // Whether the axis crosses between two categories is a property of the value axis (SR-CHR-029).
            CrossBetween between = (axis.Kind == AxisKind.Value ? axis : _input.FindAxis(crossedRole))?.CrossBetween ?? CrossBetween.Between;
            return new CategoryAxisMapper(crossed.Count, 1, between, isReversed).PositionOf(AxisCrossing.OnCategories(axis.Crosses, axis.CrossesAt, crossed.Count));
        }

        double value = AxisCrossing.OnValues(axis.Crosses, axis.CrossesAt, scale);
        double fraction = scale.LogBase is null
            ? (value - scale.Minimum) / (scale.Maximum - scale.Minimum)
            : Math.Log(value / scale.Minimum) / Math.Log(scale.Maximum / scale.Minimum);
        fraction = double.IsFinite(fraction) ? fraction : 0;
        return isReversed ? 1 - fraction : fraction;
    }

    // The labels of a horizontal axis, wrapped in their slots; first and last reach over the ends when the axis has values.
    private (double Height, double First, double Last) MeasureHorizontal(ChartAxisInput axis, ResolvedAxis resolved, ChartRect inner)
    {
        IReadOnlyList<string> labels = GetLabels(axis, resolved);
        if (labels.Count == 0)
        {
            return default;
        }

        if (resolved.Scale is not null)
        {
            return (GetLineHeight(axis.Text), GetWidth(labels[0], axis.Text), GetWidth(labels[^1], axis.Text));
        }

        double line = GetLineHeight(axis.Text);
        double slot = Math.Max((inner.Width / labels.Count) - _parameters.Layout.TickLabelGap, 1);
        double height = line;
        foreach (string label in GetLongest(labels))
        {
            ChartTextBlock block = _text.MeasureLabel(label, axis.Text);
            if (block.TextWidth > slot)
            {
                block = _text.Measure(block.Input, slot, rotationDegrees: 0);
            }

            height = Math.Max(height, Math.Min(block.TextHeight, line * _parameters.Layout.MaxCategoryLabelLines));
        }

        // The labels of categories stand under their ticks when the value axis crosses at one of them, as with areas.
        AxisRole valueRole = axis.Role == AxisRole.PrimaryCategory ? AxisRole.PrimaryValue : AxisRole.SecondaryValue;
        return _input.FindAxis(valueRole)?.CrossBetween == CrossBetween.MidpointOfCategory
            ? (height, Math.Min(GetWidth(labels[0], axis.Text), slot), Math.Min(GetWidth(labels[^1], axis.Text), slot))
            : (height, 0, 0);
    }

    private double MaxBand(ChartAxisInput axis, double length)
    {
        return axis.Kind == AxisKind.Value ? double.PositiveInfinity : _parameters.Layout.MaxCategoryBandFraction * length;
    }

    private double GetWidest(IReadOnlyList<string> labels, ChartTextStyle style)
    {
        return GetLongest(labels).Select(label => GetWidth(label, style)).DefaultIfEmpty(0).Max();
    }

    private static IEnumerable<string> GetLongest(IReadOnlyList<string> labels)
    {
        IEnumerable<string> distinct = labels.Distinct(StringComparer.Ordinal);
        return labels.Count <= MaxMeasuredLabels ? distinct : distinct.OrderByDescending(static label => label.Length).Take(MaxMeasuredLabels);
    }

    private double GetWidth(string label, ChartTextStyle style)
    {
        return _text.MeasureLabel(label, style).TextWidth;
    }

    private double GetLineHeight(ChartTextStyle style)
    {
        return _text.MeasureLabel("0", style).TextHeight;
    }

    private AxisInput? GetValueAxis(AxisRole role)
    {
        return _input.FindAxis(role) is { } axis
            ? new AxisInput(axis.Options, GetExtent(axis, GetLineHeight(axis.Text), axis.IsHorizontal ? _outer.Width : _outer.Height), axis.IsDeleted)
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
            var code = NumberFormatCode.Parse(axis.FormatCode);
            double[] numbers = [.. _input.CategoryNumbers.ToArray().Where(double.IsFinite)];
            extent = numbers.Length == 0 ? extent : GetWidest([FormatTick(numbers.Min(), 1, code), FormatTick(numbers.Max(), 1, code)], axis.Text);
        }

        CategoryScaleKind kind = isDate ? CategoryScaleKind.Date : axis.Kind == AxisKind.Value ? CategoryScaleKind.Value : CategoryScaleKind.Text;
        return new CategoryAxisInput(new AxisInput(axis.Options, GetExtent(axis, extent, length), axis.IsDeleted), kind, isDate ? _input.CategoryNumbers : default);
    }

    private AxisExtent GetExtent(ChartAxisInput axis, double labelExtent, double length = 0)
    {
        var code = NumberFormatCode.Parse(axis.FormatCode);
        return new AxisExtent(length, labelExtent, axis.IsHorizontal, axis.Text.Size)
        {
            LabelWidth = value => GetWidth(FormatTick(value, axis.Options.DisplayUnitDivisor, code), axis.Text),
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
