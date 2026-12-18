// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp;

// The inventory of external resources (spec 05 section 4.12, T05.04.06, FR-DIA-244). The model areas that hold external targets
// register an IExternalResourceSource with the presentation; the inventory asks each of them and never fetches.
public sealed partial class Presentation
{
    // Replaced as a whole with a compare-and-swap, never changed in place, so that a reader of the inventory sees the sources that
    // were registered when it started and needs no lock (FR-ARC-070).
    private IExternalResourceSource[] _externalResourceSources = [];

    /// <summary>
    /// Lists every external target of the presentation: linked pictures, linked media, linked OLE objects and external chart
    /// workbooks, each with its kind, the element reference of its owner, its target as written and its relationship ID
    /// (FR-DIA-244). Nothing is fetched, opened or resolved; the list is read from the model.
    /// </summary>
    /// <returns>
    /// A snapshot of the items: the items of the first registered source in the order that source gives them, then those of the
    /// next, and so on. It is empty when the presentation has no external target, which includes every presentation whose model
    /// areas do not hold linked content yet. Hyperlinks are not listed (<see cref="Hyperlinks"/> has them).
    /// </returns>
    public IReadOnlyList<ExternalResourceInfo> GetExternalResources()
    {
        IExternalResourceSource[] sources = Volatile.Read(ref _externalResourceSources);
        var items = new List<ExternalResourceInfo>();
        foreach (IExternalResourceSource source in sources)
        {
            items.AddRange(source.GetExternalResources(this));
        }

        return items;
    }

    /// <summary>
    /// Gets the registered sources in the order of registration, as a snapshot: the array is never changed after it is returned.
    /// The embedder of linked resources (T05.11.02) asks the sources that can embed.
    /// </summary>
    internal IReadOnlyList<IExternalResourceSource> ExternalResourceSources => Volatile.Read(ref _externalResourceSources);

    /// <summary>
    /// Registers <paramref name="source"/> so that <see cref="GetExternalResources"/> asks it. Sources are asked in the order of
    /// registration; registering the same instance again does nothing. The model areas call it when they attach to the
    /// presentation.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal void RegisterExternalResourceSource(IExternalResourceSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        while (true)
        {
            IExternalResourceSource[] current = Volatile.Read(ref _externalResourceSources);
            if (Array.IndexOf(current, source) >= 0)
            {
                return;
            }

            IExternalResourceSource[] next = [.. current, source];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _externalResourceSources, next, current), current))
            {
                return;
            }
        }
    }
}
