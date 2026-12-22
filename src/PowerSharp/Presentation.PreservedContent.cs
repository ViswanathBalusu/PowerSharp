// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

// The inventory of preserved content (spec 21 FR-PPTX-110, T21.03.08). The model has no generic walk over its nodes, so the readers register the nodes that
// carry preserved payloads, as the model areas register their external-resource sources (Presentation.ExternalResources.cs), and the loader hands over the
// preserved parts of the package.
public sealed partial class Presentation
{
    private readonly Lock _preservedLock = new();
    private readonly List<ModelNode> _preservedHolders = [];
    private readonly HashSet<ModelNode> _preservedHolderSet = new(ReferenceEqualityComparer.Instance);
    private PreservedPartCopier? _preservedParts;
    private ImmutableHashSet<PartName> _removedPreservedParts = [];

    /// <summary>
    /// Lists everything that the model keeps without modelling it: every preserved payload with its owner ref, anchor, kind, name or URI, size and reason,
    /// and every preserved part with its name, content type, relationship type and size (spec 21 FR-PPTX-109, FR-PPTX-110). A new snapshot is made on every call.
    /// </summary>
    /// <value>
    /// The inventory; it is <see cref="PreservedContentInventory.Empty"/> for a presentation made by <c>Create</c> and for one whose reader preserved nothing.
    /// </value>
    public PreservedContentInventory PreservedContent
    {
        get
        {
            ModelNode[] holders;
            PreservedPartCopier? parts;
            lock (_preservedLock)
            {
                holders = [.. _preservedHolders];
                parts = _preservedParts;
            }

            return PreservedContentInventory.Create(this, holders, parts);
        }
    }

    // FR-ARC-021: the save entry points call this before a writer runs. Content preserved from one format family is not emitted into another,
    // so it is reported here once for each kind, whatever the writer does. The model is not changed: a later save to its own family keeps it.
    private void ReportPreservedContentDroppedBy(DocumentFormat target, SaveOptions options)
    {
        ModelNode[] holders;
        PreservedPartCopier? parts;
        lock (_preservedLock)
        {
            holders = [.. _preservedHolders];
            parts = _preservedParts;
        }

        if (holders.Length == 0 && parts is null)
        {
            return;
        }

        PreservedFormat? family = FamilyOf(target);
        var policy = new PreservationPolicy(family, options.Diagnostics.CreateReporter());
        foreach (ModelNode holder in holders)
        {
            if (!ReferenceEquals(holder.Presentation, this) || holder.PreservedOrNull is not { } preserved)
            {
                continue;
            }

            foreach (PreservedPayload payload in preserved)
            {
                _ = policy.ShouldEmit(payload);
            }
        }

        // The parts that are kept as they are come from an OOXML package.
        if (parts is not null && family != PreservedFormat.Ooxml)
        {
            foreach (PreservedPart part in parts.Parts.Where(part => !IsPreservedPartRemoved(part.Name)))
            {
                policy.DropPart(part.ContentType, new DiagnosticLocation(PartName: part.Name.Value));
            }
        }
    }

    private static PreservedFormat? FamilyOf(DocumentFormat format)
    {
        return format switch
        {
            _ when PptxVariants.IsPptxFamily(format) => PreservedFormat.Ooxml,
            DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp => PreservedFormat.Odf,
            DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot or DocumentFormat.Ppt95 => PreservedFormat.Ppt,
            _ => null,
        };
    }

    /// <summary>
    /// Registers a node that carries preserved payloads, so that <see cref="PreservedContent"/> lists them. The readers call it for every node they record payloads
    /// on, in document order; registering a node again does nothing. A node that is no longer part of the presentation when the inventory is made is skipped.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal void RegisterPreservedHolder(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        lock (_preservedLock)
        {
            if (_preservedHolderSet.Add(node))
            {
                _preservedHolders.Add(node);
            }
        }
    }

    /// <summary>Tells whether a node was registered with <see cref="RegisterPreservedHolder"/>, which its clone then is too.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> when the inventory lists the payloads of the node.</returns>
    internal bool IsPreservedHolder(ModelNode node)
    {
        lock (_preservedLock)
        {
            return _preservedHolderSet.Contains(node);
        }
    }

    /// <summary>Tells whether a preserved part was removed with <see cref="RemovePreservedParts"/>, so that it is neither listed nor saved.</summary>
    /// <param name="name">The name of the part in the source package.</param>
    /// <returns><see langword="true"/> when it was removed.</returns>
    internal bool IsPreservedPartRemoved(PartName name)
    {
        return Volatile.Read(ref _removedPreservedParts).Contains(name);
    }

    /// <summary>Removes preserved parts from what the presentation saves; a transaction can undo it.</summary>
    /// <param name="names">The names of the parts in the source package.</param>
    internal void RemovePreservedParts(IReadOnlyCollection<PartName> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _removedPreservedParts);
            _versionStamp.MarkJournaled();
        }

        Volatile.Write(ref _removedPreservedParts, _removedPreservedParts.Union(names));
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    /// <summary>Stores the preserved parts of the package that the presentation was read from; the loader calls it once the model is built.</summary>
    /// <param name="parts">The parts, or <see langword="null"/> for none.</param>
    internal void SetPreservedParts(PreservedPartCopier? parts)
    {
        lock (_preservedLock)
        {
            _preservedParts = parts;
        }
    }
}
