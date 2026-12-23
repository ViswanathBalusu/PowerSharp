// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a radar group says.</summary>
/// <param name="IsFilled">Whether the series are areas.</param>
/// <param name="Spokes">The declared line of the value axis, which is that of all spokes; PowerPoint draws none for an automatic one.</param>
internal sealed record RadarGroupOptions(bool IsFilled, LineProperties? Spokes);

/// <summary>A radar chart: the places of the points and the web behind them.</summary>
internal sealed record PlottedRadar(ImmutableArray<PlottedLine> Series, ImmutableArray<double[]> Fractions, RadarWeb Web, RadarGroupOptions Options);

/// <summary>The places in a radar chart: the spokes run clockwise from the top, and the smallest value is in the middle.</summary>
internal sealed class RadarWeb
{
    // Farther away nothing is seen, and the paths stay in the range of their numbers.
    private const double MaxFraction = 1e4;

    private readonly ChartRect _square;
    private readonly ChartAxisInput? _axis;
    private readonly AxisPositionMapper _values;
    private readonly bool _isLogarithmic;

    private RadarWeb(ChartRect square, int count, ChartAxisInput? axis, ResolvedAxis values, DateSerialCalendar calendar)
    {
        _square = square;
        Count = count;
        _axis = axis;
        _isLogarithmic = values.Scale!.LogBase is not null;
        _values = new AxisPositionMapper(values, 1, CrossBetween.Between, false, calendar);
    }

    /// <summary>Gets the number of spokes.</summary>
    internal int Count { get; }

    /// <summary>Gets the web of a group, or <see langword="null"/> when nothing can be drawn.</summary>
    internal static RadarWeb? Create(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        int count = Math.Max(context.Input.Categories.Length, context.Group.Series.Select(static series => series.Values.Length).DefaultIfEmpty().Max());
        return context.Layout.PlotInner.IsEmpty || count == 0 || context.Layout.Axes?.PrimaryValue is not { Scale: { } scale } values || !(scale.Maximum > scale.Minimum) ? null
            : new RadarWeb(context.Layout.PlotInner, count, context.Input.FindAxis(AxisRole.PrimaryValue), values, new DateSerialCalendar(context.Input.Date1904));
    }

    /// <summary>Gets how far a value is from the middle, of which 1 is the end of the spoke; NaN for one that a logarithmic axis does not have.</summary>
    internal double GetFraction(double value)
    {
        return double.IsNaN(value) || (_isLogarithmic && value <= 0) ? double.NaN : Math.Clamp(_values.PositionOf(value), -MaxFraction, MaxFraction);
    }

    /// <summary>Gets a place on a spoke.</summary>
    internal ChartPlace GetPlace(int spoke, double fraction)
    {
        (double x, double y) = RadarAxisLayout.GetPoint(_square, spoke, Count, fraction);
        return new ChartPlace(x, y);
    }

    /// <summary>Draws the rings, which are the gridlines of the values. Those of the categories are not drawn.</summary>
    internal void DrawRings(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (_axis is null)
        {
            return;
        }

        scene.DrawShapes(shapes =>
        {
            Draw(_axis.MinorGrid, _values.GetMinorMarks(null));
            Draw(_axis.MajorGrid, _values.GetMajorMarks(null));

            void Draw(ChartElementStyle? style, double[] fractions)
            {
                if (style is { IsEmpty: false })
                {
                    shapes.Paint(GetRings(fractions), style with { Fill = null });
                }
            }
        });
    }

    /// <summary>Draws the spokes, each with the tick marks of the value axis.</summary>
    internal void DrawSpokes(ChartScene scene, LineProperties line)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var path = new PathBuilder();
        for (int i = 0; i < Count; i++)
        {
            _ = path.MoveTo(GetPlace(i, 0).ToVector()).LineTo(GetPlace(i, 1).ToVector());
        }

