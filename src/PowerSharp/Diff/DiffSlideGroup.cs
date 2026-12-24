// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>The changes of a <see cref="DeckDiff"/> that are about one slide, with everything on it, its notes and its comments.</summary>
/// <param name="Slide">The slide, or <see langword="null"/> when the diff does not describe it.</param>
/// <param name="Ref">The ref of the slide in the after deck, or in the before deck when its first change has no other.</param>
/// <param name="Changes">Its changes, in the order of the diff.</param>
internal sealed record DiffSlideGroup(DiffSlide? Slide, ElementRef Ref, IReadOnlyList<DiffChange> Changes)
{
    /// <summary>Groups changes by slide.</summary>
    /// <param name="diff">The diff.</param>
    /// <returns>The slides in the order in which their first change stands, and the changes that are about no slide.</returns>
    internal static (IReadOnlyList<DiffSlideGroup> Slides, IReadOnlyList<DiffChange> Deck) Of(DeckDiff diff)
    {
        var groups = new List<(DiffSlide? Slide, ElementRef Ref, List<DiffChange> Changes)>();
        var bySlide = new Dictionary<ElementRef, int>();
        var byBefore = new Dictionary<ElementRef, DiffSlide>();
        var byAfter = new Dictionary<ElementRef, DiffSlide>();
        foreach (DiffSlide slide in diff.Slides)
        {
            if (slide.BeforeRef is { } before)
            {
                _ = byBefore.TryAdd(before, slide);
            }

            if (slide.AfterRef is { } after)
            {
                _ = byAfter.TryAdd(after, slide);
            }
        }

        var deck = new List<DiffChange>();
        foreach (DiffChange change in diff.Changes)
        {
            ElementRef? slideRef = SlideOf(change.AfterRef) ?? SlideOf(change.BeforeRef);
            if (slideRef is null)
            {
                deck.Add(change);
                continue;
            }

            DiffSlide? slide = (change.AfterRef is null ? byBefore : byAfter).GetValueOrDefault(slideRef);

            // What was removed from a slide that is still there stands with the other changes of that slide. The two decks can use one ref for different slides.
            ElementRef key = slide?.AfterRef ?? slideRef;
            bool isRemovedSlide = change.AfterRef is null && slide?.AfterRef is null && slide is not null;
            if (isRemovedSlide || !bySlide.TryGetValue(key, out int index))
            {
                index = isRemovedSlide ? groups.FindIndex(group => ReferenceEquals(group.Slide, slide)) : -1;
                if (index < 0)
                {
                    index = groups.Count;
                    groups.Add((slide, slideRef, []));
                    if (!isRemovedSlide)
                    {
                        bySlide.Add(key, index);
                    }
                }
            }

            groups[index].Changes.Add(change);
        }

        return ([.. groups.Select(static group => new DiffSlideGroup(group.Slide, group.Ref, group.Changes))], deck);
    }

    /// <summary>Gets the slide that a ref is on, or <see langword="null"/>.</summary>
    internal static ElementRef? SlideOf(ElementRef? reference)
    {
        while (reference?.Parent is { } parent)
        {
            reference = parent;
        }

        return reference is { Scope.Kind: RefScopeKind.Slide } ? reference : null;
    }
}
