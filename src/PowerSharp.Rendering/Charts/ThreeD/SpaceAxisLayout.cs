// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>The labels of the axes of a 3D chart, and where their titles go.</summary>
/// <param name="Space">The scene with the lines of the axes.</param>
/// <param name="Labels">The labels.</param>
/// <param name="Bands">The room that the labels need around the plot area.</param>
/// <param name="Sides">The side of each axis, and the middle of its edge.</param>
internal sealed record PlacedSpaceAxes(ChartSpace Space, ImmutableArray<ChartPlacedText> Labels, ChartInsets Bands, IReadOnlyDictionary<AxisRole, (AxisPosition Side, ChartPlace Middle)> Sides);

/// <summary>
/// Places the axes of a 3D chart on the edges of its box (T17.14.05, RR-CHR-156). Texts stay upright. The rules were measured in PowerPoint: vertical axes stand
/// at the edge that is farthest from the middle, and the others lie on the lower one of two edges.
/// </summary>
internal sealed class SpaceAxisLayout
{
    // A label is under its edge as long as that is not steeper than this, and beside it otherwise.
    private const double MaxSlope = 0.625;
    private const double SideGapEm = 0.64;

    // The room of labels, beyond their own width or height.
    private const double BesideBandEm = 1.07;
    private const double BelowBandEm = 0.8;

    // Seen from above, the axis of the values has no length. At every size of chart and font it has room for so many steps of its unit, times half the sum of
    // the intervals and the series as a share of the categories. The measured cases, with 3 series and 4 to 7 categories, need between 7.5 and 7.7.
    private const double AboveIntervals = 7.6;

    // A chart from above that needs more than this share of the width has the labels of its values outside of its area.
    private const double MaxAboveWidth = 0.95;
    private const double AboveLabelBandEm = 1.02;
    private const double SideGapSlopeEm = 0.44;
    private readonly ChartRenderInput _input;
    private readonly AxisBandMeasurer _axes;
    private readonly AxisSet _scales;
    private readonly ChartSpace _space;
    private readonly ChartTextMeasurer _text;
    private readonly ChartLayoutParameters _parameters;
    private readonly double _middleX;
    private double _beside;
    private readonly List<(Path, ChartElementStyle)> _grids = [];
    private readonly List<(Path, ChartElementStyle)> _back = [];
    private readonly List<(Path, ChartElementStyle)> _front = [];
    private readonly List<ChartPlacedText> _labels = [];
    private readonly Dictionary<AxisRole, (AxisPosition, ChartPlace)> _sides = [];
    private readonly Dictionary<AxisRole, (ChartPlace, ChartPlace)> _lines = [];

    private SpaceAxisLayout(ChartRenderInput input, AxisBandMeasurer axes, AxisSet scales, ChartSpace space, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        (_input, _axes, _scales, _space, _text, _parameters) = (input, axes, scales, space, text, parameters);
        _middleX = At(space.Box.Width / 2, space.Box.Height / 2, space.Box.Depth / 2).X;
    }

    /// <summary>Gets the length of the axis of values in the picture, which decides about its unit.</summary>
    /// <param name="input">The chart.</param>
    /// <param name="space">The scene.</param>
    /// <param name="getLineHeight">Gets the height of a line of labels.</param>
    /// <param name="reservedLines">How many lines of the length are not for steps.</param>
    /// <param name="categories">The number of categories.</param>
    internal static double GetValueLength(ChartRenderInput input, ChartSpace space, Func<ChartTextStyle, double> getLineHeight, int reservedLines, int categories)
    {
        ArgumentNullException.ThrowIfNull(getLineHeight);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(space);
        if (space.Projection.View == ChartView.Above)
        {
            return input.FindAxis(AxisRole.PrimaryValue) is { } values ? getLineHeight(values.Text) * ((AboveIntervals * GetAboveShare(space, categories)) + reservedLines) : 0;
        }

        bool isLying = input.FindAxis(AxisRole.PrimaryValue)?.IsHorizontal == true;
        double z = GetEdge(space, isLying, 0);
        return space.GetLength(new ScenePoint(0, 0, z), isLying ? new ScenePoint(space.Box.Width, 0, z) : new ScenePoint(0, space.Box.Height, z));
    }

