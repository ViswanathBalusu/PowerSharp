// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

/// <summary>
/// Gives the pages and shapes that theirs added the IDs that they have there when the merged deck does not use them, and records those that need another one (spec 40 FR-ENH-011, T40.04.03).
/// </summary>
internal sealed class IdRemapper(Presentation merged)
{
    private readonly List<RemappedRef> _remapped = [];

    /// <summary>Gets the elements with another ref.</summary>
    public IReadOnlyList<RemappedRef> Remapped => _remapped;

    /// <summary>Gives a new slide its ID. It is not one of the slides yet.</summary>
    public void Settle(Slide source, Slide copy)
    {
        if (merged.PageIds.TryReserve(PageKind.Slide, source.Id))
        {
            copy.AssignPageId(source.Id, null);
        }

        if (source.CreationId is { } creation && !merged.Slides.Any(slide => slide.CreationId == creation))
        {
            copy.CreationId = creation;
        }
    }

    /// <summary>Gives the shapes of an inserted copy their IDs.</summary>
    /// <param name="pairs">The shapes of theirs with their copies in the merged deck.</param>
    /// <param name="tree">The tree of the copies.</param>
    public void Settle(IEnumerable<(Shape Source, Shape Copy)> pairs, ShapeTree tree)
    {
        foreach ((Shape source, Shape copy) in pairs)
        {
            if (source.HasId && tree.TryGiveId(copy, source.Id))
            {
                copy.CreationId = source.CreationId;
            }

            if (ElementRef.TryOf(source, out ElementRef? from) && ElementRef.TryOf(copy, out ElementRef? to))
            {
                Record(from, to);
            }
        }
    }

    /// <summary>Records an element with another ref.</summary>
    public void Record(ElementRef theirs, ElementRef now)
    {
        if (!theirs.Equals(now))
        {
            _remapped.Add(new RemappedRef(theirs, now));
        }
    }
}