        if (_axis is not null)
        {
            double ascent = scene.Text.GetFont(_axis.Text).Ascent;
            ChartLayoutParameters parameters = scene.Parameters.Layout;
            AddMarks(path, _axis.MajorMark, _values.GetMajorMarks(null), (float)(parameters.MajorTickLengthAscents * ascent));
            AddMarks(path, _axis.MinorMark, _values.GetMinorMarks(null), (float)(parameters.MinorTickLengthAscents * ascent));
        }

        scene.Paint(path.ToPath(), new ChartElementStyle(null, line));
    }

    // The outer side is the one of the value labels, which is the left one of the spoke that points up.
    private void AddMarks(PathBuilder path, TickMark mark, double[] fractions, float length)
    {
        if (mark == TickMark.None)
        {
            return;
        }

        for (int i = 0; i < Count; i++)
        {
            Vector2 middle = GetPlace(i, 0).ToVector();
            Vector2 along = GetPlace(i, 1).ToVector() - middle;
            if (along.LengthSquared() == 0)
            {
                continue;
            }

            Vector2 outside = Vector2.Normalize(new Vector2(along.Y, -along.X)) * length;
            Vector2 from = mark == TickMark.Outside ? Vector2.Zero : -outside;
            Vector2 to = mark == TickMark.Inside ? Vector2.Zero : outside;
            foreach (double fraction in fractions)
            {
                Vector2 place = middle + (along * (float)fraction);
                _ = path.MoveTo(place + from).LineTo(place + to);
            }
        }
    }

    /// <summary>Tells whether the chart shows the value axis.</summary>
    internal bool HasAxis => _axis is { IsDeleted: false };

    private Path GetRings(double[] fractions)
    {
        var path = new PathBuilder();
        foreach (double fraction in fractions.Where(static fraction => fraction > 0))
        {
            _ = path.MoveTo(GetPlace(0, fraction).ToVector());
            for (int i = 1; i < Count; i++)
            {
                _ = path.LineTo(GetPlace(i, fraction).ToVector());
            }

            _ = path.Close();
        }

        return path.ToPath();
    }
}

/// <summary>Draws radar charts (T17.13.01, RR-CHR-110 to RR-CHR-112), as measured in PowerPoint.</summary>
internal sealed class RadarFamilyRenderer : ChartFamilyRenderer
{
    // The middle of a label is so many radii farther out than its point.
    private const double LabelDistance = 0.2;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Web;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        ChartAxis? values = group.Chart?.PlotArea.Axes.FirstOrDefault(axis => axis.Kind == AxisKind.Value && group.AxisIds.Contains(axis.Id));
        return new RadarGroupOptions((group as RadarChartGroup)?.Style == RadarStyle.Filled, values is null ? null : ChartAutomaticFormat.Declared(values.Format).Line);
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        if (RadarWeb.Create(context) is not { } web || context.Group.Options is not RadarGroupOptions options)
        {
            return null;
        }

        ImmutableArray<double[]> fractions = [.. context.Group.Series.Select(series => GetFractions(series, web))];
        return new PlottedRadar([.. context.Group.Series.Select((series, i) => Create(series, fractions[i], web, options.IsFilled))], fractions, web, options);
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        return Layout(context) is PlottedRadar radar ? new Locator(radar, context.Group) : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (geometry is not PlottedRadar radar)
        {
            return;
        }