    private static double GetAboveShare(ChartSpace space, int categories)
    {
        double slots = Math.Max(1, categories);
        double used = space.HasRowsAtEnds ? Math.Max(1, slots - 1) : slots;
        return (used + space.Rows) / 2 / slots;
    }

    /// <summary>Places the axes of a scene.</summary>
    /// <param name="input">The chart.</param>
    /// <param name="axes">What scales and measures the axes.</param>
    /// <param name="scales">The scales.</param>
    /// <param name="space">The scene.</param>
    /// <param name="plot">The inner plot area.</param>
    /// <param name="taken">The bands that the area leaves free.</param>
    /// <param name="text">What measures the texts.</param>
    /// <param name="parameters">The settings.</param>
    internal static PlacedSpaceAxes Place(ChartRenderInput input, AxisBandMeasurer axes, AxisSet scales, ChartSpace space, ChartRect plot, ChartInsets taken, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(space);
        var layout = new SpaceAxisLayout(input, axes, scales, space, text, parameters);
        (ChartInsets bands, _) = axes.Measure(plot, scales);
        ChartInsets besides = default;
        foreach (ChartAxisInput axis in input.Axes.Where(static axis => axis.Role is AxisRole.PrimaryCategory or AxisRole.PrimaryValue))
        {
            layout._beside = 0;
            layout.AddAxis(axis);
            if (!layout._sides.TryGetValue(axis.Role, out (AxisPosition Side, ChartPlace Middle) place))
            {
                continue;
            }

            if (!axis.IsHorizontal && place.Side == AxisPosition.Right)
            {
                // Measured: at the right, PowerPoint keeps no room for the labels of a vertical axis.
                bands = bands with { Left = 0, Right = 0 };
            }
            else if (layout._beside > 0)
            {
                // The labels of a steep axis are beside it, and nothing is below.
                besides = place.Middle.X < layout._middleX ? besides with { Left = layout._beside } : besides with { Right = layout._beside };
                bands = bands with { Top = 0, Bottom = 0 };
            }
        }

        if (input.FindAxis(AxisRole.Series) is { } series)
        {
            (double band, bool isBelow) = layout.AddSeriesAxis(series);
            bands = isBelow ? bands with { Bottom = Math.Max(bands.Bottom, band) }
                : layout._sides[AxisRole.Series].Item1 == AxisPosition.Left ? bands with { Left = Math.Max(bands.Left, band) }
                : bands with { Right = Math.Max(bands.Right, band) };
        }

        bands = bands with { Left = Math.Max(bands.Left, besides.Left), Right = Math.Max(bands.Right, besides.Right) };

        if (space.Projection.View == ChartView.Above && bands.Left > 0 && input.FindAxis(AxisRole.PrimaryValue) is { } values)
        {
            // Whatever bands the area was made for, it is compared as if all the labels were beside it.
            double width = plot.Width + taken.Left + taken.Right - bands.Left - bands.Right;
            double height = plot.Height + taken.Top + taken.Bottom - bands.Top - bands.Bottom;
            if (space.Box.Width * height > MaxAboveWidth * width * space.Box.Depth)
            {
                bands = bands with { Left = 0, Bottom = bands.Bottom + (AboveLabelBandEm * values.Text.Size) };
            }
        }

        return new PlacedSpaceAxes(space with { BackLines = [.. layout._grids.Concat(layout._back).Select(Thin)], FrontLines = [.. layout._front.Select(Thin)], AxisLines = layout._lines }, [.. layout._labels], bands, layout._sides);
    }

    private static (Path, ChartElementStyle) Thin((Path Path, ChartElementStyle Style) line)
    {
        return (line.Path, SpaceLine.Get(line.Style));
    }

