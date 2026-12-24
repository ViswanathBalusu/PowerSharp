// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>Where the boxes of a group are across: the boxes of a category share the slot, with a tenth of a box between two of them, as measured in PowerPoint.</summary>
internal readonly record struct BoxCluster
{
    private const double Gap = 0.1;

    internal BoxCluster(double slot, int series, int gapWidth)
    {
        double cluster = slot / (1 + (Math.Clamp(gapWidth, 0, 500) / 100.0));
        Start = -cluster / 2;
        Width = series == 1 ? cluster : cluster / ((series * (1 + Gap)) - (Gap / 2));
        Step = Width * (1 + Gap);
    }

    internal double Start { get; }

    internal double Width { get; }

    internal double Step { get; }
}

/// <summary>What is drawn of a series of a box plot.</summary>
/// <param name="Series">The series.</param>
/// <param name="Boxes">The boxes.</param>
/// <param name="Lines">The whiskers, their ends and the medians.</param>
/// <param name="Crosses">The symbols of the means.</param>
/// <param name="Dots">The inner points and the outliers.</param>
/// <param name="MeanLine">The line that joins the means.</param>
internal sealed record PlottedBoxes(PlottedSeries Series, ImmutableArray<(int Category, Path Path)> Boxes, Path Lines, Path Crosses, Path Dots, Path MeanLine);

