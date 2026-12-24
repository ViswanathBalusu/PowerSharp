// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>What a persist object with a drawing is in the file.</summary>
internal enum PptPageRole
{
    /// <summary>A slide master, written as a <c>MainMasterContainer</c>.</summary>
    MainMaster = 0,

    /// <summary>A slide layout, written as a <c>MainMasterContainer</c> with the round-trip records that name its master.</summary>
    ContentMaster,

    /// <summary>A title layout, written as a <c>SlideContainer</c> in the master list, for a file without round-trip records.</summary>
    TitleMaster,

    /// <summary>The notes master.</summary>
    NotesMaster,

    /// <summary>The handout master.</summary>
    HandoutMaster,

    /// <summary>A slide.</summary>
    Slide,

    /// <summary>A notes page.</summary>
    Notes,
}

/// <summary>One page of the file with the identifiers that other records name it by.</summary>
internal sealed class PptPageEntry
{
    internal PptPageEntry(PptPageRole role, SlideBase page, PptPageEntry? master)
    {
        Role = role;
        Page = page;
        Master = master;
    }

    /// <summary>Gets what the page is in the file.</summary>
    internal PptPageRole Role { get; }

    /// <summary>Gets the page of the model.</summary>
    internal SlideBase Page { get; }

    /// <summary>Gets the main master of a layout or slide, the first one for notes and handouts, or <see langword="null"/> for a main master and a presentation without masters.</summary>
    internal PptPageEntry? Master { get; }

    /// <summary>Gets the entry whose text styles and colors the page has: <see cref="Master"/>, or the page itself for a main master.</summary>
    internal PptPageEntry Styles => Master ?? this;

    /// <summary>Gets the persist identifier.</summary>
    internal uint PersistId { get; init; }

    /// <summary>Gets the identifier in the list of the document: <c>masterId</c>, <c>slideId</c> or <c>notesId</c>; 0 for the notes and handout masters.</summary>
    internal uint RecordId { get; init; }

    /// <summary>Gets the number of the drawing, from 1 in the order of the pages; the drawing has the shape IDs from 1024 times this number.</summary>
    internal int DrawingNumber { get; init; }

    /// <summary>Gets the number of the main master, from 1, which its content masters repeat.</summary>
    internal int MasterNumber { get; init; }

    /// <summary>Gets the number of the layout in its master, from 1, or 0.</summary>
    internal int LayoutNumber { get; init; }
}

/// <summary>
/// The pages of a binary presentation in the order of their persist objects, with their identifiers (FR-PPT-313, FR-PPT-316, FR-PPT-317, FR-PPT-318).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> As PowerPoint 16.0 writes it: the main masters, the content masters of the first master, those of the second and so on, the notes master, the handout master, the
/// slides and the notes pages. The drawings are numbered in the same order.
/// </para>
/// <para>
/// <b>Layouts.</b> With round-trip records each layout is a content master. PowerPoint writes no title master then, and a reader that knows the records would see it as one more
/// layout. Without them each title layout is a title master, so that PowerPoint 97-2003 shows its slides correctly, and a slide of another layout refers to the main master and says
/// with <c>geom</c> and the placeholder types what its layout is.
/// </para>
/// <para>
/// <b>Identifiers.</b> A master, layout or slide keeps the ID of the model, so that a file that was read has the same ones; an ID that is out of range or taken gets the next free
/// one. Notes pages have numbers of their own from 256.
/// </para>
/// </remarks>
internal sealed class PptWritePlan
{
    /// <summary>The smallest <c>masterId</c>.</summary>
    internal const uint FirstMasterId = 0x8000_0000;

    /// <summary>The smallest <c>slideId</c> and <c>notesId</c>.</summary>
    internal const uint FirstSlideId = 0x100;

    private readonly Dictionary<SlideBase, PptPageEntry> _entries;

    private PptWritePlan(ImmutableArray<PptPageEntry> pages, bool writesRoundTripRecords)
    {
        Pages = pages;
        WritesRoundTripRecords = writesRoundTripRecords;
        _entries = new Dictionary<SlideBase, PptPageEntry>(pages.Length, ReferenceEqualityComparer.Instance);
        foreach (PptPageEntry page in pages)
        {
            _entries.Add(page.Page, page);
        }
    }

    /// <summary>Gets every page in the order of the persist objects.</summary>
    internal ImmutableArray<PptPageEntry> Pages { get; }

    /// <summary>Gets a value indicating whether the file has the round-trip records of PowerPoint 2007 and later.</summary>
    internal bool WritesRoundTripRecords { get; }

    /// <summary>Gives the pages of one or two roles, in order.</summary>
    /// <param name="from">The first role.</param>
    /// <param name="to">The last role.</param>
    /// <returns>The pages.</returns>
    internal IEnumerable<PptPageEntry> Of(PptPageRole from, PptPageRole to)
    {
        foreach (PptPageEntry page in Pages)
        {
            if (page.Role >= from && page.Role <= to)
            {
                yield return page;
            }
        }
    }