    private void AddAxis(ChartAxisInput axis)
    {
        SceneBox box = _space.Box;
        (double farX, double farZ) = (_space.SideX, _space.BackZ);
        double size = axis.IsHorizontal ? box.Width : box.Height;
        double crossed = axis.IsHorizontal ? box.Height : box.Width;
        double length = Math.Max(1e-3, axis.IsHorizontal ? _space.GetLength(default, new ScenePoint(size, 0, 0)) : _space.GetLength(default, new ScenePoint(0, size, 0)));
        if (_axes.LayOut(axis, _scales, length) is not { } plan)
        {
            return;
        }

        double line = plan.Crossing * crossed;
        double labelLine = plan.LabelsAt * crossed;
        ScenePoint lineSlab = GetSlab(axis.IsHorizontal, line);
        ScenePoint labelSlab = GetSlab(axis.IsHorizontal, labelLine);
        double lineZ = GetEdge(_space, axis.IsHorizontal, line);
        double labelZ = GetEdge(_space, axis.IsHorizontal, labelLine);
        ScenePoint On(double at, double across, double z)
        {
            return axis.IsHorizontal ? new ScenePoint(at, across, z) : new ScenePoint(across, at, z);
        }

        if (axis.MinorGrid is { IsEmpty: false } minor)
        {
            AddGrid(plan.Mapper.GetMinorMarks(axis.MarkSkip), minor);
        }

        if (axis.MajorGrid is { IsEmpty: false } major)
        {
            AddGrid(plan.Mapper.GetMajorMarks(axis.MarkSkip), major);
        }

        (ChartPlace start, ChartPlace end) = (Project(On(0, labelLine, labelZ) + labelSlab), Project(On(size, labelLine, labelZ) + labelSlab));
        bool isAbove = axis.IsHorizontal && (plan.LabelsAt >= 1 || IsReversed(AxisRole.PrimaryValue, axis));
        _sides[axis.Role] = GetSide(axis.IsHorizontal ? isAbove ? AxisPosition.Top : AxisPosition.Bottom : start.X + end.X <= 2 * _middleX ? AxisPosition.Left : AxisPosition.Right, start, end);
        if (!ChartTagging.IsDrawn(axis) || (axis.IsHorizontal && !_space.HasFloor))
        {
            return;
        }

        if (!axis.Style.IsEmpty)
        {
            ChartElementStyle style = axis.Style with { Fill = null };
            _lines[axis.Role] = (Project(On(0, line, lineZ) + lineSlab), Project(On(size, line, lineZ) + lineSlab));
            var front = new PathBuilder();
            var back = new PathBuilder();
            if (axis.Kind == AxisKind.Value)
            {
                AddLine(front, On(0, line, lineZ) + lineSlab, On(size, line, lineZ) + lineSlab);
            }
            else
            {
                // The axis of the categories is the outline of the plane where the values cross it.
                double nearZ = box.Depth - farZ;
                (double farEnd, double nearEnd) = axis.IsHorizontal ? (farX, size - farX) : (0, size);
                AddLine(front, On(0, line, nearZ) + lineSlab, On(size, line, nearZ) + lineSlab);
                AddLine(back, On(0, line, farZ), On(size, line, farZ));
                if (axis.IsHorizontal)
                {
                    AddLine(front, On(nearEnd, line, 0) + lineSlab, On(nearEnd, line, box.Depth) + lineSlab);
                    AddLine(back, On(farEnd, line, 0), On(farEnd, line, box.Depth));
                    if (plan.Crossing is > 0 and < 1 && !axis.Options.IsReversed)
                    {
                        // The least value has a line too.
                        double least = IsReversed(AxisRole.PrimaryValue, axis) ? crossed : 0;
                        double leastZ = GetEdge(_space, isLying: true, least);
                        AddLine(leastZ == nearZ ? front : back, On(0, least, leastZ), On(size, least, leastZ));
                    }
                }
            }

            // Marks point to the labels.
            bool isUpright = !axis.IsHorizontal || !IsFlat(start, end);
            double away = isUpright ? Project(On(size / 2, line, lineZ)).X <= _middleX ? -1 : 1 : isAbove ? -1 : 1;
            Vector2 direction = isUpright ? new Vector2((float)away, 0) : new Vector2(0, (float)away);
            double ascent = _text.GetFont(axis.Text).Ascent;
            AddMarks(front, axis.MajorMark, ascent * _parameters.MajorTickLengthAscents, plan.Mapper.GetMajorMarks(axis.MarkSkip), direction, at => On(at / length * size, line, lineZ) + lineSlab);
            AddMarks(front, axis.MinorMark, ascent * _parameters.MinorTickLengthAscents, plan.Mapper.GetMinorMarks(axis.MarkSkip), direction, at => On(at / length * size, line, lineZ) + lineSlab);
            _back.Add((back.ToPath(), style));
            _front.Add((front.ToPath(), style));
        }

        bool isBeside = axis.IsHorizontal && !IsFlat(start, end);
        foreach (ChartPlacedText label in plan.Labels)
        {
            _beside = isBeside ? Math.Max(_beside, label.Bounds.Width + (BesideBandEm * axis.Text.Size)) : 0;
            ChartRect flat = label.Bounds;
            double at = Math.Clamp(axis.IsHorizontal ? flat.CenterX : length - flat.CenterY, 0, length);
            ChartPlace anchor = Project(On(at / length * size, labelLine, labelZ) + labelSlab);
            _labels.Add(label with
            {
                Bounds = axis.IsHorizontal
                    ? PlaceLying(anchor, flat, axis.Text.Size, flat.Y - length, start, end, isAbove)
                    : new ChartRect(anchor.X <= _middleX ? anchor.X + flat.X : anchor.X - flat.Right, anchor.Y - (flat.Height / 2), flat.Width, flat.Height),
            });
        }

        void AddGrid(double[] marks, ChartElementStyle style)
        {
            var path = new PathBuilder();
            foreach (double mark in marks)
            {
                double at = Math.Clamp(mark / length, 0, 1) * size;
                ScenePoint[] points = axis.IsHorizontal
                    ? [new(at, 0, _space.HasFloor ? box.Depth - farZ : farZ), new(at, 0, farZ), new(at, box.Height, farZ)]
                    : [new ScenePoint(farX, at, box.Depth - farZ) + GetSlab(isLying: false, farX), new(farX, at, box.Depth - farZ), new(farX, at, farZ), new(box.Width - farX, at, farZ), new ScenePoint(box.Width - farX, at, farZ) + GetSlab(isLying: false, box.Width - farX)];
                AddLine(path, points);
            }

            _grids.Add((path.ToPath(), style));
        }
    }

