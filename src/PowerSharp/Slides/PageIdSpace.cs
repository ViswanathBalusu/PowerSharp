// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// The two ID spaces of a presentation's pages (spec 07 INV-DOM-2): slide IDs, 256 to 2,147,483,647 (<c>ST_SlideId</c>),
/// and one space shared by masters and layouts, 2,147,483,648 to 4,294,967,295 (<c>ST_SlideMasterId</c>,
/// <c>ST_SlideLayoutId</c>). It allocates the IDs of new pages and reserves the IDs read from files (FR-DOM-021, FR-DOM-042).
/// </summary>
/// <remarks>
/// <para>
/// Each space is an <see cref="IdAllocator"/> that never forgets an ID: a new ID is one greater than the largest ID ever
/// used in the space; only when the top of the space is used does it take the lowest value never used, and when every value
/// is used it throws <see cref="ResourceLimitExceededException"/>. Masters and layouts draw from one allocator, so an ID
/// names at most one of them (FR-DOM-042).
/// </para>
/// <para>
/// An ID counts as used once a page carrying it is attached to the presentation (the presentation's
/// <see cref="PageIndex"/> reserves it), once a reader reserves it with <see cref="TryReserve"/> or
/// <see cref="ReserveFileIds"/>, or once <see cref="Allocate"/> or <see cref="AssignNewId"/> hands it out. Removing a page
/// does not release its ID, so a new page never takes the ID of a deleted one. The result depends only on the IDs used so
/// far, so allocation is deterministic.
/// </para>
/// <para>
/// A transaction that is rolled back gives back the IDs that were allocated or reserved while it was open, and a page that got one from
/// <see cref="AssignNewId"/> has the ID it had before (spec 38 FR-AIX-034). Undo and redo give none back.
/// </para>
/// <para>The ID space is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</para>
/// </remarks>
internal sealed class PageIdSpace
{
    private readonly IdAllocator _slides;
    private readonly IdAllocator _mastersAndLayouts;
    private readonly Presentation? _presentation;

    /// <summary>Initializes the empty ID spaces of a presentation with the full ranges of INV-DOM-2.</summary>
    /// <param name="presentation">The presentation whose open transaction journals the IDs, or <see langword="null"/> for an ID space on its own.</param>
    internal PageIdSpace(Presentation? presentation = null)
        : this(IdAllocator.ForSlides(), IdAllocator.ForMastersAndLayouts())
    {
        _presentation = presentation;
    }

    /// <summary>
    /// Initializes ID spaces that keep the smallest IDs of INV-DOM-2 but end at <paramref name="maxSlideId"/> and
    /// <paramref name="maxMasterLayoutId"/>, so that tests can reach the top and the exhaustion of a space.
    /// </summary>
    /// <param name="maxSlideId">The largest slide ID, 256 to 2,147,483,647.</param>
    /// <param name="maxMasterLayoutId">The largest master or layout ID, 2,147,483,648 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException">A maximum is outside the range of its space.</exception>
    internal PageIdSpace(uint maxSlideId, uint maxMasterLayoutId)
        : this(
            new IdAllocator("SlideIds", IdAllocator.MinSlideId, CheckMax(maxSlideId, IdAllocator.MinSlideId, IdAllocator.MaxSignedId, nameof(maxSlideId))),
            new IdAllocator("MasterLayoutIds", IdAllocator.MinMasterLayoutId, CheckMax(maxMasterLayoutId, IdAllocator.MinMasterLayoutId, uint.MaxValue, nameof(maxMasterLayoutId))))
    {
    }

    private PageIdSpace(IdAllocator slides, IdAllocator mastersAndLayouts)
    {
        _slides = slides;
        _mastersAndLayouts = mastersAndLayouts;
    }

    /// <summary>Gets the largest slide ID ever used, or <see langword="null"/> when none was.</summary>
    internal uint? HighestSlideId => _slides.Highest;

    /// <summary>Gets the largest master or layout ID ever used, or <see langword="null"/> when none was.</summary>
    internal uint? HighestMasterLayoutId => _mastersAndLayouts.Highest;

    private IAllocatorJournal? Journal => ModelJournal.FindAllocators(_presentation);

    /// <summary>Returns whether <paramref name="id"/> was used in the ID space of <paramref name="kind"/>.</summary>
    /// <param name="kind"><see cref="PageKind.Slide"/>, <see cref="PageKind.Master"/> or <see cref="PageKind.Layout"/>.</param>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID was reserved or allocated and will never be allocated again.</returns>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is a page kind without a file ID.</exception>
    internal bool IsUsed(PageKind kind, uint id)
    {
        return SpaceOf(kind).IsUsed(id);
    }

    /// <summary>
    /// Allocates a new ID for a page of <paramref name="kind"/>: one greater than the largest ID ever used in its space, or
    /// the lowest value never used once the top of the space is used (FR-DOM-021, FR-DOM-042).
    /// </summary>
    /// <param name="kind"><see cref="PageKind.Slide"/>, <see cref="PageKind.Master"/> or <see cref="PageKind.Layout"/>.</param>
    /// <returns>The ID, now used.</returns>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is a page kind without a file ID.</exception>
    /// <exception cref="ResourceLimitExceededException">Every ID of the space is used.</exception>
    internal uint Allocate(PageKind kind)
    {
        return SpaceOf(kind).Allocate(Journal);
    }

