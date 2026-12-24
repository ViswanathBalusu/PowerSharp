// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp;

/// <summary>
/// The sections of a presentation in slide order (spec 07 section 3.4, FR-DOM-140 to FR-DOM-150). The sections partition the slide
/// sequence into contiguous runs; a presentation either has no sections or has sections that cover every slide exactly once
/// (INV-DOM-5). The presentation owns the sections: a section's <see cref="ModelNode.Parent"/> is <see langword="null"/> and its
/// <see cref="ModelNode.Presentation"/> is the presentation.
/// </summary>
/// <remarks>
/// <para>
/// The collection is never <see langword="null"/>; a presentation without sections has an empty one. It is a list of the sections
/// in slide order; <c>IndexOf</c> gives the position of a section. The runs behind the sections, and the lookup from a slide to
/// its section, are kept by the section index (<c>SectionIndex</c>).
/// </para>
/// <para>
/// Every operation keeps INV-DOM-5 and is one mutation of the presentation: the version increases once, observers see one change, and
/// a transaction rolls the whole operation back. An operation that is refused changes nothing. <see cref="Add"/>, <see cref="AddEmpty"/>
/// and <see cref="Append"/> create sections; <see cref="Remove"/> and <see cref="Clear"/> remove them; <see cref="Move"/> and
/// <see cref="MoveSlides"/> reorder slides and sections together. When the presentation has slides but no sections, the operations
/// that need sections to exist (<see cref="AddEmpty"/>, <see cref="Append"/>) first create a section named "Default Section" that holds
/// every slide, so that the sections keep covering all slides. The number of sections is limited by <c>MaxSections</c>.
/// </para>
/// <para>
/// New sections get a deterministic GUID from the ID seed of the presentation (FR-DOM-150) and the next ref number (FR-DOM-174).
/// Both counters only increase: an ID or number that was handed out is not handed out again, also when the section was removed or its
/// creation was undone. Only the rollback of a transaction (a dry run, a rejected batch) sets them back, so that the next run gives the
/// same ones. The maintenance of the runs when slides are inserted, moved and removed is done by
/// the slide collection through the section index (spec 07 section 6.5, T07.03.03). The format readers create the sections they read
/// through <c>CreateSection</c> and the collection's internal attach methods.
/// </para>
/// </remarks>
public sealed class SectionCollection : ModelCollection<Section>
{
    /// <summary>The name of the section that holds the slides of a presentation that had slides but no sections (FR-DOM-142).</summary>
    internal const string DefaultSectionName = "Default Section";

    private static readonly ResourceLimits s_defaultLimits = new();

    private readonly Presentation _presentation;
    private readonly SectionIndex _index;
    private int _lastRefNumber;

