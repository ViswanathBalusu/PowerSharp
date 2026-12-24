// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diffing;

/// <summary>
/// The bounds of one comparison (spec 40 FR-ENH-405) and the warnings about them. Beyond a bound, slides and shapes are matched by their IDs only,
/// and <c>PS4001</c> names the bound, once for each.
/// </summary>
internal sealed class DiffLimits
{
    private readonly EnhancementLimits _limits;
    private readonly DiagnosticsReporter? _reporter;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private bool _identifiersOnly;

    internal DiffLimits(EnhancementLimits limits, DiagnosticsReporter? reporter)
    {
        _limits = limits;
        _reporter = reporter;
    }

    /// <summary>Matches the slides of two decks within the bounds. When a bound of the deck is exceeded, the shapes are matched by ID only as well.</summary>
    internal SlideMatchResult Match(Presentation before, Presentation after, DiffOptions options)
    {
        SlideMatchResult result = SlideMatcher.Match(before, after, options, _limits.MaxDiffSlides, _limits.MaxDiffSimilarityCells);
        switch (result.Limit)
        {
            case SlideMatchLimit.SlidesPerDeck:
                _identifiersOnly = true;
                Report(nameof(EnhancementLimits.MaxDiffSlides));
                break;
            case SlideMatchLimit.SimilarityCells:
                _identifiersOnly = true;
                Report(nameof(EnhancementLimits.MaxDiffSimilarityCells));
                break;
            default:
                break;
        }

        return result;
    }

    /// <summary>Matches the shapes of two pages within the bounds.</summary>
    internal ShapeMatchResult Match(SlideBase before, SlideBase after, DiffOptions options)
    {
        if (_identifiersOnly)
        {
            // The deck is over a bound already, which was reported: with no room for similarity, the matcher uses the IDs.
            return ShapeMatcher.Match(before, after, options, 0, 0);
        }

        ShapeMatchResult result = ShapeMatcher.Match(before, after, options, _limits.MaxDiffShapesPerSlidePair, _limits.MaxDiffSimilarityCells);
        switch (result.Limit)
        {
            case ShapeMatchLimit.ShapesPerSlide:
                Report(nameof(EnhancementLimits.MaxDiffShapesPerSlidePair));
                break;
            case ShapeMatchLimit.SimilarityCells:
                Report(nameof(EnhancementLimits.MaxDiffSimilarityCells));
                break;
            default:
                break;
        }

        return result;
    }

    private void Report(string limit)
    {
        if (_reported.Add(limit))
        {
            _reporter?.Report(DiagnosticDescriptors.DiffLimitReached, arguments: [new KeyValuePair<string, string>("limit", limit)], deduplicationKey: limit);
        }
    }
}