    /// <summary>
    /// Allocates a new ID for the detached <paramref name="page"/> and assigns it to <see cref="SlideBase.PageId"/>; the
    /// typed <c>Add…</c>, <c>Insert…</c> and clone methods call it before they attach a new page. Any ID the page had stays
    /// used.
    /// </summary>
    /// <param name="page">A detached slide, layout or master of this presentation.</param>
    /// <returns>The new ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> is a notes slide, notes master or handout master.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="page"/> is attached. No ID is allocated.</exception>
    /// <exception cref="ResourceLimitExceededException">Every ID of the space is used.</exception>
    internal uint AssignNewId(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        IdAllocator space = SpaceOf(page.Kind);
        if (page.IsAttached)
        {
            throw new InvalidOperationException(
                "Cannot assign a new ID to " + page.DiagnosticName + " while it is attached: the presentation indexes pages by ID.");
        }

        IAllocatorJournal? journal = Journal;
        uint id = space.Allocate(journal);
        page.AssignPageId(id, journal);
        return id;
    }

    /// <summary>
    /// Reserves an ID read from a file so that it keeps its value and is never allocated to another page (FR-DOM-021).
    /// </summary>
    /// <param name="kind"><see cref="PageKind.Slide"/>, <see cref="PageKind.Master"/> or <see cref="PageKind.Layout"/>.</param>
    /// <param name="id">The ID from the file.</param>
    /// <returns>
    /// <see langword="true"/> when the ID is now reserved; <see langword="false"/> when it is outside the range of the space
    /// or already used, so the reader repairs it (PS0701 for slides, PS0702 for masters and layouts).
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is a page kind without a file ID.</exception>
    internal bool TryReserve(PageKind kind, uint id)
    {
        return SpaceOf(kind).TryReserve(id, Journal);
    }

    /// <summary>
    /// Reserves the IDs that the detached <paramref name="pages"/> carry from a file and gives a new ID to every page whose ID
    /// is outside the range of its space or was already taken by an earlier page or an earlier reservation (PS0701, PS0702:
    /// later duplicates get new IDs). All valid IDs are reserved before any new one is allocated, so a repaired page never
    /// takes an ID that a later page of the list declares.
    /// </summary>
    /// <param name="pages">Detached slides, layouts and masters in file order, each with its <see cref="SlideBase.PageId"/> from the file (0 when absent).</param>
    /// <returns>The repaired pages with the IDs they had in the file, in list order; empty when every ID was kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A page is a notes slide, notes master or handout master.</exception>
    /// <exception cref="InvalidOperationException">A page is attached.</exception>
    /// <exception cref="ResourceLimitExceededException">A space has no ID left for a repaired page.</exception>
    internal IReadOnlyList<PageIdRepair> ReserveFileIds(IReadOnlyList<SlideBase> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        foreach (SlideBase page in pages)
        {
            ArgumentNullException.ThrowIfNull(page, nameof(pages));
            _ = SpaceOf(page.Kind);
            if (page.IsAttached)
            {
                throw new InvalidOperationException(
                    "Cannot reserve the file ID of " + page.DiagnosticName + ": it is already attached; reserve IDs before attaching pages.");
            }
        }

        List<PageIdRepair>? repairs = null;
        foreach (SlideBase page in pages)
        {
            if (!SpaceOf(page.Kind).TryReserve(page.PageId, Journal))
            {
                (repairs ??= []).Add(new PageIdRepair(page, page.PageId));
            }
        }

        if (repairs is null)
        {
            return [];
        }

        foreach (PageIdRepair repair in repairs)
        {
            IAllocatorJournal? journal = Journal;
            repair.Page.AssignPageId(SpaceOf(repair.Page.Kind).Allocate(journal), journal);
        }

        return repairs;
    }

    /// <summary>
    /// Marks the ID of a page that is being attached as used; the presentation's <see cref="PageIndex"/> calls it for every
    /// page it indexes, so every ID that was ever part of the presentation stays used. An ID that is already used, such as the
    /// one of a removed page inserted again, changes nothing.
    /// </summary>
    /// <param name="page">A slide, layout or master whose ID is in the range of its space.</param>
    internal void MarkUsed(SlideBase page)
    {
        _ = SpaceOf(page.Kind).TryReserve(page.PageId, Journal);
    }

    private IdAllocator SpaceOf(PageKind kind)
    {
        return kind switch
        {
            PageKind.Slide => _slides,
            PageKind.Master or PageKind.Layout => _mastersAndLayouts,
            _ => throw new ArgumentException(
                "Only slides, layouts and masters have file IDs; " + kind.ToString() + " has none.", nameof(kind)),
        };
    }

    private static uint CheckMax(uint max, uint min, uint limit, string paramName)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min, paramName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(max, limit, paramName);
        return max;
    }
}

/// <summary>A page whose file ID was out of range or duplicated and received a new ID (PS0701, PS0702).</summary>
/// <param name="Page">The page, which now carries its new ID.</param>
/// <param name="FileId">The ID the file declared for it.</param>
internal readonly record struct PageIdRepair(SlideBase Page, uint FileId);
