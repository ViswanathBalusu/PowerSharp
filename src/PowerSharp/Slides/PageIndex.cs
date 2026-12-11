// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp;

/// <summary>
/// The index of a presentation's slides, layouts and masters by file ID that <c>Presentation.FindById</c> and
/// <c>SlideCollection.FindById</c> read (spec 07 FR-DOM-004). The page collections keep it current on every attach and
/// detach, so a lookup is one dictionary probe.
/// </summary>
/// <remarks>
/// <para>
/// One dictionary serves all three kinds: slide IDs (256 to 2,147,483,647) and master and layout IDs (2,147,483,648 and
/// above) are disjoint ranges by INV-DOM-2, and masters and layouts share their range, so a key names at most one page.
/// The index holds only attached pages: a layout is indexed while its master is one of the presentation's masters.
/// </para>
/// <para>
/// Lookups of an unmodified presentation are safe from several threads (NFR-DOM-006); mutation is single-threaded (spec 01
/// section 8). Allocating new IDs and reserving the IDs read from files is the <see cref="PageIdSpace"/> of the
/// presentation (T07.01.03); the index marks the ID of every page it indexes as used there, so an ID that was ever part of
/// the presentation is never allocated again.
/// </para>
/// </remarks>
internal sealed class PageIndex
{
    private readonly Dictionary<uint, SlideBase> _pages = [];
    private readonly PageIdSpace _ids;

    /// <summary>Initializes an empty index that marks the IDs it indexes as used in <paramref name="ids"/>.</summary>
    /// <param name="ids">The ID spaces of the presentation.</param>
    internal PageIndex(PageIdSpace ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        _ids = ids;
    }

    /// <summary>Gets the number of indexed pages.</summary>
    internal int Count => _pages.Count;

    /// <summary>Returns the indexed page with file ID <paramref name="id"/>.</summary>
    /// <param name="id">The file ID.</param>
    /// <returns>The slide, layout or master, or <see langword="null"/> when no attached page has the ID.</returns>
    internal SlideBase? Find(uint id)
    {
        return _pages.TryGetValue(id, out SlideBase? page) ? page : null;
    }

    /// <summary>Returns whether <paramref name="page"/> is indexed under its <see cref="SlideBase.PageId"/>.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when the page is indexed.</returns>
    internal bool Contains(SlideBase page)
    {
        return _pages.TryGetValue(page.PageId, out SlideBase? indexed) && ReferenceEquals(indexed, page);
    }

    /// <summary>
    /// Checks that <paramref name="page"/> has a file ID in the range of its kind (INV-DOM-2) that no other indexed page has,
    /// without changing anything.
    /// </summary>
    /// <param name="page">The slide, layout or master about to be indexed.</param>
    /// <exception cref="ArgumentException">The ID is 0 (none assigned) or outside the range of the page's kind.</exception>
    /// <exception cref="InvalidOperationException">Another attached page has the ID.</exception>
    internal void ThrowIfCannotAdd(SlideBase page)
    {
        ThrowIfOutOfRange(page);
        if (_pages.TryGetValue(page.PageId, out SlideBase? existing) && !ReferenceEquals(existing, page))
        {
            throw DuplicateId(page, existing);
        }
    }

    /// <summary>
    /// Indexes <paramref name="page"/> under its file ID and marks the ID as used in the presentation's ID space.
    /// <see cref="ThrowIfCannotAdd"/> has validated it.
    /// </summary>
    /// <param name="page">The page.</param>
    internal void Add(SlideBase page)
    {
        _pages[page.PageId] = page;
        _ids.MarkUsed(page);
    }

    /// <summary>Removes <paramref name="page"/> from the index; a page that is not indexed under its ID is ignored.</summary>
    /// <param name="page">The page.</param>
    internal void Remove(SlideBase page)
    {
        if (Contains(page))
        {
            _pages.Remove(page.PageId);
        }
    }

    /// <summary>
    /// Checks that the file ID of <paramref name="page"/> is assigned and in the range of its kind: 256 to 2,147,483,647 for a
    /// slide (<c>ST_SlideId</c>), 2,147,483,648 or more for a master or a layout (<c>ST_SlideMasterId</c>,
    /// <c>ST_SlideLayoutId</c>), INV-DOM-2.
    /// </summary>
    /// <param name="page">The slide, layout or master.</param>
    /// <exception cref="ArgumentException">The ID is 0 or out of range.</exception>
    internal static void ThrowIfOutOfRange(SlideBase page)
    {
        uint id = page.PageId;
        bool isSlide = page.Kind == PageKind.Slide;
        bool inRange = isSlide
            ? id is >= IdAllocator.MinSlideId and <= IdAllocator.MaxSignedId
            : id >= IdAllocator.MinMasterLayoutId;
        if (inRange)
        {
            return;
        }

        string range = isSlide ? "256 to 2147483647" : "2147483648 to 4294967295";
        string reason = id == 0
            ? " has no ID; assign one before it is attached."
            : string.Create(CultureInfo.InvariantCulture, $" has the ID {id}, outside the range of its kind ({range}, INV-DOM-2).");
        throw new ArgumentException(page.DiagnosticName + reason, nameof(page));
    }

    /// <summary>Returns the exception for two pages that claim one file ID.</summary>
    /// <param name="page">The page being attached.</param>
    /// <param name="existing">The attached page that has the ID.</param>
    /// <returns>The exception.</returns>
    internal static InvalidOperationException DuplicateId(SlideBase page, SlideBase existing)
    {
        return new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"Cannot attach {page.DiagnosticName} with the ID {page.PageId}: {existing.DiagnosticName} already has it. IDs are unique per presentation (INV-DOM-2)."));
    }
}
