// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>The pages of a document in order (ISO 32000-2 section 7.7.3, spec 31 FR-IMP-100).</summary>
/// <remarks>
/// <para>
/// The tree is walked depth first with a stack of its own, so its depth does not matter. Every entry of a <c>/Kids</c> array counts against
/// <see cref="PdfImportLimits.MaxPageTreeNodes"/> (throws). An intermediate node is visited once: a second reference to it, which is how a cycle shows, is
/// skipped with PS3104. A page that is listed twice is two pages. <c>/Count</c> is not read.
/// </para>
/// <para>
/// A node with <c>/Kids</c> is an intermediate node and any other dictionary is a page; a <c>/Type</c> that says something else gives PS3104. Kids that are not
/// dictionaries are skipped.
/// </para>
/// </remarks>
internal sealed class PageTree
{
    private readonly List<PdfPage> _pages = [];
    private readonly Dictionary<PdfReference, int> _indexes = [];

    private PageTree()
    {
    }

    /// <summary>Gets the pages.</summary>
    public IReadOnlyList<PdfPage> Pages => _pages;

    /// <summary>Reads the pages.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The pages.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tree has more nodes than <see cref="PdfImportLimits.MaxPageTreeNodes"/>.</exception>
    public static PageTree Read(PdfObjectStore store, PdfDictionary catalog)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(catalog);
        var result = new PageTree();
        if (catalog.Get("Pages"u8) is { } root)
        {
            result.Walk(store, root);
        }

        return result;
    }

    /// <summary>Finds the page that a reference names.</summary>
    /// <param name="reference">The reference to a page object.</param>
    /// <returns>The index of the page, the first one when it is listed twice; -1 when the document has no such page.</returns>
    public int IndexOf(PdfReference reference)
    {
        return _indexes.TryGetValue(reference, out int index) ? index : -1;
    }

    private static bool IsType(PdfObjectStore store, PdfDictionary node, ReadOnlySpan<byte> type)
    {
        return store.Resolve(node.Get("Type"u8)).AsName() is { } name && name.Equals(type);
    }

    private void Walk(PdfObjectStore store, PdfObject root)
    {
        ImportLimit limit = store.Limits[PdfLimitKind.MaxPageTreeNodes];
        HashSet<PdfReference> visited = [];
        var open = new Stack<Level>();
        long nodes = 1;
        Visit(store, root, default, open, visited);
        while (open.TryPop(out Level level))
        {
            store.Guard.Tick();
            if (level.Next >= level.Kids.Count)
            {
                continue;
            }

            open.Push(level with { Next = level.Next + 1 });
            _ = store.Guard.Check(limit, ++nodes);
            Visit(store, level.Kids[level.Next]!, level.Inherited, open, visited);
        }
    }

    private void Visit(PdfObjectStore store, PdfObject value, in InheritedAttributes inherited, Stack<Level> open, HashSet<PdfReference> visited)
    {
        var reference = value as PdfReference;
        if (store.Resolve(value) is not PdfDictionary node)
        {
            // A reference that leads nowhere was reported (PS3103).
            if (reference is null)
            {
                Recover(store);
            }

            return;
        }

        if (store.Resolve(node.Get("Kids"u8)) is PdfArray kids && !IsType(store, node, "Page"u8))
        {
            if (!IsType(store, node, "Pages"u8))
            {
                Recover(store);
            }

            if (reference is not null && !visited.Add(reference))
            {
                Recover(store);
                return;
            }

            open.Push(new Level(kids, 0, inherited.With(node)));
            return;
        }

        if (IsType(store, node, "Pages"u8))
        {
            // An intermediate node without kids has no pages.
            Recover(store);
            return;
        }

        if (!IsType(store, node, "Page"u8))
        {
            Recover(store);
        }

        if (reference is not null)
        {
            _ = _indexes.TryAdd(reference, _pages.Count);
        }

        _pages.Add(new PdfPage(store, _pages.Count, reference, node, inherited.With(node)));
    }

    private static void Recover(PdfObjectStore store)
    {
        store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }

    private readonly record struct Level(PdfArray Kids, int Next, InheritedAttributes Inherited);
}
