// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// What a run has changed since a person last approved something (D-141). The limits of the policy hold for all of it together, so that a large change cannot be made in small
/// pieces that nobody is asked about.
/// </summary>
internal sealed class RunImpact
{
    private readonly HashSet<ElementRef> _changed = [];
    private readonly HashSet<ElementRef> _made = [];

    /// <summary>Gets how many slides were changed.</summary>
    internal int ChangedSlides => _changed.Count;

    /// <summary>Gets how many elements were deleted.</summary>
    internal int DeletedElements { get; private set; }

    /// <summary>Counts the slides that would be changed after a further change. Slides that the run itself has made are not among them.</summary>
    internal int CountChangedSlides(ChangeImpact impact)
    {
        return _changed.Count + impact.Slides.Count(slide => slide.Change == SlideChangeKind.Changed && !_made.Contains(slide.Slide) && !_changed.Contains(slide.Slide));
    }

    /// <summary>Notes a change that was made.</summary>
    /// <param name="impact">What it did.</param>
    /// <param name="isApproved">Whether a person has approved it. Such a person has seen the deck as it is, so the count begins anew.</param>
    internal void Note(ChangeImpact impact, bool isApproved)
    {
        foreach (SlideImpact slide in impact.Slides)
        {
            if (slide.Change == SlideChangeKind.Created)
            {
                _ = _made.Add(slide.Slide);
            }
            else if (slide.Change == SlideChangeKind.Changed && !_made.Contains(slide.Slide))
            {
                _ = _changed.Add(slide.Slide);
            }
        }

        DeletedElements += impact.DeletedElements;
        if (isApproved)
        {
            _changed.Clear();
            DeletedElements = 0;
        }
    }
}