    /// <summary>Initializes the empty section collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the sections.</param>
    internal SectionCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
        _index = new SectionIndex(this, presentation);
        Limits = s_defaultLimits;
    }

    /// <summary>Gets the index of the runs of the sections.</summary>
    internal SectionIndex Index => _index;

    /// <summary>
    /// Gets or sets the limits that apply to the sections (<c>MaxSections</c>). The readers of a file set them from the limits of the
    /// load; the defaults apply otherwise.
    /// </summary>
    internal ResourceLimits Limits { get; set; }

    /// <summary>
    /// Starts a new section at <paramref name="firstSlide"/> by splitting the section that contains it (FR-DOM-142): the new section
    /// takes <paramref name="firstSlide"/> and the slides after it that were in that section, and is inserted after it. When
    /// <paramref name="firstSlide"/> is the first slide of its section, that section stays and becomes empty. When the presentation has
    /// no sections, the slides before <paramref name="firstSlide"/>, if any, first get a section named "Default Section", and the new
    /// section takes the rest of the slides.
    /// </summary>
    /// <param name="name">The name of the new section; it may be empty and need not be unique.</param>
    /// <param name="firstSlide">The slide the new section starts at.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="firstSlide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="firstSlide"/> is not one of the slides of the presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation would have more sections than <c>MaxSections</c>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    public Section Add(string name, Slide firstSlide)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(firstSlide);
        SlideCollection slides = _presentation.Slides;
        int position = slides.IndexOf(firstSlide);
        if (position < 0)
        {
            throw new ArgumentException("The slide is not one of the slides of this presentation.", nameof(firstSlide));
        }

        bool withDefault = Count == 0 && position > 0;
        int host = Count == 0 ? -1 : _index.FindSectionIndex(position);
        if (Count != 0 && host < 0)
        {
            throw new InvalidOperationException("The sections do not cover the slide at position " + position + ".");
        }

        EnsureRoom(withDefault ? 2 : 1);
        using var edit = new Edit(_presentation);
        if (Count == 0)
        {
            if (withDefault)
            {
                AttachLast(NewRun(DefaultSectionName, 0, position));
            }

            Section first = NewRun(name, position, slides.Count - position);
            AttachLast(first);
            return first;
        }

        Section hostSection = this[host];
        int staying = position - hostSection.Start;
        Section added = NewRun(name, position, hostSection.Count - staying);
        hostSection.SetRun(hostSection.Start, staying);
        AttachAt(host + 1, added);
        return added;
    }

    /// <summary>
    /// Creates an empty section at the section position <paramref name="index"/> (FR-DOM-143). When the presentation has slides but no
    /// sections, a section named "Default Section" that holds every slide is created first, and <paramref name="index"/> counts the
    /// sections from then on (0 puts the new section before it, 1 after it).
    /// </summary>
    /// <param name="name">The name of the new section; it may be empty and need not be unique.</param>
    /// <param name="index">The position among the sections, from 0 to the number of sections inclusive.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of sections.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation would have more sections than <c>MaxSections</c>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    public Section AddEmpty(string name, int index)
    {
        ArgumentNullException.ThrowIfNull(name);
        bool withDefault = Count == 0 && _presentation.Slides.Count > 0;
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, withDefault ? 1 : Count);
        EnsureRoom(withDefault ? 2 : 1);
        using var edit = new Edit(_presentation);
        if (withDefault)
        {
            AttachLast(NewRun(DefaultSectionName, 0, _presentation.Slides.Count));
        }

        Section added = NewRun(name, 0, 0);
        AttachAt(index, added);
        return added;
    }

    /// <summary>
    /// Creates an empty section after the last one (FR-DOM-143); the same as <see cref="AddEmpty"/> at the end. When the presentation
    /// has slides but no sections, the slides stay in a new section named "Default Section" in front of it.
    /// </summary>
    /// <param name="name">The name of the new section; it may be empty and need not be unique.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation would have more sections than <c>MaxSections</c>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    public Section Append(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        bool withDefault = Count == 0 && _presentation.Slides.Count > 0;
        return AddEmpty(name, withDefault ? 1 : Count);
    }

    /// <summary>
    /// Removes <paramref name="section"/> (FR-DOM-144, FR-DOM-145). With <see cref="SectionRemoval.KeepSlides"/> its slides join the
    /// previous section, or the next one when it is the first; removing the last remaining section leaves the presentation without
    /// sections. With <see cref="SectionRemoval.DeleteSlides"/> its slides are deleted too, in slide order, each with the
    /// slide-removal cascade (spec 07 section 6.6, FR-DOM-024); the other sections keep their slides.
    /// </summary>
    /// <param name="section">A section of this collection.</param>
    /// <param name="mode">What happens to the slides of the section; the default keeps them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="section"/> is not one of the sections of this presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    public void Remove(Section section, SectionRemoval mode = SectionRemoval.KeepSlides)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (mode is not (SectionRemoval.KeepSlides or SectionRemoval.DeleteSlides))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The section removal mode is not defined.");
        }

        int index = RequireIndex(section, nameof(section));
        using var edit = new Edit(_presentation);
        if (mode == SectionRemoval.DeleteSlides)
        {
            // Each removal takes one slide out of the run through the slide collection, which keeps the counts; the section is empty
            // when the last slide is gone.
            SlideCollection slides = _presentation.Slides;
            int start = section.Start;
            int count = section.Count;
            for (int i = 0; i < count; i++)
            {
                _ = slides.DetachAt(start);
            }
        }
        else if (Count > 1)
        {
            int count = section.Count;
            if (index > 0)
            {
                Section previous = this[index - 1];
                previous.SetRun(previous.Start, previous.Count + count);
            }
            else
            {
                Section next = this[1];
                next.SetRun(section.Start, next.Count + count);
            }
        }

        _ = DetachAt(index);
    }

    /// <summary>
    /// Moves <paramref name="section"/> with all its slides, as one block, so that it is at section position <paramref name="newIndex"/>
    /// afterwards (FR-DOM-146). The slides of the other sections keep their order. Moving a section to its own position changes nothing.
    /// </summary>
    /// <param name="section">A section of this collection.</param>
    /// <param name="newIndex">The position among the sections after the move, from 0 to the number of sections minus 1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="section"/> is not one of the sections of this presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newIndex"/> is negative or not less than the number of sections.</exception>
    public void Move(Section section, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(section);
        int index = RequireIndex(section, nameof(section));
        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, Count);
        if (index == newIndex)
        {
            return;
        }

        var order = new List<Section>(Count);
        order.AddRange(this);
        order.RemoveAt(index);
        order.Insert(newIndex, section);
        int oldStart = section.Start;
        int length = section.Count;
        int newStart = 0;
        for (int i = 0; i < newIndex; i++)
        {
            newStart += order[i].Count;
        }

        using var edit = new Edit(_presentation);
        using SectionIndex.Suspension suspension = _index.Suspend();
        int running = 0;
        foreach (Section ordered in order)
        {
            ordered.SetRun(running, ordered.Count);
            running += ordered.Count;
        }

        _ = MoveItem(index, newIndex);
        MoveSlideBlock(oldStart, length, newStart);
    }

    /// <summary>
    /// Moves <paramref name="slides"/> into <paramref name="target"/> (FR-DOM-147). The slides leave their sections and are placed next
    /// to each other, in the order they have in the presentation, at the start of the target (<paramref name="indexInSection"/> 0), at
    /// its end (<see langword="null"/>, the default) or at <paramref name="indexInSection"/>, which counts the slides the target keeps:
    /// the first moved slide ends up at that position among them. The slide order of the presentation changes accordingly; slides that
    /// are not moved keep their relative order. Moving slides to where they already are changes nothing.
    /// </summary>
    /// <param name="slides">Distinct slides of the presentation; an empty list changes nothing.</param>
    /// <param name="target">A section of this collection.</param>
    /// <param name="indexInSection">The position among the slides that stay in the target, from 0 to their number; <see langword="null"/> for the end.</param>
    /// <exception cref="ArgumentNullException"><paramref name="slides"/>, one of its items or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A slide is not one of the slides of the presentation or is listed twice, or <paramref name="target"/> is not one of the sections of
    /// this presentation.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="indexInSection"/> is negative or greater than the number of slides the target keeps.</exception>
    public void MoveSlides(IReadOnlyList<Slide> slides, Section target, int? indexInSection = null)
    {
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(target);
        int targetIndex = RequireIndex(target, nameof(target));
        SlideCollection all = _presentation.Slides;
        int[] positions = all.PositionsOf(slides, nameof(slides));
        int moved = positions.Length;
        int targetStart = target.Start;
        int targetEnd = targetStart + target.Count;
        int movedBeforeTarget = 0;
        int movedInTarget = 0;
        foreach (int p in positions)
        {
            if (p < targetStart)
            {
                movedBeforeTarget++;
            }
            else if (p < targetEnd)
            {
                movedInTarget++;
            }
        }

        int kept = target.Count - movedInTarget;
        int at = indexInSection ?? kept;
        if (at < 0 || at > kept)
        {
            throw new ArgumentOutOfRangeException(nameof(indexInSection), at, "The position must be from 0 to " + kept + ", the number of slides the target keeps.");
        }

        if (moved == 0)
        {
            return;
        }

        // The block's position among the slides that are not moved: the target's first kept slide plus the position in the target.
        int blockStart = targetStart - movedBeforeTarget + at;
        if (movedInTarget == moved && positions[moved - 1] - positions[0] == moved - 1 && positions[0] == blockStart)
        {
            return;
        }

        int[] counts = new int[Count];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = this[i].Count;
        }

        foreach (int p in positions)
        {
            counts[_index.FindSectionIndex(p)]--;
        }

        counts[targetIndex] += moved;

        using var edit = new Edit(_presentation);
        using SectionIndex.Suspension suspension = _index.Suspend();
        if (positions[0] == blockStart && positions[moved - 1] - positions[0] == moved - 1)
        {
            // Only the border of the sections moves. No slide reports that change, so the section does, or a save would keep the old list.
            target.MoveBorder(counts[targetIndex]);
            _index.SetCounts(counts);
            return;
        }

        _index.SetCounts(counts);
        all.MoveBlock(positions, blockStart);
    }

    /// <summary>Removes every section and keeps every slide (FR-DOM-149). Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        DetachAll();
    }

    /// <summary>
    /// Creates a detached, empty section with a new deterministic ID and the next ref number (FR-DOM-150, FR-DOM-174). The section
    /// joins the presentation when it is attached.
    /// </summary>
    /// <param name="name">The name; it may be empty and need not be unique.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    internal Section CreateSection(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int refNumber = AllocateRefNumber();
        return new Section(_presentation, _presentation.Ids.NewSectionId(), refNumber, name);
    }

    /// <summary>
    /// Creates a detached, empty section for a section read from a file: it keeps <paramref name="id"/> when that GUID is usable
    /// (not empty and not used by another section of the presentation), else it gets a new deterministic one, and it takes the next
    /// ref number, so that sections read in document order are numbered in document order (FR-DOM-174).
    /// </summary>
    /// <param name="id">The GUID of <c>p14:section@id</c>.</param>
    /// <param name="name">The name.</param>
    /// <param name="idKept"><see langword="true"/> when the section has <paramref name="id"/>; <see langword="false"/> when it was replaced.</param>
    /// <returns>The new section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 ref numbers are used.</exception>
    internal Section CreateSection(Guid id, string name, out bool idKept)
    {
        ArgumentNullException.ThrowIfNull(name);
        int refNumber = AllocateRefNumber();
        idKept = id != Guid.Empty && _presentation.Ids.TryReserveGuid(id);
        return new Section(_presentation, idKept ? id : _presentation.Ids.NewSectionId(), refNumber, name);
    }

    /// <summary>
    /// Creates the sections again with the IDs that they have in another version of the presentation, for a merge (spec 40 FR-ENH-010). The names and the slides stay; the ref numbers are new. An ID that something
    /// else of this presentation has gives way to a new one.
    /// </summary>
    /// <param name="ids">The ID of each section, in order.</param>
    /// <param name="released">The IDs of sections that this presentation had and has no longer.</param>
    /// <exception cref="ArgumentException">There is not one ID per section.</exception>
    internal void Reidentify(IReadOnlyList<Guid> ids, IReadOnlyCollection<Guid> released)
    {
        if (ids.Count != Count)
        {
            throw new ArgumentException("There must be one ID per section.", nameof(ids));
        }

        Section[] old = [.. this];
        HashSet<Guid> free = [.. released, .. old.Select(static section => section.Id)];
        using var edit = new Edit(_presentation);
        DetachAll();
        for (int i = 0; i < old.Length; i++)
        {
            // Those of the sections that are replaced here are free as well, once each.
            bool isFree = free.Remove(ids[i]) || (ids[i] != Guid.Empty && _presentation.Ids.TryReserveGuid(ids[i]));
            Guid id = isFree ? ids[i] : _presentation.Ids.NewSectionId();
            var section = new Section(_presentation, id, AllocateRefNumber(), old[i].Name);
            section.SetRun(old[i].Start, old[i].Count);
            AttachLast(section);
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(Section item)
    {
        if (!ReferenceEquals(item.HomePresentation, _presentation))
        {
            throw new InvalidOperationException(
                "Cannot attach " + item.DiagnosticName + ": it was created for another presentation. A section belongs to the presentation it was created for.");
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(Section item)
    {
        // While a journal undoes a change, it writes the journaled run fields back itself; recomputing here would change fields it
        // does not know about.
        if (!IsUndoing)
        {
            _index.Recompute(0);
        }
    }

    /// <inheritdoc/>
    private protected override void OnDetached(Section item)
    {
        // The detached section keeps its run, so that putting it back (an undo) restores the partition the caller had.
        if (!IsUndoing)
        {
            _index.Recompute(0);
            _ = ZoomTargetTracker.OnTargetRemoved(_presentation, item);
        }
    }

    // Moves the block of `length` slides that starts at `oldStart` so that it starts at `newStart`, over the slides in between, which
    // keep their order; the block keeps its order too. The slides move one at a time, the one next to the destination first.
    private void MoveSlideBlock(int oldStart, int length, int newStart)
    {
        if (length == 0 || oldStart == newStart)
        {
            return;
        }

        SlideCollection slides = _presentation.Slides;
        if (newStart > oldStart)
        {
            for (int j = length - 1; j >= 0; j--)
            {
                _ = slides.MoveItem(oldStart + j, newStart + j);
            }
        }
        else
        {
            for (int j = 0; j < length; j++)
            {
                _ = slides.MoveItem(oldStart + j, newStart + j);
            }
        }
    }

    // A detached section whose run is set, for the operations that create sections with slides.
    private Section NewRun(string name, int start, int count)
    {
        Section section = CreateSection(name);
        section.SetRun(start, count);
        return section;
    }

    private int RequireIndex(Section section, string parameterName)
    {
        int index = IndexOf(section);
        if (index < 0)
        {
            throw new ArgumentException("The section is not one of the sections of this presentation.", parameterName);
        }

        return index;
    }

    private void EnsureRoom(int adding)
    {
        long limit = Limits.MaxSections;
        long wanted = (long)Count + adding;
        if (wanted > limit)
        {
            Reporter().ThrowLimitExceeded(LimitIds.MaxSections, limit, wanted);
        }
    }

    private DiagnosticsReporter Reporter()
    {
        return _presentation.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
    }

    private int AllocateRefNumber()
    {
        if (_lastRefNumber == int.MaxValue)
        {
            throw new InvalidOperationException("The presentation has used every section ref number.");
        }

        int previous = _lastRefNumber++;
        ModelJournal.FindAllocators(_presentation)?.CounterAdvanced(this, ref _lastRefNumber, previous);
        return _lastRefNumber;
    }

    // One edit of the sections as one change of the presentation: the guard of concurrent mutation is held and the changes are
    // recorded once, when the edit ends (also when it ends with an exception, having changed something).
    private readonly ref struct Edit
    {
        private readonly Presentation _presentation;
        private readonly PresentationVersion _stamp;
        private readonly MutationScope _mutation;

        internal Edit(Presentation presentation)
        {
            _presentation = presentation;
            _stamp = presentation.VersionStamp;
            _mutation = MutationScope.Begin(_stamp);
            _stamp.BeginBatch();
        }

        public void Dispose()
        {
            _stamp.EndBatch(_presentation, changed: false);
            _mutation.Dispose();
        }
    }
}
