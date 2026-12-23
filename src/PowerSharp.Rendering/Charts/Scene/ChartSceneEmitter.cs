// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws a chart that was laid out, step by step (T17.01.03, RR-CHR-001 to RR-CHR-003, spec 17 section 6.12).</summary>
internal static class ChartSceneEmitter
{
    internal static void Emit(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ChartFrameLayout layout = scene.Layout;
        if (layout.Area.IsEmpty)
        {
            return;
        }

        ImmutableArray<(PlottedGroup Group, object? Geometry, ChartGroupAnalysis? Analysis)> groups = LayOutGroups(scene);

        // Half of the outline is outside of the chart, where everything else is cut off.
        scene.Paint(layout.Outline, scene.Input.ChartArea);
        using EmissionScope chart = scene.OpenScope();
        scene.PushClip(layout.Outline);
        Path plot = ChartAreaLayout.GetOutline(layout.PlotInner);
        foreach (ChartDrawStep step in ChartDrawOrder.Steps)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            switch (step)
            {
                case ChartDrawStep.Walls when layout.Space is { } space:
                    // The walls stand before the plot area, which only a declared format shows.
                    scene.Paint(plot, scene.Input.PlotArea);
                    scene.DrawShapes(shapes => WallsAndFloor.Draw(shapes, space));
                    break;
                case ChartDrawStep.PlotArea when !layout.PlotInner.IsEmpty && layout.Space is null:
                    scene.Paint(plot, scene.Input.PlotArea);
                    break;
                case ChartDrawStep.Gridlines when !layout.PlotInner.IsEmpty && (layout.PlacedAxes.Length > 0 || layout.Space is not null):
                    using (EmissionScope lines = scene.OpenScope())
                    {
                        scene.PushClip(plot);
                        AxisEmitter.EmitGridlines(scene);
                    }

                    break;
                case ChartDrawStep.Axes when !layout.PlotInner.IsEmpty:
                    AxisEmitter.EmitAxes(scene);
                    break;
                case ChartDrawStep.Annotations:
                    DrawAnnotations(scene);
                    break;
                default:
                    break;
            }

            if (layout.PlotInner.IsEmpty)
            {
                continue;
            }

            // Neighbors with the same clip share it.
            for (int first = 0; first < groups.Length;)
            {
                bool isClipped = IsClipped(groups[first].Group, step);
                using EmissionScope content = scene.OpenScope();
                if (isClipped)
                {
                    scene.PushClip(plot);
                }

                for (; first < groups.Length && IsClipped(groups[first].Group, step) == isClipped; first++)
                {
                    scene.CancellationToken.ThrowIfCancellationRequested();
                    groups[first].Analysis?.DrawBehind(scene, step);
                    groups[first].Group.Renderer!.Emit(scene, groups[first].Group, groups[first].Geometry, step);
                    groups[first].Analysis?.Draw(scene, step);
                }
            }
        }
    }

    private static bool IsClipped(PlottedGroup group, ChartDrawStep step)
    {
        return ChartDrawOrder.IsClippedToPlot(step) && !(group.Renderer!.ClipsItself && step is (ChartDrawStep.Series or ChartDrawStep.SeriesLines));
    }

    private static ImmutableArray<(PlottedGroup Group, object? Geometry, ChartGroupAnalysis? Analysis)> LayOutGroups(ChartScene scene)
    {
        if (scene.Layout.PlotInner.IsEmpty)
        {
            return [];
        }

        ImmutableArray<(PlottedGroup, object?, ChartGroupAnalysis?)>.Builder groups = ImmutableArray.CreateBuilder<(PlottedGroup, object?, ChartGroupAnalysis?)>();
        foreach (PlottedGroup group in ChartDrawOrder.Sort(scene.Input.Groups).Where(static group => group.Renderer is { IsAvailable: true }))
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            var context = new ChartFamilyContext(scene.Input, group, scene.Layout, scene.Parameters, scene.Text);
            groups.Add((group, group.Renderer!.Layout(context), ChartGroupAnalysis.Create(context, scene)));
        }

        return groups.ToImmutable();
    }

    private static void DrawAnnotations(ChartScene scene)
    {
        if (scene.Layout.DataTable is { } table)
        {
            DrawDataTable(scene, table);
        }

        if (scene.Layout.Legend is { } legend)
        {
            LegendEmitter.Emit(scene, legend);
        }

        if (scene.Layout.Title is { } title)
        {
            scene.Draw(title);
        }
    }

    private static void DrawDataTable(ChartScene scene, ChartPlacedDataTable table)
    {
        ChartRect bounds = table.Bounds;
        double headerBottom = table.Rows.Length > 1 ? table.Rows[1] : bounds.Bottom;
        var lines = new PathBuilder();
        if (table.Input.HasHorizontalLines)
        {
            foreach (double y in table.Rows.Skip(1).SkipLast(1))
            {
                Line(bounds.X, y, bounds.Right, y);
            }
        }

        if (table.Input.HasVerticalLines)
        {
            int columns = table.Input.Header.Length;
            for (int i = 1; i < columns; i++)
            {
                double x = table.CellsLeft + ((bounds.Right - table.CellsLeft) * i / columns);
                Line(x, bounds.Y, x, bounds.Bottom);
            }

            Line(table.CellsLeft, headerBottom, table.CellsLeft, bounds.Bottom);
        }

        // The outline goes around the names, and leaves out the empty corner above them.
        if (table.Input.HasOutline)
        {
            Line(table.CellsLeft, bounds.Y, bounds.Right, bounds.Y);
            Line(bounds.Right, bounds.Y, bounds.Right, bounds.Bottom);
            Line(bounds.Right, bounds.Bottom, bounds.X, bounds.Bottom);
            Line(bounds.X, bounds.Bottom, bounds.X, headerBottom);
            Line(bounds.X, headerBottom, table.CellsLeft, headerBottom);
            Line(table.CellsLeft, headerBottom, table.CellsLeft, bounds.Y);
        }

        scene.DrawShapes(shapes =>
        {
            shapes.Paint(lines.ToPath(), table.Input.Style with { Fill = null });
            for (int i = 0; i < table.Keys.Length; i++)
            {
                LegendEmitter.DrawKey(shapes, table.Input.Rows[i].Key, table.Keys[i], table.Input.Rows[i].Style, table.Input.Rows[i].Marker);
            }
        });
        foreach (ChartPlacedText text in table.Texts)
        {
            scene.Draw(text);
        }

        void Line(double x1, double y1, double x2, double y2)
        {
            _ = lines.MoveTo(new((float)x1, (float)y1)).LineTo(new((float)x2, (float)y2));
        }
    }
}
