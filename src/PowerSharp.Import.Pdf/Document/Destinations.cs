// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Resolves destinations to pages (ISO 32000-2 section 12.3.2, spec 31 FR-IMP-105).</summary>
/// <remarks>
/// Named destinations are names, which the <c>/Dests</c> dictionary of the catalog holds, or strings, which the <c>/Dests</c> name tree of <c>/Names</c>
/// holds. Files mix the two up, so each is looked for in the other place too.
/// </remarks>
internal sealed class Destinations
{
    // A name can lead to another name; no file needs more than one step.
    private const int MaxSteps = 8;

    private readonly PdfObjectStore _store;
    private readonly PdfDictionary _catalog;
    private readonly PageTree _pages;
    private Dictionary<string, PdfObject>? _tree;

    /// <summary>Initializes the destinations of a document.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="catalog">The catalog.</param>
    /// <param name="pages">The pages.</param>
    public Destinations(PdfObjectStore store, PdfDictionary catalog, PageTree pages)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(pages);
        _store = store;
        _catalog = catalog;
        _pages = pages;
    }

    /// <summary>Finds the page of a destination.</summary>
    /// <param name="destination">The value of a <c>/Dest</c> or <c>/D</c> entry: a name, a string, an array, or a dictionary with <c>/D</c>.</param>
    /// <returns>The index of the page, or <see langword="null"/> when the destination does not lead to a page of the document.</returns>
    public int? Resolve(PdfObject? destination)
    {
        PdfObject value = _store.Resolve(destination);
        for (int step = 0; step < MaxSteps; step++)
        {
            switch (value)
            {
                case PdfArray array:
                    return PageOf(array[0]);
                case PdfDictionary dictionary:
                    value = _store.Resolve(dictionary.Get("D"u8));
                    break;
                case PdfName name:
                    value = Named(name) ?? Named(name.Bytes) ?? PdfNull.Instance;
                    break;
                case PdfString text:
                    value = Named(text.Bytes) ?? Named(new PdfName(text.ToArray())) ?? PdfNull.Instance;
                    break;
                default:
                    return null;
            }
        }

        return null;
    }

    private int? PageOf(PdfObject? page)
    {
        int index = page switch
        {
            PdfReference reference => _pages.IndexOf(reference),

            // The number of a page is for other documents (section 12.3.2.2), but some files use it for their own.
            PdfInteger { Value: >= 0 } number when number.Value < _pages.Pages.Count => (int)number.Value,
            _ => -1,
        };
        return index < 0 ? null : index;
    }

    private PdfObject? Named(PdfName name)
    {
        return _store.Resolve(_store.Resolve(_catalog.Get("Dests"u8)).AsDictionary()?.Get(name)) is { IsNull: false } value ? value : null;
    }

    private PdfObject? Named(ReadOnlySpan<byte> name)
    {
        _tree ??= NameTree.Read(_store, _store.Resolve(_catalog.Get("Names"u8)).AsDictionary()?.Get("Dests"u8));
        return _tree.TryGetValue(NameTree.Key(name), out PdfObject? value) ? _store.Resolve(value) : null;
    }
}
