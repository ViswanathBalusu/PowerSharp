// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Computes the layout of charts.</summary>
public static class ChartLayoutExtensions
{
    /// <summary>Gets where everything of a chart is drawn, and the actual scales of its axes. The result is kept until the presentation changes.</summary>
    /// <param name="frame">The frame of the chart.</param>
    /// <param name="options">What to compute, or <see langword="null"/> for everything.</param>
    /// <param name="cancellationToken">Cancels the computation.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static ChartLayout GetActualLayout(this ChartFrame frame, ChartLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        options ??= ChartLayoutOptions.Default;
        return ChartLayoutCache.Get(frame, options, ChartLayoutCache.GetFonts(options.Fonts, frame.Presentation), cancellationToken);
    }
}
