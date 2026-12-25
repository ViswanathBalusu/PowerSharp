// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>The <c>/Dests</c> name tree with one destination <c>slide-&lt;sldId&gt;</c> per exported slide (spec 27 FR-PDF-239).</summary>
internal static class NamedDestinationWriter
{
    /// <summary>Writes the tree.</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="slides">The identifier of each exported slide and its page.</param>
    /// <returns>The object number of the root.</returns>
    public static int Write(PdfObjectWriter objects, IReadOnlyList<(uint SlideId, PageDestination Destination)> slides)
    {
        var entries = new Dictionary<string, PageDestination>(StringComparer.Ordinal);
        foreach ((uint id, PageDestination page) in slides)
        {
            entries.TryAdd(string.Create(CultureInfo.InvariantCulture, $"slide-{id}"), page);
        }

        // The writer sorts the keys by their bytes.
        return NumberTreeWriter.WriteNameTree<PageDestination>(objects, [.. entries], static (values, destination) => destination.WriteNamed(values));
    }
}
