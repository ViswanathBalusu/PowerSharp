// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents;

/// <summary>What a batch would do to a deck, computed by the host from its dry run (spec 41 section 6.4).</summary>
/// <param name="Slides">The slides that would be new, gone or different, in the order in which the batch touches them. Their places in the deck are not known here.</param>
/// <param name="DeletedElements">How many elements would be gone, without those slides.</param>
/// <param name="IsBeyondSlides">Whether something would change that is not on a slide: a master, a layout, the theme, the slide size, the properties of the deck.</param>
internal sealed record ChangeImpact(IReadOnlyList<SlideImpact> Slides, int DeletedElements, bool IsBeyondSlides)
{
    /// <summary>Gets the number of slides that would be gone.</summary>
    internal int DeletedSlides => Count(SlideChangeKind.Deleted);

    /// <summary>Gets the number of slides that were there before and would look different.</summary>
    internal int ChangedSlides => Count(SlideChangeKind.Changed);

    internal int Count(SlideChangeKind change)
    {
        return Slides.Count(slide => slide.Change == change);
    }
}

/// <summary>Computes the impact of a dry run. What it does not know counts as far-reaching.</summary>
internal static class ImpactAnalyzer
{
    internal static ChangeImpact Analyze(ApplyResult dryRun)
    {
        var slides = new List<Touched>();
        int deletedElements = 0;
        bool isBeyond = false;
        bool isNamed = false;
        foreach (OperationResult operation in dryRun.Operations)
        {
            isNamed |= operation.Created.Count + operation.Changed.Count + operation.Deleted.Count > 0;
            deletedElements += operation.Deleted.Count(static item => !IsSlide(item));
            Note(operation.Created, SlideChangeKind.Created);
            Note(operation.Changed, SlideChangeKind.Changed);
            Note(operation.Deleted, SlideChangeKind.Deleted);
        }

        // A change that no operation names could be anything.
        isBeyond |= !isNamed && dryRun.VersionAfter != dryRun.VersionBefore;

        // A slide that the batch makes and takes away again was never there for anybody.
        return new ChangeImpact(
            [.. slides.Where(static slide => !(slide.IsCreated && slide.IsDeleted)).Select(static slide => slide.ToImpact())], deletedElements, isBeyond);

        void Note(IReadOnlyList<ElementRef> items, SlideChangeKind change)
        {
            foreach (ElementRef item in items)
            {
                if (item.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Notes)
                {
                    var reference = new ElementRef(RefScope.Slide(item.Scope.Id));
                    Touched? slide = slides.Find(known => known.Slide == reference);
                    if (slide is null)
                    {
                        slides.Add(slide = new Touched(reference));
                    }

                    slide.Note(item, change, IsSlide(item));
                }
                else if (item.Scope.Kind != RefScopeKind.Section)
                {
                    isBeyond = true;
                }
            }
        }
    }

    private static bool IsSlide(ElementRef item)
    {
        return item.Scope.Kind == RefScopeKind.Slide && item.Steps.Count == 0 && item.Range is null;
    }

    private sealed class Touched(ElementRef slide)
    {
        private readonly HashSet<ElementRef> _created = [];
        private readonly HashSet<ElementRef> _changed = [];
        private readonly HashSet<ElementRef> _deleted = [];

        internal ElementRef Slide { get; } = slide;

        internal bool IsCreated { get; private set; }

        internal bool IsDeleted { get; private set; }

        internal void Note(ElementRef item, SlideChangeKind change, bool isSlide)
        {
            if (isSlide)
            {
                IsCreated |= change == SlideChangeKind.Created;
                IsDeleted |= change == SlideChangeKind.Deleted;
                return;
            }

            _ = (change switch { SlideChangeKind.Created => _created, SlideChangeKind.Changed => _changed, _ => _deleted }).Add(item);
        }

        internal SlideImpact ToImpact()
        {
            SlideChangeKind change = IsCreated ? SlideChangeKind.Created : IsDeleted ? SlideChangeKind.Deleted : SlideChangeKind.Changed;
            _changed.ExceptWith(_created);
            return new SlideImpact(Slide, change, null, _created.Count, _changed.Count, _deleted.Count);
        }
    }
}