    /// <summary>Finds the entry of a page.</summary>
    /// <param name="page">The page, or <see langword="null"/>.</param>
    /// <returns>The entry, or <see langword="null"/> for a page that the file does not have, such as a layout without round-trip records.</returns>
    internal PptPageEntry? Find(SlideBase? page)
    {
        return page is null ? null : _entries.GetValueOrDefault(page);
    }

    /// <summary>Finds the only page of a role.</summary>
    /// <param name="role">The role of the notes master or the handout master.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    internal PptPageEntry? FindSingle(PptPageRole role)
    {
        foreach (PptPageEntry page in Of(role, role))
        {
            return page;
        }

        return null;
    }

    /// <summary>Plans a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="writesRoundTripRecords">Whether the file gets the round-trip records.</param>
    /// <param name="allocate">Allocates the persist identifiers, in the order of the kinds.</param>
    /// <param name="slides">The slides of the file in their order, or <see langword="null"/> for all of the presentation.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PptWritePlan Create(Presentation presentation, bool writesRoundTripRecords, Func<PersistObjectKind, uint> allocate, IReadOnlyList<Slide>? slides = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(allocate);
        var builder = new Builder(allocate);
        var masters = new Dictionary<SlideMaster, PptPageEntry>(ReferenceEqualityComparer.Instance);
        PptPageEntry? first = null;
        foreach (SlideMaster master in presentation.Masters)
        {
            PptPageEntry entry = builder.Add(PptPageRole.MainMaster, master, null, masters.Count + 1, 0);
            masters.Add(master, entry);
            first ??= entry;
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            int number = 0;
            foreach (SlideLayout layout in master.Layouts)
            {
                number++;
                if (writesRoundTripRecords || layout.LayoutType == SlideLayoutType.Title)
                {
                    PptPageEntry owner = masters[master];
                    _ = builder.Add(writesRoundTripRecords ? PptPageRole.ContentMaster : PptPageRole.TitleMaster, layout, owner, owner.MasterNumber, number);
                }
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            _ = builder.Add(PptPageRole.NotesMaster, notesMaster, first, 0, 0);
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            _ = builder.Add(PptPageRole.HandoutMaster, handoutMaster, first, 0, 0);
        }

        foreach (Slide slide in slides ?? presentation.Slides)
        {
            _ = builder.Add(PptPageRole.Slide, slide, slide.Layout?.Master is { } master ? masters.GetValueOrDefault(master, first!) : first, 0, 0);
        }

        foreach (Slide slide in slides ?? presentation.Slides)
        {
            if (slide.Notes is { } notes)
            {
                _ = builder.Add(PptPageRole.Notes, notes, first, 0, 0);
            }
        }

        return new PptWritePlan(builder.ToImmutable(), writesRoundTripRecords);
    }

    private sealed class Builder(Func<PersistObjectKind, uint> allocate)
    {
        private readonly ImmutableArray<PptPageEntry>.Builder _pages = ImmutableArray.CreateBuilder<PptPageEntry>();
        private readonly HashSet<uint> _masterIds = [];
        private readonly HashSet<uint> _slideIds = [];
        private uint _nextMasterId = FirstMasterId;
        private uint _nextSlideId = FirstSlideId;
        private uint _nextNotesId = FirstSlideId;

        internal PptPageEntry Add(PptPageRole role, SlideBase page, PptPageEntry? master, int masterNumber, int layoutNumber)
        {
            PersistObjectKind kind = role switch
            {
                PptPageRole.NotesMaster => PersistObjectKind.NotesMaster,
                PptPageRole.HandoutMaster => PersistObjectKind.HandoutMaster,
                PptPageRole.Slide => PersistObjectKind.Slide,
                PptPageRole.Notes => PersistObjectKind.Notes,
                _ => PersistObjectKind.Master,
            };
            var entry = new PptPageEntry(role, page, master)
            {
                PersistId = allocate(kind),
                RecordId = role switch
                {
                    PptPageRole.MainMaster or PptPageRole.ContentMaster or PptPageRole.TitleMaster => Take(_masterIds, page.PageId, FirstMasterId, uint.MaxValue, ref _nextMasterId),
                    PptPageRole.Slide => Take(_slideIds, page.PageId, FirstSlideId, FirstMasterId - 1, ref _nextSlideId),
                    PptPageRole.Notes => _nextNotesId++,
                    _ => 0,
                },
                DrawingNumber = _pages.Count + 1,
                MasterNumber = masterNumber,
                LayoutNumber = layoutNumber,
            };
            _pages.Add(entry);
            return entry;
        }

        internal ImmutableArray<PptPageEntry> ToImmutable()
        {
            return _pages.ToImmutable();
        }

        // IDs of the model are unique, so a new one is needed only for a value out of range; the search then steps over those that are taken.
        private static uint Take(HashSet<uint> taken, uint wanted, uint min, uint max, ref uint next)
        {
            if (wanted >= min && wanted <= max && taken.Add(wanted))
            {
                return wanted;
            }

            while (!taken.Add(next))
            {
                next++;
            }

            return next;
        }
    }
}
