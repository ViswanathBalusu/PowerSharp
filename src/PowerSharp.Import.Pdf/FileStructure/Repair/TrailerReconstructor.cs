// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure.Repair;

/// <summary>
/// Makes the trailer of a file whose cross-reference information was rebuilt (spec 31 section 6.2 steps 3 and 4, FR-IMP-051): from the trailers that the scan
/// found, newest first, and from the objects themselves where those say nothing.
/// </summary>
internal static class TrailerReconstructor
{
    /// <summary>Finds the encryption dictionary.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="store">A store over the scan.</param>
    /// <param name="encrypt">The value for the <c>/Encrypt</c> entry, or <see langword="null"/> when the file is not encrypted.</param>
    /// <returns><see langword="false"/> when a trailer refers to an encryption dictionary and the file has none, so nothing can be read.</returns>
    public static bool TryFindEncrypt(XrefRebuilder scan, PdfObjectStore store, out PdfObject? encrypt)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(store);
        bool stated = false;
        foreach (PdfObject value in Values(scan, store, "Encrypt"u8.ToArray()))
        {
            stated = true;
            if (store.Resolve(value) is PdfDictionary)
            {
                encrypt = value;
                return true;
            }
        }

        // With trailers that do not mention it the file is not encrypted, whatever dictionaries are in it.
        encrypt = stated || scan.Trailers.Count == 0 ? scan.Encryptions.LastOrDefault() : null;
        return encrypt is not null || !stated;
    }

    /// <summary>Finds the identifier of the file.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="store">A store over the scan.</param>
    /// <returns>The <c>/ID</c> array of the newest trailer that has one, or <see langword="null"/>.</returns>
    public static PdfArray? FindId(XrefRebuilder scan, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(store);
        return Values(scan, store, "ID"u8.ToArray()).Select(value => store.Resolve(value).AsArray()).FirstOrDefault(static id => id is not null);
    }

    /// <summary>Finds the catalog, after the objects of the object streams were added.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="store">A store over the scan.</param>
    /// <returns>The catalog of the newest trailer that names one with a page tree; otherwise the one with the most pages, the last on ties; <see langword="null"/> without any.</returns>
    public static PdfReference? FindRoot(XrefRebuilder scan, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(store);
        foreach (PdfObject value in Values(scan, store, "Root"u8.ToArray()))
        {
            if (value is PdfReference reference && IsCatalog(store, reference))
            {
                return reference;
            }
        }

        PdfReference? best = null;
        int most = -1;
        long budget = store.Limits.MaxPageTreeNodes;
        foreach (PdfReference candidate in scan.Catalogs.Concat(CompressedCatalogs(scan, store)))
        {
            if (IsCatalog(store, candidate))
            {
                int pages = CountPages(store, candidate, ref budget);
                if (pages >= most)
                {
                    best = candidate;
                    most = pages;
                }
            }
        }

        return best;
    }

    /// <summary>Finds the document information.</summary>
    /// <param name="scan">The scan.</param>
    /// <param name="store">A store over the scan.</param>
    /// <returns>The <c>/Info</c> of the newest trailer that has one, otherwise the last dictionary that looks like one, or <see langword="null"/>.</returns>
    public static PdfObject? FindInfo(XrefRebuilder scan, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(store);
        return Values(scan, store, "Info"u8.ToArray()).FirstOrDefault(value => store.Resolve(value) is PdfDictionary) ?? scan.Informations.LastOrDefault();
    }

    /// <summary>Tells whether an object is a catalog with a page tree.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="reference">The object.</param>
    /// <returns><see langword="true"/> when its <c>/Pages</c> is a dictionary.</returns>
    public static bool IsCatalog(PdfObjectStore store, PdfReference reference)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store.Resolve(reference) is PdfDictionary catalog && store.Resolve(catalog.Get("Pages"u8)) is PdfDictionary;
    }

    // The values of a key in the trailers, newest first. No file has more revisions than MaxXrefSections that would be read.
    private static IEnumerable<PdfObject> Values(XrefRebuilder scan, PdfObjectStore store, byte[] key)
    {
        return scan.Trailers.Take(store.Limits.MaxXrefSections).Select(trailer => trailer.Get(key)).OfType<PdfObject>();
    }

    private static IEnumerable<PdfReference> CompressedCatalogs(XrefRebuilder scan, PdfObjectStore store)
    {
        foreach (int number in scan.CompressedNumbers)
        {
            var reference = new PdfReference(number, 0);
            if (store.Resolve(reference) is PdfDictionary dictionary && dictionary.Get("Type"u8) is PdfName type && type.Equals("Catalog"u8))
            {
                yield return reference;
            }
        }
    }

    // The leaves of the page tree. The budget covers all candidates together, so that many catalogs over one large tree cost no more than the tree.
    private static int CountPages(PdfObjectStore store, PdfReference catalog, ref long budget)
    {
        int pages = 0;
        HashSet<PdfReference> visited = [];
        var pending = new Stack<PdfReference>();
        if (store.Resolve(catalog).AsDictionary()?.Get("Pages"u8) is PdfReference root)
        {
            pending.Push(root);
        }

        while (budget > 0 && pending.TryPop(out PdfReference? next))
        {
            store.Guard.Tick();
            if (!visited.Add(next))
            {
                continue;
            }

            budget--;
            if (store.Resolve(next) is not PdfDictionary node)
            {
                continue;
            }

            if (store.Resolve(node.Get("Kids"u8)) is not PdfArray kids)
            {
                pages++;
                continue;
            }

            for (int i = 0; i < kids.Count && pending.Count < budget; i++)
            {
                if (kids.Items[i] is PdfReference kid)
                {
                    pending.Push(kid);
                }
            }
        }

        return pages;
    }
}
