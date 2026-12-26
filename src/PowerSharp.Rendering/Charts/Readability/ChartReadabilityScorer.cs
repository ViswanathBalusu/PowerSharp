// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Tells a <see cref="ChartRecommender"/> how readable its candidates are drawn (T17.32.05, FR-CHR-201). A candidate is laid out as a chart that belongs to no presentation, so that no presentation changes.
/// </summary>
/// <param name="options">The fonts, parameters and limits of the drawing, or <see langword="null"/> for the defaults.</param>
/// <example><code>var options = new ChartRecommendationOptions { Readability = new ChartReadabilityScorer(), TargetBounds = frame.Bounds.Size };
/// ChartRecommendation best = ChartRecommender.Recommend(ChartDataShape.FromCsv(csv), options)[0];</code></example>
public sealed class ChartReadabilityScorer(ChartLayoutOptions? options = null) : IChartReadabilityScorer
{
    private readonly ChartLayoutOptions _options = (options ?? ChartLayoutOptions.Default) with { IncludePoints = true, IncludeLabels = true, IncludeTrace = false };
    private readonly IFontProvider? _fonts;

    internal ChartReadabilityScorer(IFontProvider fonts)
        : this(ChartLayoutOptions.Default)
    {
        _fonts = fonts;
    }

    /// <summary>Scores a candidate by <see cref="ChartReadability.Evaluate"/>.</summary>
    /// <param name="candidate">The chart.</param>
    /// <param name="bounds">The size it would be drawn at.</param>
    /// <returns>From 0 to 1; higher is more readable. A candidate without data has nothing to judge and gets 1; one whose type does not fit its data, or that has no size, gets 0.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidate"/> is <see langword="null"/>.</exception>
    public double Score(ChartSpec candidate, Size2D bounds)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Data is null)
        {
            return 1;
        }

        if (bounds.Width.Emu <= 0 || bounds.Height.Emu <= 0)
        {
            return 0;
        }

        ChartFrame frame;
        try
        {
            frame = ChartSpecFactory.Create(candidate);
        }
        catch (Exception exception) when (exception is ArgumentException or ChartCombinationException or FeatureNotSupportedException or ResourceLimitExceededException)
        {
            return 0;
        }

        frame.DeclaredTransform = new DeclaredTransform(default, bounds, null, null, null);
        ChartLayout layout = ChartLayoutCache.Get(frame, _options, _fonts ?? ChartLayoutCache.GetFonts(_options.Fonts, null));
        return ChartReadability.Evaluate(layout).Score / 100.0;
    }
}
