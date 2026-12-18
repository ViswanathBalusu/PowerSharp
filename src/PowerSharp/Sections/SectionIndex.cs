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
/// presentation then keeps no sections at all (INV-DOM-5 holds when sections are absent). The maintenance of the runs when slides
/// are inserted, moved and removed is T07.03.03; the section operations are T07.03.02.
/// </para>
/// <para>Like the model it indexes, the index is not thread-safe for mutation (spec 01 section 8).</para>
/// </remarks>
internal sealed class SectionIndex
{
    private readonly SectionCollection _sections;
    private readonly Presentation _presentation;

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
