// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Names content of a page for the structure: a marked-content sequence, or an object as a whole (ISO 32000-2 section 14.7.5).</summary>
/// <param name="Owner">The <c>/StructParents</c> of the page or form with the sequence, or the <c>/StructParent</c> of the object.</param>
/// <param name="Identifier">The marked-content identifier; <see cref="WholeObject"/> for an object.</param>
internal readonly record struct StructureKey(long Owner, int Identifier)
{
    /// <summary>The identifier of an object as a whole.</summary>
    public const int WholeObject = -1;
}

/// <summary>
/// The structural parent tree (ISO 32000-2 section 14.7.5.4, T31.21.01): a number tree that leads from content to its structure element. Like the name trees, it is read
/// once; a node is visited once (PS3104), and no more entries are read than a document can have objects.
/// </summary>
internal sealed class ParentTree
{
    private readonly PdfObjectStore _store;
    private readonly Dictionary<long, PdfObject> _entries = [];

    private ParentTree(PdfObjectStore store)
    {
        _store = store;
    }

    /// <summary>Reads the tree.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="root">The root of the number tree, or <see langword="null"/>.</param>
    /// <returns>The tree.</returns>
    public static ParentTree Read(PdfObjectStore store, PdfObject? root)
    {
        ArgumentNullException.ThrowIfNull(store);
        var tree = new ParentTree(store);
        HashSet<PdfReference> visited = [];
        var pending = new Stack<PdfObject>();
        long budget = store.Limits.MaxObjects;
        if (root is not null)
        {
            pending.Push(root);
        }

        while (pending.TryPop(out PdfObject? next) && budget > 0)
        {
            store.Guard.Tick();
            budget--;
            if (next is PdfReference reference && !visited.Add(reference))
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                continue;
            }

            if (store.Resolve(next) is not PdfDictionary node)
            {
                continue;
            }

            if (store.Resolve(node.Get("Nums"u8)) is PdfArray numbers)
            {
                for (int i = 0; i + 1 < numbers.Count && budget > 0; i += 2, budget--)
                {
                    store.Guard.Tick();
                    if (store.Resolve(numbers[i]).AsInteger() is { } number)
                    {
                        _ = tree._entries.TryAdd(number, numbers[i + 1]!);
                    }
                }
            }

            if (store.Resolve(node.Get("Kids"u8)) is PdfArray kids)
            {
                for (int i = (int)Math.Min(kids.Count, budget) - 1; i >= 0; i--)
                {
                    pending.Push(kids[i]!);
                }

                budget -= kids.Count;
            }
        }

        return tree;
    }

    /// <summary>Finds the structure element of content.</summary>
    /// <param name="key">The content.</param>
    /// <returns>The reference to the element, or <see langword="null"/>.</returns>
    public PdfReference? Find(StructureKey key)
    {
        if (!_entries.TryGetValue(key.Owner, out PdfObject? value))
        {
            return null;
        }

        return key.Identifier == StructureKey.WholeObject ? value.AsReference()
            : _store.Resolve(value) is PdfArray parents && key.Identifier < parents.Count ? parents[key.Identifier]?.AsReference() : null;
    }
}
