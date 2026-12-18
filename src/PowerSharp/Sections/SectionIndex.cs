// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The partition index of the sections of one presentation: the ordered runs (section, first slide index, slide count) that
/// cover the slide sequence (spec 07 section 6.5, INV-DOM-5, FR-DOM-141).
/// </summary>
/// <remarks>
/// <para>
/// The runs live in the sections themselves (<see cref="Section.Start"/> and <see cref="Section.Count"/>) in the order of the
/// <see cref="SectionCollection"/>, so there is one source of truth and a transaction that restores those fields restores the
/// index with them. Starts never decrease from one section to the next and an empty section has the start of its successor, so
/// the section that contains slide <c>i</c> is the last section whose start is at most <c>i</c> and a binary search finds it in
/// O(log n) of the number of sections (<see cref="FindSectionIndex"/>, <see cref="SectionOf"/>).
/// </para>
/// <para>
/// A slide operation changes a count with <see cref="AdjustCount"/>, which shifts the starts of the later sections: O(number of
/// sections) per operation, as spec 07 section 6.5 states. Without sections the index is empty and every slide has no section; the
/// presentation then keeps no sections at all (INV-DOM-5 holds when sections are absent).
/// </para>
/// <para>
/// The slide collection reports every insertion, removal and move of a slide to <see cref="OnSlideInserted"/>,
/// <see cref="OnSlideRemoving"/> and <see cref="OnSlideMoved"/>, which keep the runs consistent with the slide order (spec 07
/// section 6.5, FR-DOM-141, FR-DOM-148): a new slide joins the section of its predecessor, or the first section at position 0; a
/// removed slide leaves its section, which stays even when it becomes empty; a moved slide leaves its section and joins the section of
/// its new predecessor. Each costs O(log n + number of sections) and changes only the run fields, which the journal of a transaction
/// writes back on rollback. An operation that rearranges slides and sections together (<c>SectionCollection.Move</c>,
/// <c>MoveSlides</c>) sets the final runs itself and holds a <see cref="Suspension"/> while it moves the slides.
/// </para>
/// <para>Like the model it indexes, the index is not thread-safe for mutation (spec 01 section 8).</para>
/// </remarks>
internal sealed class SectionIndex
{
    private readonly SectionCollection _sections;
    private readonly Presentation _presentation;

    // How many suspensions are open; while it is above 0 the slide hooks leave the runs alone.
    private int _suspended;

    /// <summary>Initializes the index of <paramref name="sections"/>.</summary>
    /// <param name="sections">The section collection whose runs the index maintains.</param>
    /// <param name="presentation">The presentation that owns the slides the runs cover.</param>
    internal SectionIndex(SectionCollection sections, Presentation presentation)
    {
        _sections = sections;
        _presentation = presentation;
    }

    /// <summary>Gets the number of slides the runs cover: 0 without sections, else the end of the last run.</summary>
    internal int Total
    {
        get
        {
            int count = _sections.Count;
            if (count == 0)
            {
                return 0;
            }

            Section last = _sections[count - 1];
            return last.Start + last.Count;
        }
    }

