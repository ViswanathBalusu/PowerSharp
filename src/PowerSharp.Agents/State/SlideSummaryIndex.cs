// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agents;

/// <summary>
/// The slides of the state (FR-AGT-053): their titles and layouts, and <c>rev</c>, the version at which each was affected last. It reads the slides that a change
/// affected and keeps the others. It is used by one thread at a time.
/// </summary>
internal sealed class SlideSummaryIndex
{
    private static readonly LintCounts s_noFindings = new(0, 0, 0);

    private readonly Dictionary<uint, SlideSummary> _slides = [];

    /// <summary>Gets the slides in the order of the deck. A slide that did not change is the same object as before.</summary>
    internal IReadOnlyList<SlideSummary> Slides { get; private set; } = [];

    /// <summary>Reads the slides again after a change.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="version">The version that the change made.</param>
    /// <param name="touched">The IDs of the slides that the change is about, or <see langword="null"/> for all.</param>
    /// <returns>The affected slides that the deck has, in its order.</returns>
    internal IReadOnlyList<ElementRef> Update(Presentation presentation, long version, HashSet<uint>? touched)
    {
        var affected = new List<ElementRef>();
        var changed = new List<Slide>();
        foreach (Slide slide in presentation.Slides)
        {
            // A slide that has moved is affected as well: it can show its number, and its image must be asked for again (FR-AGT-160).
            if (touched is null || touched.Contains(slide.Id) || !_slides.TryGetValue(slide.Id, out SlideSummary? known) || known.Index != slide.Index + 1)
            {
                changed.Add(slide);
                affected.Add(new ElementRef(RefScope.Slide(slide.Id)));
            }
        }

        if (changed.Count > 0)
        {
            Read(presentation, version, changed, affected);
        }

        if (changed.Count > 0 || Slides.Count != presentation.Slides.Count)
        {
            var slides = new List<SlideSummary>(presentation.Slides.Count);
            foreach (Slide slide in presentation.Slides)
            {
                slides.Add(_slides[slide.Id]);
            }

            if (_slides.Count != slides.Count)
            {
                _slides.Clear();
                foreach (SlideSummary summary in slides)
                {
                    _slides.Add(summary.Ref.Scope.Id, summary);
                }
            }

            Slides = slides.AsReadOnly();
        }

        return affected.AsReadOnly();
    }

    /// <summary>Puts the numbers of findings into the slides.</summary>
    internal void SetLint(Func<uint, LintCounts?> countsOf)
    {
        SlideSummary[]? slides = null;
        for (int i = 0; i < Slides.Count; i++)
        {
            SlideSummary slide = Slides[i];
            LintCounts counts = countsOf(slide.Ref.Scope.Id) ?? s_noFindings;
            if (counts != slide.Lint)
            {
                slides ??= [.. Slides];
                slides[i] = slide with { Lint = counts };
                _slides[slide.Ref.Scope.Id] = slides[i];
            }
        }

        if (slides is not null)
        {
            Slides = new ReadOnlyCollection<SlideSummary>(slides);
        }
    }

    private void Read(Presentation presentation, long version, List<Slide> slides, List<ElementRef> refs)
    {
        // The view of agents has the title as it is cut and cleaned for them, and so front ends show the same one.
        var options = new DescribeOptions(DetailLevel.Outline, slides.Count == presentation.Slides.Count ? null : refs, IncludeNotes: false, IncludeHidden: true);
        var texts = new Dictionary<uint, (string? Title, string? Layout)>(slides.Count);
        foreach (DeckViewValue value in presentation.Describe(options).Deck["slides"].AsArray())
        {
            DeckViewNode node = value.AsNode();
            string? title = node.TryGetField("title", out DeckViewValue? text) && text.AsString() is { Length: > 0 } words ? words : null;
            string? layout = node.TryGetField("layout", out DeckViewValue? binding) && binding.AsObject().TryGetValue("name", out DeckViewValue? name) ? name.AsString() : null;
            texts[node.Ref.Scope.Id] = (title, layout);
        }

        foreach (Slide slide in slides)
        {
            (string? title, string? layout) = texts.GetValueOrDefault(slide.Id);
            LintCounts lint = _slides.TryGetValue(slide.Id, out SlideSummary? known) ? known.Lint : s_noFindings;
            _slides[slide.Id] = new SlideSummary
            {
                Ref = known?.Ref ?? new ElementRef(RefScope.Slide(slide.Id)),
                Index = slide.Index + 1,
                Title = title,
                Hidden = slide.Hidden,
                Layout = layout,
                Rev = version,
                Lint = lint,
            };
        }
    }
}
