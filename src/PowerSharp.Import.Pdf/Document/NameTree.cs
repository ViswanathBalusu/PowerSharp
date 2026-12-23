// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Reads name trees (ISO 32000-2 section 7.9.6, spec 31 FR-IMP-105).</summary>
/// <remarks>
/// The whole tree is read once instead of searched for each name. That finds names in trees whose <c>/Limits</c> or order are wrong, and keeps the cost of many
/// lookups in a flat tree low. A node is visited once, so a cycle ends (PS3104), and no more names are read than a document can have objects.
/// </remarks>
internal static class NameTree
{
    /// <summary>Reads the names and values.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="root">The root of the tree.</param>
    /// <returns>The values by name, whose bytes are the characters of the key; the first of equal names counts. Values are not resolved.</returns>
    public static Dictionary<string, PdfObject> Read(PdfObjectStore store, PdfObject? root)
    {
        ArgumentNullException.ThrowIfNull(store);
        var result = new Dictionary<string, PdfObject>(StringComparer.Ordinal);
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

            if (store.Resolve(node.Get("Names"u8)) is PdfArray names)
            {
                for (int i = 0; i + 1 < names.Count && budget > 0; i += 2, budget--)
                {
                    store.Guard.Tick();
                    if (store.Resolve(names[i]).AsString() is { } name)
                    {
                        _ = result.TryAdd(Key(name.Bytes), names[i + 1]!);
                    }
                }
            }

            if (store.Resolve(node.Get("Kids"u8)) is PdfArray kids)
            {
                // The last is pushed first, so that the kids are read in order.
                for (int i = (int)Math.Min(kids.Count, budget) - 1; i >= 0; i--)
                {
                    pending.Push(kids[i]!);
                }

                budget -= kids.Count;
            }
        }

        return result;
    }

    /// <summary>Makes the key of a name.</summary>
    /// <param name="name">The bytes of the name.</param>
    /// <returns>A string with one character for each byte.</returns>
    public static string Key(ReadOnlySpan<byte> name)
    {
        return Encoding.Latin1.GetString(name);
    }
}