    /// <summary>
    /// Returns the position, among the sections, of the section that contains the slide at <paramref name="slideIndex"/>, in O(log n)
    /// of the number of sections.
    /// </summary>
    /// <param name="slideIndex">The zero-based position of a slide in the presentation's slides.</param>
    /// <returns>The index of the section, or -1 when there are no sections or the position lies outside the runs.</returns>
    internal int FindSectionIndex(int slideIndex)
    {
        int count = _sections.Count;
        if (count == 0 || slideIndex < 0 || slideIndex >= Total)
        {
            return -1;
        }

        // The last section whose start is at most slideIndex. Starts are non-decreasing and an empty section shares the start of
        // its successor, so the last such section is never empty: an empty one would end at its own start, which is then also the
        // start of a later section, or the end of all runs, and slideIndex lies before that end.
        int low = 0;
        int high = count - 1;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            if (_sections[middle].Start <= slideIndex)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Returns the section that contains the slide at <paramref name="slideIndex"/>.</summary>
    /// <param name="slideIndex">The zero-based position of a slide in the presentation's slides.</param>
    /// <returns>The section, or <see langword="null"/> when there are no sections or the position lies outside the runs.</returns>
    internal Section? SectionAt(int slideIndex)
    {
        int index = FindSectionIndex(slideIndex);
        return index < 0 ? null : _sections[index];
    }

    /// <summary>
    /// Returns the section of <paramref name="slide"/> (<see cref="Slide.Section"/>, FR-DOM-020): the lookup of the section is
    /// O(log n) of the number of sections, after the slide's position is read from the slide collection.
    /// </summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The section, or <see langword="null"/> when the presentation has no sections or the slide is not one of its slides.</returns>
    internal Section? SectionOf(Slide slide)
    {
        if (_sections.Count == 0 || !ReferenceEquals(slide.Positions, _presentation.Slides))
        {
            return null;
        }

        return SectionAt(slide.Index);
    }

    /// <summary>
    /// Stops <see cref="OnSlideInserted"/>, <see cref="OnSlideRemoving"/> and <see cref="OnSlideMoved"/> from changing the runs until
    /// the returned value is disposed. An operation that rearranges slides and sections together uses it so that it can set the final
    /// runs once, instead of having each slide step re-derive them.
    /// </summary>
    /// <returns>The suspension; dispose it when the slides have been moved.</returns>
    internal Suspension Suspend()
    {
        return new Suspension(this);
    }

    /// <summary>
    /// A slide was inserted at <paramref name="position"/> (spec 07 section 6.5, FR-DOM-148): it joins the section of the slide at
    /// <paramref name="position"/> - 1, or the first section when the position is 0. Does nothing without sections.
    /// </summary>
    /// <param name="position">The position of the new slide in the slides, after the insertion.</param>
    internal void OnSlideInserted(int position)
    {
        if (_suspended > 0 || _sections.Count == 0)
        {
            return;
        }

        AdjustCount(SectionForInsertion(position, _sections.Count - 1), 1);
    }

    /// <summary>
    /// A slide at <paramref name="position"/> is about to be removed: it leaves its section, which stays even when it becomes empty
    /// (spec 07 section 6.6). Does nothing without sections or when the position lies outside the runs.
    /// </summary>
    /// <param name="position">The position of the slide in the slides, before the removal.</param>
    internal void OnSlideRemoving(int position)
    {
        if (_suspended > 0 || _sections.Count == 0)
        {
            return;
        }

        int section = FindSectionIndex(position);
        if (section >= 0)
        {
            AdjustCount(section, -1);
        }
    }

    /// <summary>
    /// A slide moved from <paramref name="fromPosition"/> to <paramref name="toPosition"/> (spec 07 section 6.5): it leaves its
    /// section and joins the section of its new predecessor, or the first section when it moved to 0. The runs describe the slide
    /// order from before the move when this is called.
    /// </summary>
    /// <param name="fromPosition">The position before the move.</param>
    /// <param name="toPosition">The position after the move.</param>
    internal void OnSlideMoved(int fromPosition, int toPosition)
    {
        if (_suspended > 0 || _sections.Count == 0 || fromPosition == toPosition)
        {
            return;
        }

        int source = FindSectionIndex(fromPosition);
        if (source < 0)
        {
            return;
        }

        // The predecessor is the slide at toPosition - 1 once the moved slide is out of the order; the runs still describe the order
        // with it in, where that slide sits one place later when it was behind the moved one.
        int predecessorBefore = toPosition - 1 >= fromPosition ? toPosition : toPosition - 1;
        int target = toPosition == 0 ? 0 : SectionForInsertion(predecessorBefore + 1, _sections.Count - 1);
        if (target == source)
        {
            return;
        }

        AdjustCount(source, -1);
        AdjustCount(target, 1);
    }

    /// <summary>
    /// Sets the number of slides of every section and recomputes the starts, in one step: the runs a rearrangement of slides and
    /// sections ends with. The caller keeps the counts' sum equal to the number of slides.
    /// </summary>
    /// <param name="counts">One count per section, in section order.</param>
    /// <exception cref="ArgumentException">There is not one count per section, or a count is negative. Nothing changes.</exception>
    internal void SetCounts(ReadOnlySpan<int> counts)
    {
        if (counts.Length != _sections.Count)
        {
            throw new ArgumentException("There must be one count per section.", nameof(counts));
        }

        foreach (int count in counts)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count, nameof(counts));
        }

