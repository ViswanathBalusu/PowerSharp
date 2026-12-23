// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The error bars of a series in one direction as one path.</summary>
/// <param name="Lines">The path.</param>
/// <param name="Style">Its format.</param>
/// <param name="Series">The index of the series in its group.</param>
/// <param name="IsX">Whether the bars are along the X axis.</param>
/// <param name="Amounts">The amounts of the points that have a bar; 0 for a side without one.</param>
internal sealed record PlottedErrorBars(Path Lines, ChartElementStyle Style, int Series, bool IsX, ImmutableArray<(int Point, double Minus, double Plus)> Amounts);

/// <summary>Draws error bars (T17.18.06, FR-CHR-112, FR-CHR-113, FR-CHR-115, RR-CHR-211), as measured in PowerPoint.</summary>
internal static class ErrorBarRenderer
{
    /// <summary>Places the error bars of a series.</summary>
    /// <param name="context">The group and the frame around it.</param>
    /// <param name="index">The index of the series in the group.</param>
    /// <param name="points">Where the points are.</param>
    internal static ImmutableArray<PlottedErrorBars> Create(ChartFamilyContext context, int index, ChartPointLocator points)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(points);
        PlottedSeries series = context.Group.Series[index];
        if (series.ErrorBars.IsDefaultOrEmpty || points.Axes is not { } axes)
        {
            return [];
        }

        int count = series.Values.Length;
        var places = new PlottedPlace?[count];
        for (int i = 0; i < count; i++)
        {
            places[i] = series.States[i] == ChartPointState.Value ? points.GetPlace(index, i) : null;
        }

        ImmutableArray<PlottedErrorBars>.Builder bars = ImmutableArray.CreateBuilder<PlottedErrorBars>();
        double cap = context.Parameters.Geometry.ErrorBarCapLength / 2;
        foreach (ErrorBarInput input in series.ErrorBars)
        {
            bool isX = input.Direction == ErrorBarDirection.X;
            if (isX && context.Group.Kind is not (ChartGroupKind.Scatter or ChartGroupKind.Bubble))
            {
                continue;
            }

            double[] plotted = Array.ConvertAll(places, place => (isX ? place?.X : place?.Value) ?? double.NaN);
            double[] own = isX ? plotted : Array.ConvertAll(places, static place => place?.Own ?? double.NaN);
            double[] units = isX ? [] : Array.ConvertAll(places, static place => place?.Unit ?? 1);
            ErrorAmounts amounts = ErrorBarMath.Compute(plotted, own, input.Spec, units);
            var path = new PathBuilder();
            ImmutableArray<(int, double, double)>.Builder drawn = ImmutableArray.CreateBuilder<(int, double, double)>();
            for (int i = 0; i < count; i++)
            {
                if (places[i] is not { } place)
                {
                    continue;
                }

                double center = amounts.Center ?? plotted[i];

                // A side that a logarithmic axis has no place for is only a cap.
                Vector2? start = Get(place, center);
                Vector2? minus = input.Type == ErrorBarType.Plus ? null : Get(place, center - amounts.Minus[i]) ?? (double.IsNaN(amounts.Minus[i]) ? null : start);
                Vector2? plus = input.Type == ErrorBarType.Minus ? null : Get(place, center + amounts.Plus[i]) ?? (double.IsNaN(amounts.Plus[i]) ? null : start);
                if (minus is not null || plus is not null)
                {
                    drawn.Add((i, minus is null ? 0 : amounts.Minus[i], plus is null ? 0 : amounts.Plus[i]));
                }

                Join(path, start, minus);
                Join(path, start, plus);
                if (input.HasCaps)
                {
                    Cap(path, minus);
                    Cap(path, plus);
                }
            }

            var lines = path.ToPath();
            if (!lines.IsEmpty)
            {
                bars.Add(new PlottedErrorBars(lines, input.Style, index, isX, drawn.ToImmutable()));
            }

            // The end of a bar, or null where a logarithmic axis has no place for it.
            Vector2? Get(PlottedPlace place, double value)
            {
                Vector2 end = isX ? axes.ToPoint(axes.XAt(value, 0), axes.ValueAt(place.Value)) : axes.ToPoint(place.Across, axes.ValueAt(value));
                return float.IsNaN(end.X) || float.IsNaN(end.Y) ? null : end;
            }

            void Cap(PathBuilder target, Vector2? end)
            {
                if (end is { } middle)
                {
                    Vector2 half = isX == axes.IsSwapped ? new((float)cap, 0) : new(0, (float)cap);
                    _ = target.MoveTo(middle - half).LineTo(middle + half);
                }
            }
        }

        return bars.ToImmutable();
    }

    private static void Join(PathBuilder path, Vector2? start, Vector2? end)
    {
        if (start is { } from && end is { } to)
        {
            _ = path.MoveTo(from).LineTo(to);
        }
    }
}