/// <summary>Draws box plots (T17.20.05, spec 17 section 6.11.4).</summary>
internal sealed class BoxWhiskerFamilyRenderer : ChartFamilyRenderer
{
    // Measured in PowerPoint: the lines at the ends of the whiskers have this share of the width of the box, and the symbols these half sizes in points.
    private const double CapShare = 0.3;
    private const float CrossRadius = 3;
    private const float DotRadius = 1.5f;

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group is not { Series: { IsEmpty: false } series, Options: ExtendedGapOptions options } || GroupAxes.Create(context) is not { } axes)
        {
            return null;
        }

        var cluster = new BoxCluster(axes.SlotLength, series.Length, options.GapWidth);
        ImmutableArray<PlottedBoxes>.Builder result = ImmutableArray.CreateBuilder<PlottedBoxes>(series.Length);
        for (int i = 0; i < series.Length; i++)
        {
            result.Add(Create(series[i], (BoxSeriesOptions)series[i].Options!, axes, cluster.Start + (i * cluster.Step), cluster.Width));
        }

        return result.ToImmutable();
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Group is { Series: { IsEmpty: false } series, Options: ExtendedGapOptions options } && GroupAxes.Create(context) is { } axes
            ? new BoxLocator(series, axes, new BoxCluster(axes.SlotLength, series.Length, options.GapWidth))
            : null;
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step != ChartDrawStep.Series || geometry is not ImmutableArray<PlottedBoxes> series)
        {
            return;
        }

        scene.DrawShapes(shapes =>
        {
            foreach (PlottedBoxes item in series)
            {
                scene.CancellationToken.ThrowIfCancellationRequested();
                ChartElementStyle style = item.Series.Style;
                foreach ((int category, Path path) in item.Boxes)
                {
                    shapes.Paint(path, shapes.Formats.Get(item.Series, category).Style);
                }

                ChartElementStyle line = style with { Fill = null };
                Paint(item.Lines, line);
                Paint(item.MeanLine, line);
                Paint(item.Crosses, line);
                Paint(item.Dots, style with { Fill = style.Line?.Fill is { } color and not NoFill ? color : style.Fill, Line = null, Overlay = null });
            }

            void Paint(Path path, ChartElementStyle format)
            {
                if (!path.IsEmpty)
                {
                    shapes.Paint(path, format);
                }
            }
        });
    }

    private static PlottedBoxes Create(PlottedSeries series, BoxSeriesOptions options, GroupAxes axes, double start, double width)
    {
        ImmutableArray<(int, Path)>.Builder boxes = ImmutableArray.CreateBuilder<(int, Path)>();
        (PathBuilder lines, PathBuilder crosses, PathBuilder dots, PathBuilder means) = (new(), new(), new(), new());
        bool isFirst = true;
        for (int i = 0; i < options.Boxes.Length; i++)
        {
            if (options.Boxes[i] is not { } box)
            {
                continue;
            }

            (double left, double middle, double right) = (axes.CategoryAt(i, start), axes.CategoryAt(i, start + (width / 2)), axes.CategoryAt(i, start + width));
            double cap = width * CapShare / 2;
            boxes.Add((i, ChartAreaLayout.GetOutline(axes.ToRect(left, right, axes.ValueAt(box.LowerQuartile), axes.ValueAt(box.UpperQuartile)))));
            Line(left, box.Median, right, box.Median);
            Line(middle, box.LowerQuartile, middle, box.LowerWhisker);
            Line(middle, box.UpperQuartile, middle, box.UpperWhisker);
            Line(middle - cap, box.LowerWhisker, middle + cap, box.LowerWhisker);
            Line(middle - cap, box.UpperWhisker, middle + cap, box.UpperWhisker);
            Vector2 mean = axes.ToPoint(middle, axes.ValueAt(box.Mean));
            if (options.ShowsMeans)
            {
                _ = crosses.MoveTo(mean + new Vector2(-CrossRadius)).LineTo(mean + new Vector2(CrossRadius))
                    .MoveTo(mean + new Vector2(-CrossRadius, CrossRadius)).LineTo(mean + new Vector2(CrossRadius, -CrossRadius));
            }

            if (options.ShowsMeanLine)
            {
                _ = isFirst ? means.MoveTo(mean) : means.LineTo(mean);
                isFirst = false;
            }

            foreach (double value in options.ShowsInnerPoints ? box.InnerPoints : [])
            {
                Dot(middle, value);
            }

            foreach (double value in options.ShowsOutliers ? box.Outliers : [])
            {
                Dot(middle, value);
            }
        }

        return new PlottedBoxes(series, boxes.ToImmutable(), lines.ToPath(), crosses.ToPath(), dots.ToPath(), means.ToPath());

        void Line(double x1, double value1, double x2, double value2)
        {
            _ = lines.MoveTo(axes.ToPoint(x1, axes.ValueAt(value1))).LineTo(axes.ToPoint(x2, axes.ValueAt(value2)));
        }

        void Dot(double x, double value)
        {
            Vector2 center = axes.ToPoint(x, axes.ValueAt(value));
            _ = dots.MoveTo(center + new Vector2(DotRadius, 0)).ArcTo(center, new Vector2(DotRadius), 0, 0, MathF.Tau).Close();
        }
    }

    /// <summary>A label that begins beside a place, whatever its width.</summary>
    /// <param name="Point">The place.</param>
    private sealed record BesideLabelAnchor(ChartPlace Point) : DataLabelAnchor(false)
    {
        internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
        {
            return new ChartPlace(Point.X + ((width - DataLabelPlacer.SidePadding) / 2), Point.Y);
        }

        internal override ChartPlace GetLeaderStart(ChartRect box)
        {
            return Point;
        }
    }

    private sealed class BoxLocator(ImmutableArray<PlottedSeries> series, GroupAxes axes, BoxCluster cluster) : ChartPointLocator
    {
        internal override DataLabelAnchor? GetAnchor(int index, int point)
        {
            ImmutableArray<BoxMark> marks = ((BoxSeriesOptions)series[index].Options!).Marks;
            if ((uint)point >= (uint)marks.Length)
            {
                return null;
            }

            BoxMark mark = marks[point];
            double beside = mark.Kind switch { BoxMarkKind.Box => 0.5, BoxMarkKind.Whisker => CapShare / 2, _ => 0 };
            Vector2 place = axes.ToPoint(axes.CategoryAt(mark.Category, cluster.Start + (index * cluster.Step) + (cluster.Width * (0.5 + beside))), axes.ValueAt(mark.Value));
            return new BesideLabelAnchor(new ChartPlace(place.X, place.Y));
        }
    }
}
