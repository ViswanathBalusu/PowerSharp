// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What every kind has in common on top of its series: labels, trendlines and error bars.</summary>
/// <param name="Labels">The labels of the points, or <see langword="null"/>.</param>
/// <param name="Trendlines">The trendlines.</param>
/// <param name="ErrorBars">The error bars.</param>
/// <param name="AreBarsBehind">Whether the error bars are behind the series, as with symbols and bubbles.</param>
internal sealed record ChartGroupAnalysis(PlacedDataLabels? Labels, ImmutableArray<PlottedTrendline> Trendlines, ImmutableArray<PlottedErrorBars> ErrorBars, bool AreBarsBehind)
{
    /// <summary>Gets the trendlines that cannot be computed from the data (PS1703), with the index of the series in the group.</summary>
    internal ImmutableArray<(int Series, int Index)> FailedTrendlines { get; init; } = [];

    /// <summary>Places everything, or gets <see langword="null"/> for a group without any of it.</summary>
    internal static ChartGroupAnalysis? Create(ChartFamilyContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ImmutableArray<PlottedSeries> series = context.Group.Series;
        if (!series.Any(static item => item.Labels is not null || !item.Trendlines.IsDefaultOrEmpty || !item.ErrorBars.IsDefaultOrEmpty) || context.Group.Renderer!.Locate(context) is not { } points)
        {
            return null;
        }

        var trendlines = new List<PlottedTrendline>();
        var errorBars = new List<PlottedErrorBars>();
        var failed = new List<(int Series, int Index)>();
        for (int i = 0; i < series.Length; i++)
        {
            int failures = 0;
            ImmutableArray<PlottedTrendline> lines = TrendlineRenderer.Create(context, i, points, ref failures, ct);
            trendlines.AddRange(lines);
            if (failures > 0)
            {
                failed.AddRange(Enumerable.Range(0, series[i].Trendlines.Length).Except(lines.Select(static line => line.Index)).Select(line => (i, line)));
            }

            errorBars.AddRange(ErrorBarRenderer.Create(context, i, points));
        }

        PlacedDataLabels? labels = series.Any(static item => item.Labels is not null) ? PlacedDataLabels.Create(context, points, ct) : null;
        return new ChartGroupAnalysis(labels, [.. trendlines], [.. errorBars], context.Group.Kind is ChartGroupKind.Line or ChartGroupKind.Stock or ChartGroupKind.Scatter or ChartGroupKind.Bubble)
        {
            FailedTrendlines = [.. failed],
        };
    }

    /// <summary>Draws what is behind the series.</summary>
    internal void DrawBehind(ChartScene scene, ChartDrawStep step)
    {
        if (step == ChartDrawStep.Series && AreBarsBehind && ErrorBars.Length > 0)
        {
            LineSeriesLayout.ClipToPlot(scene, DrawErrorBars);
        }
    }

    /// <summary>Draws what belongs to a step.</summary>
    internal void Draw(ChartScene scene, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        switch (step)
        {
            case ChartDrawStep.Analysis:
                scene.DrawShapes(shapes =>
                {
                    if (!AreBarsBehind)
                    {
                        DrawErrorBars(shapes);
                    }

                    foreach (PlottedTrendline line in Trendlines)
                    {
                        if (!line.Line.IsEmpty)
                        {
                            shapes.Paint(line.Line, line.Style);
                        }
                    }
                });
                break;
            case ChartDrawStep.Labels:
                Labels?.Draw(scene);
                foreach (PlottedTrendline line in Trendlines)
                {
                    if (line.Label is { } label)
                    {
                        scene.Draw(label);
                    }
                }

                break;
            default:
                break;
        }
    }

    private void DrawErrorBars(ChartScene scene)
    {
        foreach (PlottedErrorBars bars in ErrorBars)
        {
            scene.Paint(bars.Lines, bars.Style);
        }
    }
}