    // Whether the values run downwards, for the axis of the categories.
    private bool IsReversed(AxisRole values, ChartAxisInput category)
    {
        return category.Role == AxisRole.PrimaryCategory && _input.FindAxis(values)?.Options.IsReversed == true;
    }

    // Returns the room that the names need, and whether that is below the chart.
    private (double Band, bool IsBelow) AddSeriesAxis(ChartAxisInput axis)
    {
        SceneBox box = _space.Box;
        (double farX, double farZ) = (_space.SideX, _space.BackZ);
        (ChartPlace left, ChartPlace right) = (At(0, 0, box.Depth / 2), At(box.Width, 0, box.Depth / 2));
        // Without a lower one it is the edge that is an outline of the floor.
        bool isLeft = Math.Abs(left.Y - right.Y) > 1e-6 ? left.Y > right.Y : At(0, 0, box.Depth).X < At(0, 0, 0).X - 1e-6;
        double x = isLeft ? 0 : box.Width;

        // Categories in reverse order send the names to the opposite edge of the box.
        bool isOpposite = _input.FindAxis(AxisRole.PrimaryCategory)?.Options.IsReversed == true;
        double y = isOpposite ? box.Height : -_space.Thickness.Floor;
        x = isOpposite ? box.Width - x : x;
        ChartPlace middle = At(x, y, box.Depth / 2);
        (ChartPlace start, ChartPlace end) = (At(x, y, 0), At(x, y, box.Depth));
        _sides[AxisRole.Series] = GetSide(middle.X < _middleX ? AxisPosition.Left : AxisPosition.Right, start, end);
        int rows = Math.Max(1, _space.Rows);
        bool isReversed = axis.Options.IsReversed;
        double[] marks = _space.HasRowsAtEnds ? [.. Enumerable.Range(0, rows).Select(i => i / Math.Max(1.0, rows - 1) * box.Depth)] : [.. Enumerable.Range(0, rows + 1).Select(i => (double)i / rows * box.Depth)];
        if (axis.MajorGrid is { IsEmpty: false } grid)
        {
            var path = new PathBuilder();
            // The first and the last one are edges of the walls, which have no lines.
            foreach (double z in marks.Skip(1).SkipLast(1))
            {
                AddLine(path, new(farX, box.Height, z), new(farX, 0, z), new(_space.HasFloor ? box.Width - farX : farX, 0, z));
            }

            _grids.Add((path.ToPath(), grid));
        }

        if (!ChartTagging.IsDrawn(axis) || !_space.HasFloor)
        {
            return default;
        }

        if (!axis.Style.IsEmpty)
        {
            var path = new PathBuilder();
            _lines[axis.Role] = (start, end);
            AddLine(path, new(x, y, 0), new(x, y, box.Depth));
            AddMarks(path, axis.MajorMark, _text.GetFont(axis.Text).Ascent * _parameters.MajorTickLengthAscents, marks, IsFlat(start, end) ? new Vector2(0, isOpposite ? -1 : 1) : new Vector2(middle.X < _middleX ? -1 : 1, 0), z => new ScenePoint(x, y, z));
            (x == farX ? _back : _front).Add((path.ToPath(), axis.Style with { Fill = null }));
        }

        if (axis.Labels == TickLabelPosition.None || _input.Groups.FirstOrDefault(static group => group.Renderer?.PlotShape == ChartPlotShape.Space && group.Series.Length > 0) is not { } group)
        {
            return default;
        }

        // A label is on the outer side of its edge.
        bool isAbove = isOpposite || GetOutwards(start, end, At(box.Width / 2, 0, box.Depth / 2)) < 0;

        // Names that would be in one line go on without some of them.
        double line = _text.MeasureLabel("0", axis.Text).TextHeight;
        double slot = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) / rows;
        int step = axis.LabelSkip ?? (int)Math.Clamp(Math.Ceiling((line / Math.Max(slot, 1e-3)) - 1e-6), 1, rows);
        double widest = 0;
        int count = Math.Min(group.Series.Length, rows);
        for (int i = 0; i < count; i += step)
        {
            ChartTextBlock block = _text.MeasureLabel(group.Series[i].Name, axis.Text);
            widest = Math.Max(widest, block.Width);
            double z = SpaceRows.GetMiddle(_space, i, isReversed);
            ChartRect bounds = PlaceLying(At(x, y, z), new ChartRect(0, 0, block.Width, block.Height), axis.Text.Size, _parameters.HorizontalAxisLabelGapAscents * _text.GetFont(axis.Text).Ascent, start, end, isAbove);
            _labels.Add(new ChartPlacedText(block, bounds, ChartElementStyle.None) { Tick = new ChartTick(axis.Role, i, i + 1, 0, step, count - ((count + step - 1) / step)) });
        }

