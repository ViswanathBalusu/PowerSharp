// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>An axis at its place.</summary>
/// <param name="Axis">The axis.</param>
/// <param name="Mapper">The places along it.</param>
/// <param name="Line">The place of its line across: y of a horizontal axis, else x.</param>
/// <param name="IsFar">Whether the outside of the axis is above or at the right.</param>
/// <param name="LabelLine">The line and the side of the labels.</param>
/// <param name="Labels">The labels.</param>
/// <param name="Dividers">The lines between groups of categories.</param>
internal sealed record ChartPlacedAxis(ChartAxisInput Axis, AxisPositionMapper Mapper, double Line, bool IsFar, TickLabelLine LabelLine, ImmutableArray<ChartPlacedText> Labels, ImmutableArray<AxisDivider> Dividers);

/// <summary>Draws gridlines, axis lines, tick marks, labels and titles (T17.08.06, SR-CHR-013 to SR-CHR-015, RR-CHR-180 to RR-CHR-182, spec 17 section 6.12).</summary>
internal static class AxisEmitter
{
    /// <summary>Draws the gridlines of all axes, also of deleted ones; the minor ones of an axis are below its major ones.</summary>
    internal static void EmitGridlines(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        scene.DrawShapes(static shapes =>
        {
            ChartRect inner = shapes.Layout.PlotInner;
            foreach ((Path path, ChartElementStyle style) in shapes.Layout.Space?.BackLines ?? [])
            {
                shapes.Paint(path, style);
            }

            foreach (ChartPlacedAxis axis in shapes.Layout.PlacedAxes)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                if (axis.Axis.MinorGrid is { IsEmpty: false } minor)
                {
                    shapes.Paint(GetGridlines(axis, axis.Mapper.GetMinorMarks(axis.Axis.MarkSkip), inner), minor);
                }

                if (axis.Axis.MajorGrid is { IsEmpty: false } major)
                {
                    shapes.Paint(GetGridlines(axis, axis.Mapper.GetMajorMarks(axis.Axis.MarkSkip), inner), major);
                }
            }
        });
    }

    /// <summary>Draws the lines and the marks of the axes, then the labels, then the titles.</summary>
    internal static void EmitAxes(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ChartFrameLayout layout = scene.Layout;
        scene.DrawShapes(static shapes =>
        {
            foreach ((Path path, ChartElementStyle style) in shapes.Layout.Space?.FrontLines ?? [])
            {
                shapes.Paint(path, style);
            }

            foreach (ChartPlacedAxis axis in shapes.Layout.PlacedAxes)
            {
                if (ChartTagging.IsDrawn(axis.Axis) && !axis.Axis.Style.IsEmpty)
                {
                    shapes.Paint(GetLines(axis, shapes.Layout.PlotInner, shapes.Parameters.Layout, shapes.Text.GetFont(axis.Axis.Text).Ascent), axis.Axis.Style with { Fill = null });
                }
            }
        });
        foreach (ChartPlacedText label in layout.AxisLabels)
        {
            scene.Draw(label);
        }

        foreach (ChartPlacedAxis axis in layout.PlacedAxes)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            foreach (ChartPlacedText label in axis.Labels)
            {
                scene.Draw(label);
            }
        }

        foreach ((_, ChartPlacedText title) in layout.AxisTitles)
        {
            scene.Draw(title);
        }
    }

    /// <summary>Gets the line of an axis with its tick marks and the lines between groups of categories.</summary>
    /// <param name="axis">The axis.</param>
    /// <param name="inner">The inner plot area.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="ascent">The ascent of the font of the labels, which gives the length of the marks.</param>
    internal static Path GetLines(ChartPlacedAxis axis, ChartRect inner, ChartLayoutParameters parameters, double ascent)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(parameters);
        var path = new PathBuilder();
        double length = axis.Axis.IsHorizontal ? inner.Width : inner.Height;
        AddLine(path, axis.Axis.IsHorizontal, inner, 0, axis.Line, length, axis.Line);
        double outside = axis.Axis.IsHorizontal == axis.IsFar ? -1 : 1;
        AddMarks(axis.Axis.MajorMark, axis.Mapper.GetMajorMarks, parameters.MajorTickLengthAscents * ascent);
        AddMarks(axis.Axis.MinorMark, axis.Mapper.GetMinorMarks, parameters.MinorTickLengthAscents * ascent);
        double away = axis.LabelLine.Side is AxisPosition.Top or AxisPosition.Left ? -1 : 1;
        foreach (AxisDivider divider in axis.Dividers)
        {
            AddLine(path, axis.Axis.IsHorizontal, inner, divider.Position, axis.LabelLine.Line, divider.Position, axis.LabelLine.Line + (away * divider.Depth));
        }

        return path.ToPath();

        void AddMarks(TickMark mark, Func<int?, double[]> getPositions, double size)
        {
            if (mark == TickMark.None)
            {
                return;
            }

            double from = mark == TickMark.Outside ? 0 : -size;
            double to = mark == TickMark.Inside ? 0 : size;
            foreach (double position in getPositions(axis.Axis.MarkSkip))
            {
                AddLine(path, axis.Axis.IsHorizontal, inner, position, axis.Line + (outside * from), position, axis.Line + (outside * to));
            }
        }
    }

    private static Path GetGridlines(ChartPlacedAxis axis, IEnumerable<double> positions, ChartRect inner)
    {
        var path = new PathBuilder();
        (double near, double far) = axis.Axis.IsHorizontal ? (inner.Bottom, inner.Y) : (inner.X, inner.Right);
        foreach (double position in positions)
        {
            AddLine(path, axis.Axis.IsHorizontal, inner, position, near, position, far);
        }

        return path.ToPath();
    }

    // The first number of a point is the place along the axis, the second one that across it.
    private static void AddLine(PathBuilder path, bool isHorizontal, ChartRect inner, double along1, double across1, double along2, double across2)
    {
        _ = isHorizontal
            ? path.MoveTo(new((float)(inner.X + along1), (float)across1)).LineTo(new((float)(inner.X + along2), (float)across2))
            : path.MoveTo(new((float)across1, (float)(inner.Bottom - along1))).LineTo(new((float)across2, (float)(inner.Bottom - along2)));
    }
}