        // The spokes are behind lines, but before filled series.
        switch (step)
        {
            case ChartDrawStep.Gridlines:
                radar.Web.DrawRings(scene);
                break;
            case ChartDrawStep.Series when radar.Options.IsFilled:
                DrawFilled(scene, radar);
                DrawSpokes(scene, radar);
                break;
            case ChartDrawStep.Series:
                DrawSpokes(scene, radar);
                DrawLines(scene, radar);
                break;
            default:
                break;
        }
    }

    private static double[] GetFractions(PlottedSeries series, RadarWeb web)
    {
        double[] fractions = new double[series.Values.Length];
        for (int i = 0; i < fractions.Length; i++)
        {
            fractions[i] = web.GetFraction(series.Values.Span[i]);
        }

        return fractions;
    }

    private static PlottedLine Create(PlottedSeries series, double[] fractions, RadarWeb web, bool isFilled)
    {
        int count = fractions.Length;
        if (isFilled)
        {
            // A blank is in the middle, unless the outline goes on over it.
            return LineSeriesLayout.Create(series, count, null, false, false, i => web.GetPlace(i, double.IsNaN(fractions[i]) ? 0 : fractions[i]).ToVector());
        }

        // The line comes from the last point, so that it is closed. After a series that ends before the last spoke it is not.
        bool isClosed = count == web.Count && count > 1 && HasPlace(0) && HasPlace(count - 1);
        int[] order = [.. isClosed ? [count - 1] : Array.Empty<int>(), .. Enumerable.Range(0, count)];
        return LineSeriesLayout.Create(series, order.Length, order, false, false, i => HasPlace(i) ? web.GetPlace(i, fractions[i]).ToVector() : new Vector2(float.NaN));

        bool HasPlace(int point)
        {
            return !double.IsNaN(fractions[point]);
        }
    }

    private static void DrawSpokes(ChartScene scene, PlottedRadar radar)
    {
        if (radar.Web.HasAxis && radar.Options.Spokes is { } line)
        {
            radar.Web.DrawSpokes(scene, line);
        }
    }

    // The format of a point changes nothing in an area.
    private static void DrawFilled(ChartScene scene, PlottedRadar radar)
    {
        scene.DrawShapes(shapes =>
        {
            foreach (PlottedLine line in radar.Series.Where(static line => line.Points.Length > 0))
            {
                var path = new PathBuilder();
                _ = path.MoveTo(line.Points[0].Position);
                foreach (LinePoint point in line.Points.AsSpan()[1..])
                {
                    _ = path.LineTo(point.Position);
                }

                shapes.Paint(path.Close().ToPath(), line.Series.Style);
            }
        });
    }

    private static void DrawLines(ChartScene scene, PlottedRadar radar)
    {
        scene.DrawShapes(shapes =>
        {
            for (int i = 0; i < radar.Series.Length; i++)
            {
                PlottedLine line = radar.Series[i];
                LineSeriesLayout.DrawLine(shapes, line);
                var drawn = new HashSet<int>();
                foreach (LinePoint point in line.Points.Where(point => drawn.Add(point.Point)))
                {
                    // The symbols of values beyond the end of the spoke are left out, those of values on the other side of the middle are not.
                    if (radar.Fractions[i][point.Point] <= 1 + 1e-9 && shapes.Formats.Get(line.Series, point.Point).Marker is { } marker)
                    {
                        MarkerGeometry.Draw(shapes, marker, point.Position);
                    }
                }
            }
        });
    }

    private sealed class Locator : ChartPointLocator
    {
        private readonly PlottedRadar _radar;

        internal Locator(PlottedRadar plotted, PlottedGroup group)
        {
            _radar = plotted;
            Shapes = (series, point) => GetAnchor(series, point) is FixedLabelAnchor anchor
                ? ChartPointShape.Around(anchor.Start, plotted.Options.IsFilled ? 0 : (ChartFormatCache.Resolve(group.Series[series], point).Marker?.Size ?? 0) / 2.0, anchor.IsBeyondAxis)
                : null;
        }

        internal override DataLabelAnchor? GetAnchor(int series, int point)
        {
            double[] fractions = _radar.Fractions[series];
            if (point < 0 || point >= fractions.Length || double.IsNaN(fractions[point]))
            {
                return null;
            }

            double fraction = fractions[point];
            return new FixedLabelAnchor(_radar.Web.GetPlace(point, fraction + LabelDistance), _radar.Web.GetPlace(point, fraction), fraction is < 0 or > 1 + 1e-9);
        }
    }
}
