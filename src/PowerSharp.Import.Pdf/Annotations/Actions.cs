// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Annotations;

/// <summary>
/// The actions of a document that have no effect on the slides (spec 31 FR-IMP-266). Nothing here runs: every kind of action (ISO 32000-2 table 201) that is found
/// is reported once for the document (PS3121).
/// </summary>
/// <param name="store">The store of the document.</param>
internal sealed class Actions(PdfObjectStore store)
{
    private const string Unknown = "Unknown";

    private static readonly HashSet<string> s_kinds = new(StringComparer.Ordinal)
    {
        "GoTo", "GoToR", "GoToE", "GoToDp", "Launch", "Thread", "URI", "Sound", "Movie", "Hide", "Named", "SubmitForm", "ResetForm", "ImportData", "SetOCGState",
        "Rendition", "Trans", "GoTo3DView", "JavaScript", "RichMediaExecute",
    };

    private readonly SortedSet<string> _ignored = new(StringComparer.Ordinal);

    /// <summary>Gets the kinds of actions that were ignored, in ordinal order.</summary>
    public IReadOnlyCollection<string> Ignored => _ignored;

    /// <summary>Gets the kind of an action.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The name that the standard gives it, or a name for all others.</returns>
    public string KindOf(PdfDictionary action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return store.Resolve(action.Get("S"u8)).AsName()?.Text is { } kind && s_kinds.Contains(kind) ? kind : Unknown;
    }

    /// <summary>Ignores the actions that belong to the document: what happens when it is opened, its triggers and its scripts.</summary>
    /// <param name="catalog">The catalog.</param>
    public void IgnoreDocument(PdfDictionary catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        // An array is the view to open the document with, not an action.
        Ignore(catalog.Get("OpenAction"u8));
        IgnoreTriggers(catalog);
        if (!store.Resolve(store.Resolve(catalog.Get("Names"u8)).AsDictionary()?.Get("JavaScript"u8)).IsNull)
        {
            Ignore("JavaScript");
        }
    }

    /// <summary>Ignores the actions that events start, the entry <c>/AA</c> of a catalog, page, annotation or field.</summary>
    /// <param name="owner">The dictionary with the entry.</param>
    public void IgnoreTriggers(PdfDictionary owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (store.Resolve(owner.Get("AA"u8)) is PdfDictionary triggers)
        {
            foreach (PdfObject action in triggers.Values)
            {
                Ignore(action);
            }
        }
    }

    /// <summary>Ignores an action and the ones that follow it.</summary>
    /// <param name="action">The action; anything else is left alone.</param>
    public void Ignore(PdfObject? action)
    {
        if (store.Resolve(action) is PdfDictionary dictionary)
        {
            Ignore(KindOf(dictionary));
            IgnoreNext(dictionary);
        }
    }

    /// <summary>Ignores the actions that follow another one.</summary>
    /// <param name="action">The action in front of them.</param>
    public void IgnoreNext(PdfDictionary action)
    {
        ArgumentNullException.ThrowIfNull(action);
        HashSet<PdfReference> seen = [];
        var open = new Stack<PdfObject>();
        Push(action.Get("Next"u8));
        while (open.TryPop(out PdfObject? item))
        {
            store.Guard.Tick();
            if (item is PdfReference reference && !seen.Add(reference))
            {
                continue;
            }

            switch (store.Resolve(item))
            {
                case PdfDictionary next:
                    Ignore(KindOf(next));
                    Push(next.Get("Next"u8));
                    break;

                case PdfArray list:
                    foreach (PdfObject entry in list.Items)
                    {
                        Push(entry);
                    }

                    break;
            }
        }

        void Push(PdfObject? value)
        {
            if (value is not null)
            {
                open.Push(value);
            }
        }
    }

    /// <summary>Records that a kind of action is ignored, and reports it when it is the first one.</summary>
    /// <param name="kind">The kind, from <see cref="KindOf"/>.</param>
    public void Ignore(string kind)
    {
        if (_ignored.Add(kind))
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfActionIgnored);
        }
    }
}
