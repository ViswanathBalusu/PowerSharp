// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Accessibility;

/// <summary>
/// Finds the text of a slide that the lint rule PSL3823 reports, and for each run the nearest color with enough contrast (spec 40 FR-ENH-223). What is behind the text is what the slide shows there:
/// a fill, a gradient or a picture, sampled over the lines of the run.
/// </summary>
internal static class ContrastFixer
{
    // Used only when no color of the theme has enough contrast.
    private static readonly (ColorSpec Spec, ColorF Color)[] s_blackAndWhite =
    [
        (ColorSpec.FromSrgb(0, 0, 0), new ColorF(0, 0, 0, 1)),
        (ColorSpec.FromSrgb(255, 255, 255), new ColorF(1, 1, 1, 1)),
    ];

    internal static IReadOnlyList<ContrastProposal>? Propose(Slide slide, RefScopeSet? scope, IFontProvider fonts, CancellationToken cancellationToken)
    {
        SlideMeasurement measured;
        using (var measurement = new LayoutMeasurement(null, fonts))
        {
            try
            {
                measured = measurement.MeasureSlide(slide, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        var charts = new HashSet<ElementRef>(slide.Shapes.Descendants().OfType<ChartFrame>().Select(static frame => ElementRef.TryOf(frame, out ElementRef? reference) ? reference : null).OfType<ElementRef>());
        EffectiveTheme theme = slide.GetEffectiveTheme();
        (ColorSpec Spec, ColorF Color)[]? candidates = null;
        var proposals = new List<ContrastProposal>();
        foreach (ElementMeasurement element in measured.Elements)
        {
            // The text of charts has its own rule and operations (PSL1707).
            if (element.Text is not { } text || charts.Contains(element.Ref) || (scope is not null && !scope.Touches(element.Ref)))
            {
                continue;
            }

            foreach (TextRunMeasurement run in text.Runs)
            {
                double required = ContrastFixSuggester.Required(run, ContrastRule.MinRatio, ContrastRule.MinLargeRatio);
                double ratio = ContrastFixSuggester.Ratio(run);
                if (ratio >= required || (scope is not null && !scope.Contains(run.Ref)))
                {
                    continue;
                }

                candidates ??= [.. ContrastFixSuggester.Candidates(theme)];
                (ColorSpec Spec, ColorF Color)? chosen = Nearest(run, required, candidates) ?? Nearest(run, required, s_blackAndWhite);
                proposals.Add(new ContrastProposal(run.Ref, ratio, required, chosen?.Spec, chosen is { } color ? ContrastFixSuggester.RatioWith(run, color.Color) : 0));
            }
        }

        return proposals;
    }

    private static (ColorSpec Spec, ColorF Color)? Nearest(TextRunMeasurement run, double required, (ColorSpec Spec, ColorF Color)[] candidates)
    {
        return candidates
            .Where(candidate => ContrastFixSuggester.RatioWith(run, candidate.Color) >= required)
            .OrderBy(candidate => ColorMetrics.DeltaE2000(run.Color, candidate.Color))
            .Cast<(ColorSpec, ColorF)?>()
            .FirstOrDefault();
    }
}
