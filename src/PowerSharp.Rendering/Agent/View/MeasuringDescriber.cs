// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.View;

namespace PowerSharp.Rendering;

/// <summary>Describes a presentation with what only its drawn slides tell (spec 24 section 12.1, FR-SCN-520).</summary>
public static class MeasuringDescriber
{
    /// <summary>Describes a presentation, with the measured fields when they are asked for.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="DescribeOptions.Default"/>.</param>
    /// <param name="measure">
    /// Whether slides are drawn to measure them. A slide then has <c>backgroundGraphicsHidden</c> when it hides the graphics of its master and layout, and
    /// <c>renderComplexity</c> at <see cref="DetailLevel.Full"/>. A shape has, from <see cref="DetailLevel.Layout"/> on, <c>visualBounds</c>, <c>offSlideFraction</c>,
    /// <c>occludedBy</c> and with text <c>textOverflow</c> and <c>minFontSize</c>, and from <see cref="DetailLevel.Style"/> on its declared <c>bwMode</c>. A field that is
    /// missing could not be measured.
    /// </param>
    /// <param name="render">The options that the slides are rendered with, or <see langword="null"/> for the defaults. Fonts change what is measured.</param>
    /// <returns>The view. The same presentation, options and fonts always give the same one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <example><code>DeckView view = presentation.Describe(new DescribeOptions(DetailLevel.Layout), measure: true);</code></example>
    public static DeckView Describe(this Presentation presentation, DescribeOptions? options, bool measure, RenderOptions? render = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (!measure)
        {
            return presentation.Describe(options);
        }

        using var measurement = new LayoutMeasurement(render);
        return presentation.Describe(options, measurement);
    }

    /// <summary>Describes a presentation with the measured fields, from the scenes of a measurement service.</summary>
    internal static DeckView Describe(this Presentation presentation, DescribeOptions? options, LayoutMeasurement measurement)
    {
        options ??= DescribeOptions.Default;
        DeckViewContributors contributors = options.Contributors ?? DeckViewContributors.Default;
        if (!contributors.Contributors.Any(static contributor => contributor.Measures))
        {
            contributors = new DeckViewContributors([.. contributors.Contributors, .. MeasuredDeckViewContributor.Create(measurement.Scenes)]);
        }

        return presentation.Describe(options with
        {
            Measure = true,
            Contributors = contributors,
            Layout = options.Layout ?? (options.Detail >= DetailLevel.Layout ? new RenderingLayoutProvider(measurement) : null),
        });
    }
}