        for (int i = 0; i < counts.Length; i++)
        {
            Section section = _sections[i];
            section.SetRun(section.Start, counts[i]);
        }

        Recompute(0);
    }

    // The section that a slide inserted at position joins: the section of the slide before it, the first section at position 0, or
    // allback when the slide before it lies outside the runs.
    private int SectionForInsertion(int position, int fallback)
    {
        if (position <= 0)
        {
            return 0;
        }

        int section = FindSectionIndex(position - 1);
        return section < 0 ? fallback : section;
    }

    /// <summary>
    /// Adds <paramref name="delta"/> to the number of slides in the run of the section at <paramref name="sectionIndex"/> and shifts
    /// the starts of the later sections by the same amount: O(number of sections). The change is reported to an open transaction.
    /// </summary>
    /// <param name="sectionIndex">The position of the section among the sections.</param>
    /// <param name="delta">The change of the count; the new count must not be negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sectionIndex"/> is not the position of a section, or the new count would be negative. Nothing changes.
    /// </exception>
    internal void AdjustCount(int sectionIndex, int delta)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sectionIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sectionIndex, _sections.Count);
        Section section = _sections[sectionIndex];
        int count = checked(section.Count + delta);
        ArgumentOutOfRangeException.ThrowIfNegative(count, nameof(delta));
        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        section.SetRun(section.Start, count);
        Recompute(sectionIndex + 1);
    }

    /// <summary>
    /// Sets the starts of the sections from position <paramref name="from"/> on to the sum of the counts before them, so that the runs
    /// are contiguous; the first section starts at 0. O(number of sections after <paramref name="from"/>).
    /// </summary>
    /// <param name="from">The position of the first section whose start is recomputed; 0 recomputes all.</param>
    internal void Recompute(int from)
    {
        int count = _sections.Count;
        for (int i = Math.Max(from, 0); i < count; i++)
        {
            Section section = _sections[i];
            int start = i == 0 ? 0 : _sections[i - 1].Start + _sections[i - 1].Count;
            section.SetRun(start, section.Count);
        }
    }

    /// <summary>See <see cref="Suspend"/>.</summary>
    internal readonly ref struct Suspension
    {
        private readonly SectionIndex? _index;

        internal Suspension(SectionIndex index)
        {
            _index = index;
            index._suspended++;
        }

        /// <summary>Ends the suspension.</summary>
        public void Dispose()
        {
            if (_index is not null)
            {
                _index._suspended--;
            }
        }
    }

    /// <summary>
    /// Returns whether the runs satisfy INV-DOM-5 for a presentation of <paramref name="slideCount"/> slides: there are no sections, or
    /// the first run starts at 0, every run starts where the previous one ends, no count is negative and the runs end at
    /// <paramref name="slideCount"/>, so that every slide is in exactly one section, in slide order.
    /// </summary>
    /// <param name="slideCount">The number of slides of the presentation.</param>
    /// <returns><see langword="true"/> when the partition is valid.</returns>
    internal bool IsConsistent(int slideCount)
    {
        int count = _sections.Count;
        if (count == 0)
        {
            return true;
        }

        int expected = 0;
        for (int i = 0; i < count; i++)
        {
            Section section = _sections[i];
            if (section.Start != expected || section.Count < 0)
            {
                return false;
            }

            expected += section.Count;
        }

        return expected == slideCount;
    }
}
