// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a bubble group says.</summary>
/// <param name="Scale">The scale of the bubbles, of which 1 is 100 percent.</param>
/// <param name="ShowsNegative">Whether bubbles with a negative size are drawn.</param>
/// <param name="IsWidth">Whether a size is the diameter instead of the area.</param>
/// <param name="AreSpheres">Whether all bubbles are spheres.</param>
internal sealed record BubbleGroupOptions(double Scale, bool ShowsNegative, bool IsWidth, bool AreSpheres);

/// <summary>A bubble.</summary>
/// <param name="Point">The index of the point.</param>
/// <param name="Position">The middle.</param>
/// <param name="Diameter">The diameter.</param>
/// <param name="IsNegative">Whether the size is negative.</param>
internal readonly record struct PlottedBubble(int Point, Vector2 Position, double Diameter, bool IsNegative);

/// <summary>Draws bubble charts (T17.13.03, FR-CHR-128, RR-CHR-140 to RR-CHR-142), as measured in PowerPoint.</summary>
internal sealed class BubbleFamilyRenderer : ChartFamilyRenderer
{
    // The label of a bubble is farther away from it than that of a symbol by half of the usual symbol.
    private const double LabelDistance = 2.5;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override object? TakeGroup(ChartGroup group)
    {
        return group is BubbleChartGroup bubbles
            ? new BubbleGroupOptions(Math.Clamp(bubbles.BubbleScale, 0, 300) / 100.0, bubbles.ShowNegativeBubbles, bubbles.SizeRepresents == BubbleSizeRepresents.Width, bubbles.Bubble3D)
            : null;
    }

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return series.Bubble3D;
    }

    /// <summary>Gets the diameter of the largest bubble of a group.</summary>
    /// <param name="chart">The area of the chart.</param>
    /// <param name="scale">The scale, of which 1 is 100 percent.</param>
    /// <param name="parameters">The parameters.</param>
    internal static double GetLargestDiameter(ChartRect chart, double scale, ChartGeometryParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return Math.Max(0, Math.Min(chart.Width, chart.Height) - parameters.BubbleMargin) * scale / (scale + parameters.BubbleScaleOffset);
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.Options is not BubbleGroupOptions options || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        // The largest bubble of all series has the full size.
        double largest = 0;
        foreach (PlottedSeries series in context.Group.Series)
        {
            foreach (double size in series.Sizes.Span)
            {
                largest = IsDrawn(size, options) ? Math.Max(largest, Math.Abs(size)) : largest;
            }
        }

        double diameter = GetLargestDiameter(context.Layout.Area, options.Scale, context.Parameters.Geometry);
        return context.Group.Series.Select(series => Create(series, axes, options, largest, diameter)).ToImmutableArray();
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        if (Layout(context) is not ImmutableArray<ImmutableArray<PlottedBubble>> bubbles || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        Dictionary<int, double>[] radii = [.. bubbles.Select(static series => series.ToDictionary(static bubble => bubble.Point, static bubble => bubble.Diameter / 2))];
        (double, double)[][] ends = BarStacking.Stack([.. context.Group.Series.Select(static series => series.Values)], Axes.AxisStacking.None, 0);
        return AxisPointLocator.OfPoints(context.Group, axes, ends, [.. context.Group.Series.Select(ScatterFamilyRenderer.GetX)], (series, point) => radii[series].TryGetValue(point, out double radius) ? radius + LabelDistance : double.NaN, (series, point) => radii[series].GetValueOrDefault(point));
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(group);
        if (step != ChartDrawStep.Series || geometry is not ImmutableArray<ImmutableArray<PlottedBubble>> bubbles)
        {
            return;
        }

        bool areSpheres = group.Options is BubbleGroupOptions { AreSpheres: true };
        scene.DrawShapes(shapes =>
        {
            for (int i = 0; i < bubbles.Length; i++)
            {
                PlottedSeries series = group.Series[i];
                foreach (PlottedBubble bubble in bubbles[i])
                {
                    shapes.CancellationToken.ThrowIfCancellationRequested();
                    ChartElementStyle style = shapes.Formats.Get(series, bubble.Point).Style;
                    style = bubble.IsNegative ? BarDecorations.Invert(style, series, bubble.Point) : style;
                    style = areSpheres || series.Options is true ? AsSphere(style) : style;
                    MarkerGeometry.Draw(shapes, new PlottedMarker(MarkerSymbol.Circle, 0, style), bubble.Position, (float)bubble.Diameter);
                }
            }
        });
    }

    /// <summary>Shades a solid fill as a sphere with the light from above, an approximation of what PowerPoint renders.</summary>
    internal static ChartElementStyle AsSphere(ChartElementStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.Fill is not SolidFill { Color: { } color })
        {
            return style;
        }

        GradientStop[] stops =
        [
            Stop(0, ColorTransform.LuminanceModulation(Ratio.FromPercent(60)), ColorTransform.LuminanceOffset(Ratio.FromPercent(40))),
            Stop(45),
            Stop(100, ColorTransform.LuminanceModulation(Ratio.FromPercent(35))),
        ];
        var shading = new PathShading(PathShadeKind.Circle, new RelativeRect(Ratio.FromPercent(43), Ratio.FromPercent(33), Ratio.FromPercent(57), Ratio.FromPercent(67)));
        return style with { Fill = new GradientFill(stops, shading, null, TileFlip.None, true) };

        GradientStop Stop(int percent, params ColorTransform[] transforms)
        {
            return new GradientStop(Ratio.FromPercent(percent), transforms.Length == 0 ? color : color.WithTransforms([.. color.Transforms, .. transforms]));
        }
    }

    private static bool IsDrawn(double size, BubbleGroupOptions options)
    {
        return size > 0 || (size < 0 && options.ShowsNegative);
    }

    private static ImmutableArray<PlottedBubble> Create(PlottedSeries series, GroupAxes axes, BubbleGroupOptions options, double largest, double diameter)
    {
        ReadOnlySpan<double> x = ScatterFamilyRenderer.GetX(series).Span;
        ReadOnlySpan<double> values = series.Values.Span;
        ReadOnlySpan<double> sizes = series.Sizes.Span;
        ImmutableArray<PlottedBubble>.Builder bubbles = ImmutableArray.CreateBuilder<PlottedBubble>();
        for (int i = 0; i < values.Length && i < sizes.Length; i++)
        {
            Vector2 position = axes.ToPoint(axes.XAt(i < x.Length ? x[i] : double.NaN, i), axes.ValueAt(values[i]));
            double share = Math.Abs(sizes[i]) / largest;
            double size = diameter * (options.IsWidth ? share : Math.Sqrt(share));
            if (IsDrawn(sizes[i], options) && size > 0 && !float.IsNaN(position.X) && !float.IsNaN(position.Y))
            {
                bubbles.Add(new PlottedBubble(i, position, size, sizes[i] < 0));
            }
        }

        return bubbles.ToImmutable();
    }
}
