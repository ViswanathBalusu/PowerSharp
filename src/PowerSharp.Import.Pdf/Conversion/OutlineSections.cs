// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>Makes sections of the outline of a document (ISO 32000-2 section 12.3.3, spec 31 FR-IMP-110, T31.22.01).</summary>
internal static class OutlineSections
{
    /// <summary>Reads the items at the top of the outline.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The title and the index of the page of each item, in order; items without a page or a title are left out.</returns>
    public static IReadOnlyList<(string Title, int Page)> Read(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        List<(string, int)> items = [];
        HashSet<PdfReference> visited = [];
        PdfObject? next = store.Resolve(document.Open.Catalog.Get("Outlines"u8)).AsDictionary()?.Get("First"u8);

        // Only the items at the top count, so there is no recursion; the chain ends at an item that it had.
        for (long budget = store.Limits.MaxObjects; store.Resolve(next) is PdfDictionary item && budget > 0; budget--)
        {
            store.Guard.Tick();
            if (next is not PdfReference reference || !visited.Add(reference))
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                break;
            }

            string? title = store.Resolve(item.Get("Title"u8)).AsString() is { } text ? PdfImportRun.Clean(PdfTextString.Decode(text, store.Guard.Aggregator).Text)?.Trim() : null;
            if (!string.IsNullOrEmpty(title) && document.Destinations.Resolve(FindDestination(store, item)) is { } page)
            {
                items.Add((title, page));
            }

            next = item.Get("Next"u8);
        }

        return items;
    }

    /// <summary>Starts a section at the slide of each item. The first item counts when several lead to the same slide.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="slides">The new slides, which follow each other.</param>
    /// <param name="items">The items.</param>
    /// <param name="slideOfPage">Finds the slide of a page; <see langword="null"/> when it is not imported.</param>
    public static void Add(Presentation target, IReadOnlyList<Slide> slides, IReadOnlyList<(string Title, int Page)> items, Func<int, Slide?> slideOfPage)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(slideOfPage);
        Dictionary<Slide, string> names = new(ReferenceEqualityComparer.Instance);
        foreach ((string title, int page) in items)
        {
            if (slideOfPage(page) is { } slide)
            {
                _ = names.TryAdd(slide, title);
            }
        }

        // The sections "Default Section" and that of the slides after the new ones can be needed too.
        long room = ResourceLimits.Server.MaxSections - target.Sections.Count - 2;
        Slide[] starts = [.. slides.Where(names.ContainsKey).Take((int)Math.Clamp(room, 0, int.MaxValue))];
        if (starts.Length == 0)
        {
            return;
        }

        int end = target.Slides.IndexOf(slides[^1]) + 1;
        Slide? following = end < target.Slides.Count ? target.Slides[end] : null;
        Section? around = starts[0].Section;
        bool isInside = following is not null && ReferenceEquals(following.Section, around);
        foreach (Slide start in starts)
        {
            _ = target.Sections.Add(names[start], start);
        }

        if (isInside)
        {
            // The slides after the new ones do not belong to the last chapter of the file.
            _ = target.Sections.Add(around?.Name ?? "Default Section", following!);
            if (around is { Slides.Count: 0 })
            {
                target.Sections.Remove(around);
            }
        }
    }

    private static PdfObject? FindDestination(PdfObjectStore store, PdfDictionary item)
    {
        if (item.Get("Dest"u8) is { } destination && !store.Resolve(destination).IsNull)
        {
            return destination;
        }

        return store.Resolve(item.Get("A"u8)).AsDictionary() is { } action && store.Resolve(action.Get("S"u8)).AsName()?.Equals("GoTo"u8) == true ? action.Get("D"u8) : null;
    }
}
