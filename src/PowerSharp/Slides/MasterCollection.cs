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

    /// <summary>
    /// Removes a master with its layouts (FR-DOM-047). Slides that use one of them are first bound to a layout of
    /// <paramref name="reassignTo"/>: the first of the same type, else of the same name, else the first one. The type is not
    /// compared for custom layouts, which have no kind in common.
    /// </summary>
    /// <param name="master">A master of the presentation.</param>
    /// <param name="reassignTo">The master for the slides that use the removed one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The master is not one of this collection, or <paramref name="reassignTo"/> is the
    /// removed master or not one of this collection.</exception>
    /// <exception cref="InvalidOperationException">Slides use the master and <paramref name="reassignTo"/> is
    /// <see langword="null"/> or has no layout, or it is the only master (INV-DOM-3).</exception>
    public void Remove(SlideMaster master, SlideMaster? reassignTo = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        int index = IndexOf(master);
        if (index < 0)
        {
            throw new ArgumentException("The master is not one of the masters of this presentation.", nameof(master));
        }

        if (reassignTo is not null && (ReferenceEquals(reassignTo, master) || !Contains(reassignTo)))
        {
            throw new ArgumentException("Slides can be reassigned only to another master of this presentation.", nameof(reassignTo));
        }

        if (Count == 1)
        {
            throw new InvalidOperationException("A presentation keeps at least one master.");
        }

        Slide[] slides = [.. master.DependentSlides];
        if (slides.Length > 0 && (reassignTo is null || reassignTo.Layouts.Count == 0))
        {
            throw new InvalidOperationException("Slides use the master; give reassignTo, a master with layouts that they use instead.");
        }

        foreach (Slide slide in slides)
        {
            SlideLayout old = slide.Layout!;
            SlideLayout target = (old.LayoutType is SlideLayoutType.Custom or SlideLayoutType.Unknown ? null : reassignTo!.Layouts.FindByType(old.LayoutType))
                ?? (old.Name is { Length: > 0 } name ? reassignTo!.Layouts.FindByName(name) : null)
                ?? reassignTo!.Layouts[0];
            slide.ApplyLayout(target);
        }

        _ = DetachAt(index);
    }

    /// <summary>Removes the master at a position; see <see cref="Remove"/>. A master that slides use is not removed.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the position of a master.</exception>
    /// <exception cref="InvalidOperationException">Slides use the master, or it is the only one.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        Remove(this[index]);
    }

    /// <summary>
    /// Removes the masters none of whose layouts a slide uses, keeping at least one master (FR-DOM-046).
    /// </summary>
    /// <param name="ignorePreserve">Whether <see cref="SlideMaster.Preserve">preserved</see> masters are removed too.</param>
    /// <returns>The number of masters removed.</returns>
    public int RemoveUnused(bool ignorePreserve = false)
    {
        List<SlideMaster> unused = FindUnused(ignorePreserve);
        foreach (SlideMaster master in unused)
        {
            _ = DetachItem(master);
        }

        return unused.Count;
    }

    // What RemoveUnused removes, in order; when every master would go, the first one stays.
    internal List<SlideMaster> FindUnused(bool ignorePreserve)
    {
        var unused = new List<SlideMaster>();
        foreach (SlideMaster master in this)
        {
            if ((ignorePreserve || !master.Preserve) && master.DependentSlides.Count == 0)
            {
                unused.Add(master);
            }
        }

        if (unused.Count > 0 && unused.Count == Count)
        {
            unused.RemoveAt(0);
        }

        return unused;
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