        return widest <= 0 ? default
            : IsFlat(start, end) && !isAbove ? (line + (BelowBandEm * axis.Text.Size), true)
            : (widest + ((SideGapEm + 0.1) * axis.Text.Size), false);
    }

    // The place of the label of an axis that lies on the floor or above the chart.
    private ChartRect PlaceLying(ChartPlace anchor, ChartRect flat, double font, double gap, ChartPlace start, ChartPlace end, bool isAbove)
    {
        (double dx, double dy) = (Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        if (IsFlat(start, end))
        {
            double lean = dy / dx * flat.Width / 2;
            return new ChartRect(anchor.X - (flat.Width / 2), isAbove ? anchor.Y - gap - lean - flat.Height : anchor.Y + gap + lean, flat.Width, flat.Height);
        }

        double side = (SideGapEm + (dy > 1e-3 ? SideGapSlopeEm * dx / dy : 0)) * font;
        return new ChartRect((start.X + end.X) / 2 < _middleX ? anchor.X - side - flat.Width : anchor.X + side, anchor.Y - (flat.Height / 2), flat.Width, flat.Height);
    }

    // Whether the labels of an axis are below it, not beside it.
    private static bool IsFlat(ChartPlace start, ChartPlace end)
    {
        (double dx, double dy) = (Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        return dx > 1e-3 && dy <= MaxSlope * dx;
    }

    // The side of an axis, and where its title is: beside the middle, and beyond the outer end.
    private static (AxisPosition Side, ChartPlace Place) GetSide(AxisPosition side, ChartPlace start, ChartPlace end)
    {
        ChartPlace middle = new((start.X + end.X) / 2, (start.Y + end.Y) / 2);
        return (side, side switch
        {
            AxisPosition.Left => middle with { X = Math.Min(start.X, end.X) },
            AxisPosition.Right => middle with { X = Math.Max(start.X, end.X) },
            AxisPosition.Top => middle with { Y = Math.Min(start.Y, end.Y) },
            _ => middle with { Y = Math.Max(start.Y, end.Y) },
        });
    }

    // The direction down the page that leads away from a point across a line.
    private static double GetOutwards(ChartPlace start, ChartPlace end, ChartPlace inside)
    {
        (double dx, double dy) = (end.X - start.X, end.Y - start.Y);
        double side = (dx * (inside.Y - start.Y)) - (dy * (inside.X - start.X));
        return side > 0 ? -dx : dx;
    }

    // The way from an edge of the box to the outer edge of its wall, where the axis is.
    private ScenePoint GetSlab(bool isLying, double across)
    {
        (double floor, double side, double back) = _space.Thickness;
        if (isLying)
        {
            return new ScenePoint(0, across <= 0 ? -floor : 0, 0);
        }

        double farX = _space.SideX;
        return across == farX ? new ScenePoint(farX > 0 ? side : -side, 0, 0)
            : across == _space.Box.Width - farX ? new ScenePoint(0, 0, _space.BackZ > 0 ? back : -back)
            : default;
    }

    // The depth of the edge that an axis is on.
    private static double GetEdge(ChartSpace space, bool isLying, double across)
    {
        SceneBox box = space.Box;
        double middleX = space.Projection.Project(new ScenePoint(box.Width / 2, box.Height / 2, box.Depth / 2)).X;
        (ChartPlace front, ChartPlace back) = isLying
            ? (space.Projection.Project(new ScenePoint(box.Width / 2, across, 0)), space.Projection.Project(new ScenePoint(box.Width / 2, across, box.Depth)))
            : (space.Projection.Project(new ScenePoint(across, box.Height / 2, 0)), space.Projection.Project(new ScenePoint(across, box.Height / 2, box.Depth)));
        double tie = 1e-6;
        bool isBack = isLying
            ? across >= box.Height ? back.Y < front.Y - tie : back.Y > front.Y + tie
            : Math.Abs(back.X - middleX) > Math.Abs(front.X - middleX) + tie;
        return isBack ? box.Depth : 0;
    }

    private void AddMarks(PathBuilder path, TickMark mark, double size, double[] marks, Vector2 direction, Func<double, ScenePoint> getPoint)
    {
        if (mark == TickMark.None)
        {
            return;
        }

        float from = mark == TickMark.Outside ? 0 : (float)-size;
        float to = mark == TickMark.Inside ? 0 : (float)size;
        foreach (double at in marks)
        {
            Vector2 point = ToVector(Project(getPoint(at)));
            _ = path.MoveTo(point + (direction * from)).LineTo(point + (direction * to));
        }
    }

    private void AddLine(PathBuilder path, params ReadOnlySpan<ScenePoint> points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 place = ToVector(Project(points[i]));
            _ = i == 0 ? path.MoveTo(place) : path.LineTo(place);
        }
    }

    private ChartPlace At(double x, double y, double z)
    {
        return Project(new ScenePoint(x, y, z));
    }

    private ChartPlace Project(ScenePoint point)
    {
        return _space.Projection.Project(point);
    }

    private static Vector2 ToVector(ChartPlace place)
    {
        return new Vector2((float)place.X, (float)place.Y);
    }
}

/// <summary>The rows in which the series of a 3D chart stand one behind the other; the first one is at the front.</summary>
internal static class SpaceRows
{
    /// <summary>Gets the depth of a row.</summary>
    internal static double GetDepth(ChartSpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        return space.Box.Depth / Math.Max(1, space.Rows);
    }

    /// <summary>Gets the middle of the row of a series, or the place of a series of a surface.</summary>
    internal static double GetMiddle(ChartSpace space, int series, bool isReversed)
    {
        ArgumentNullException.ThrowIfNull(space);
        int row = Math.Clamp(isReversed ? space.Rows - 1 - series : series, 0, Math.Max(0, space.Rows - 1));
        return space.HasRowsAtEnds ? (space.Rows > 1 ? row * space.Box.Depth / (space.Rows - 1) : 0) : (row + 0.5) * GetDepth(space);
    }
}
