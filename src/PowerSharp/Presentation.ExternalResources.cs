// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp;

// The inventory of external resources (spec 05 section 4.12, T05.04.06, T05.16.01, FR-DIA-244). The model areas that hold external targets
// register an IExternalResourceSource with the presentation; the inventory asks each of them and never fetches. Every presentation starts with
// the source of the model (ModelExternalResourceSources): linked pictures and fills, hyperlinks and the external relationships of preserved content.
public sealed partial class Presentation
{
    // Replaced as a whole with a compare-and-swap, never changed in place, so that a reader of the inventory sees the sources that
    // were registered when it started and needs no lock (FR-ARC-070).
    private IExternalResourceSource[] _externalResourceSources = [ModelExternalResourceSources.Default];

    // The gaps that a reader declared (NoteExternalResourceGap), as the bits of ExternalResourceGaps; only ever added to.
    private int _declaredExternalResourceGaps;

    /// <summary>
    /// Lists every external target of the presentation: linked pictures and picture fills, the targets of hyperlinks, linked media, linked OLE
    /// objects and external chart workbooks, and the external relationships of content that is kept as it was read, each with its kind, the element
    /// reference of its owner, its target as written and its relationship ID (FR-DIA-244). Nothing is fetched, opened or resolved; the list is read
    /// from the model.
    /// </summary>
    /// <returns>
    /// A snapshot of the items in the order of the document: the pages in the order of the image collection (slides, layouts, masters, then the notes
    /// master and the handout master), on each page its background and then its shapes depth first, each shape with its pictures before its hyperlinks;
    /// after the pages the external relationships of preserved content in the order of the package; then the items of the sources that model areas
    /// registered later, source by source. A target that is used in two places is listed twice, once for each use, with the owner of that use. Targets
    /// are exactly as the document writes them: a path is not turned into a URL. It is empty when the presentation has no external target that the model
    /// records, which is only a proof of that when <see cref="ExternalResourceGaps"/> is <see cref="PowerSharp.ExternalResourceGaps.None"/>.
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
    /// Gets what <see cref="GetExternalResources"/> cannot see in this presentation, so that an empty list can be trusted when this is
    /// <see cref="PowerSharp.ExternalResourceGaps.None"/> and is known to be short otherwise (FR-DIA-244). It is computed from the model on every read.
    /// </summary>
    /// <value>
    /// The reasons: a preserved payload that names a relationship whose target the model does not record, and what a reader declared that it kept without recording.
    /// </value>
    public ExternalResourceGaps ExternalResourceGaps
    {
        get
        {
            var gaps = (ExternalResourceGaps)Volatile.Read(ref _declaredExternalResourceGaps);
            return PreservedPayloadsNameRelationships() ? gaps | ExternalResourceGaps.PreservedPayloadRelationships : gaps;
        }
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

    /// <summary>
    /// Declares that content of this presentation may hold an external target that <see cref="GetExternalResources"/> does not list, so that
    /// <see cref="ExternalResourceGaps"/> says so. The readers call it when they keep an external relationship without recording its target.
    /// </summary>
    /// <param name="gap">The reason; <see cref="PowerSharp.ExternalResourceGaps.None"/> declares nothing.</param>
    internal void NoteExternalResourceGap(ExternalResourceGaps gap)
    {
        // Only the defined bits count: a value that is not a combination of the members declares nothing more.
        int bits = (int)gap & (int)(ExternalResourceGaps.PreservedPayloadRelationships | ExternalResourceGaps.UnrecordedExternalRelationships);
        if (bits == 0)
        {
            return;
        }

        int current = Volatile.Read(ref _declaredExternalResourceGaps);
        while ((current & bits) != bits)
        {
            int seen = Interlocked.CompareExchange(ref _declaredExternalResourceGaps, current | bits, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    /// <summary>Gets the preserved parts that the loader handed over (<see cref="SetPreservedParts"/>), or <see langword="null"/> when there are none.</summary>
    internal PreservedPartCopier? PreservedPartsOrNull
    {
        get
        {
            lock (_preservedLock)
            {
                return _preservedParts;
            }
        }
    }

    // Tells whether a node of this presentation keeps a payload that records a relationship identifier.
    private bool PreservedPayloadsNameRelationships()
    {
        ModelNode[] holders;
        lock (_preservedLock)
        {
            holders = [.. _preservedHolders];
        }

        foreach (ModelNode holder in holders)
        {
            if (!ReferenceEquals(holder.Presentation, this) || holder.PreservedOrNull is not { Count: > 0 } preserved)
            {
                continue;
            }

            foreach (PreservedPayload payload in preserved)
            {
                if (payload.RelationshipReferences.Count > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
