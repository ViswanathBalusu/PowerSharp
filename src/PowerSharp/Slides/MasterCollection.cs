// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The slide masters of a presentation in file order (<c>p:sldMasterIdLst</c>, spec 07 sections 3.4 and 4.3,
/// IR-DOM-002). The presentation owns every master in it; each master owns its layouts (<see cref="SlideMaster.Layouts"/>).
/// </summary>
/// <remarks>
/// The collection is never <see langword="null"/>. Cloning, removing and cleaning up masters are added by T07.10.03 and the
/// cloning tasks of E07; the format readers attach the masters they read through the collection, which indexes each master
/// and its layouts by ID for <see cref="Presentation.FindById"/>.
/// </remarks>
public sealed class MasterCollection : ModelCollection<SlideMaster>
{
    private readonly Presentation _presentation;

    /// <summary>Initializes the empty master collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the masters.</param>
    internal MasterCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
    }

    /// <inheritdoc/>
    /// <summary>
    /// Adds a deep copy of a master of the presentation, with all its layouts and its theme, after the last master (FR-DOM-053, FR-DOM-054). The copy and its layouts
    /// have new IDs and creation IDs; slides stay on the originals. The call is one change.
    /// </summary>
    /// <param name="source">A master of this presentation.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="source"/> is of another presentation, or holds content that cannot be copied yet.</exception>
    public SlideMaster AddClone(SlideMaster source)
    {
        return InsertClone(Count, source);
    }

    /// <summary>Adds a copy like <see cref="AddClone"/>, at a position among the masters.</summary>
    /// <param name="index">The position, from 0 to <c>Count</c>.</param>
    /// <param name="source">A master of this presentation.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="source"/> is of another presentation, or holds content that cannot be copied yet.</exception>
    public SlideMaster InsertClone(int index, SlideMaster source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        if (!ReferenceEquals(source.HomePresentation, _presentation))
        {
            return _presentation.Importer.ImportMaster(source, index);
        }

        SlideMaster copy = PageCloner.Clone(source);
        AttachAt(index, copy);
        return copy;
    }

    private protected override void OnAttaching(SlideMaster item)
    {
        item.ThrowIfFromAnotherPresentation(_presentation);
        PageIndex index = _presentation.PageIndex;
        index.ThrowIfCannotAdd(item);

        // The layouts were checked against the range of their kind when they joined the master, but not against the index
        // or each other while the master was detached: masters and layouts share one ID space (INV-DOM-2).
        var ids = new HashSet<uint> { item.PageId };
        foreach (SlideLayout layout in item.Layouts)
        {
            index.ThrowIfCannotAdd(layout);
            if (!ids.Add(layout.PageId))
            {
                throw PageIndex.DuplicateId(layout, FindInMaster(item, layout.PageId, layout)!);
            }
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(SlideMaster item)
    {
        PageIndex index = _presentation.PageIndex;
        index.Add(item);
        foreach (SlideLayout layout in item.Layouts)
        {
            index.Add(layout);
        }
    }

    /// <inheritdoc/>
    private protected override void OnDetached(SlideMaster item)
    {
        PageIndex index = _presentation.PageIndex;
        foreach (SlideLayout layout in item.Layouts)
        {
            index.Remove(layout);
        }

        index.Remove(item);
    }

    // The master or the first layout of it, other than the given layout, that has the ID.
    private static SlideBase? FindInMaster(SlideMaster master, uint id, SlideLayout except)
    {
        if (master.PageId == id)
        {
            return master;
        }

        foreach (SlideLayout layout in master.Layouts)
        {
            if (!ReferenceEquals(layout, except) && layout.PageId == id)
            {
                return layout;
            }
        }

        return null;
    }
}
