// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Signatures;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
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

    /// <summary>Gets or sets what is kept of the ODF file that the presentation was loaded from, or <see langword="null"/>; the loader sets it once.</summary>
    internal OdfSourceDocument? OdfSource { get; set; }

    /// <summary>Gets or sets what is kept of the binary file that the presentation was loaded from, or <see langword="null"/>; the loader sets it once.</summary>
    internal PptSourceDocument? PptSource { get; set; }

    /// <summary>Gets or sets what the reader of a binary file found out besides the content, or <see langword="null"/>; the loader sets it once.</summary>
    internal PptLoadFacts? PptLoad { get; set; }

    /// <summary>Gets or sets what is known of the DrawingML packages in the binary file, or <see langword="null"/>; the loader sets it once.</summary>
    internal ShapePackageStates? PptShapePackages { get; set; }

    private ImmutableHashSet<PartName> _removedPreservedParts = [];
    private ImmutableDictionary<PartName, BlobId> _replacedParts = ImmutableDictionary<PartName, BlobId>.Empty;
    private ImmutableDictionary<string, string> _replacedTargets = ImmutableDictionary.Create<string, string>(StringComparer.Ordinal);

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

        OdfSourceDocument? odf = OdfSource;
        PptSourceDocument? ppt = PptSource;
        if (holders.Length == 0 && parts is null && odf is null && ppt is null)
        {
            return;
        }

        PreservedFormat? family = FamilyOf(target);
        DiagnosticsReporter reporter = options.Diagnostics.CreateReporter();
        var policy = new PreservationPolicy(family, reporter);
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

        // The files that an ODF package had besides the parts that are read.
        if (odf is not null && family != PreservedFormat.Odf)
        {
            foreach (OdfKeptFile file in odf.Files)
            {
                policy.DropPart(file.MediaType.Length > 0 ? file.MediaType : file.Path, new DiagnosticLocation(PartName: file.Path));
            }

            OdfMacroPreserver.ReportDropped(odf.Macros, reporter);
            if (odf.SignatureFiles > 0 && ExistingSecurity?.Signatures.LeavesFileSignatures != false)
            {
                reporter.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, new DiagnosticLocation(PartName: OdfSignatureReader.SignaturePath));
            }
        }

        // The streams and storages that a binary file had besides those that are read.
        if (ppt is not null && family != PreservedFormat.Ppt)
        {
            foreach (PptPreservedPart part in ppt.Parts)
            {
                policy.DropPart(part.Entry.Name, new DiagnosticLocation(PartName: part.Entry.Name));
            }

            // The signatures of a binary file cover its streams, which the other format does not have (FR-SEC-172).
            if (BinarySignaturePolicy.LosesSignatures(this))
            {
                reporter.Report(DiagnosticDescriptors.SignaturesRemovedOrKeptInvalidBecause);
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

    /// <summary>Gets the content that <see cref="ReplacePreservedPart"/> gave a part of the source package, or <see langword="null"/>.</summary>
    /// <param name="name">The name of the part in the source package.</param>
    /// <returns>The content.</returns>
    internal IBlobSource? FindReplacedPart(PartName name)
    {
        return Volatile.Read(ref _replacedParts).TryGetValue(name, out BlobId blob) ? Blobs.Get(blob) : null;
    }

    /// <summary>
    /// Gives a part of the source package that the model does not hold, a preserved part or one that could not be read, other content: every save writes it in the place of the source bytes. The change is versioned, and a transaction
    /// takes it back.
    /// </summary>
    /// <param name="name">The name of the part in the source package.</param>
    /// <param name="content">The content, in the format of the part.</param>
    internal void ReplacePreservedPart(PartName name, ReadOnlySpan<byte> content)
    {
        BlobId blob = Blobs.Add(content);
        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _replacedParts);
            _versionStamp.MarkJournaled();
        }

        Volatile.Write(ref _replacedParts, _replacedParts.SetItem(name, blob));
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    /// <summary>
    /// Gives an external target of the source package another address wherever content that no model holds leads to it by a relationship. The change is versioned, and a transaction takes it back.
    /// </summary>
    /// <param name="target">The target as the package has it.</param>
    /// <param name="replacement">The other address.</param>
    internal void ReplaceLinkTarget(string target, string replacement)
    {
        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _replacedTargets);
            _versionStamp.MarkJournaled();
        }

        // A target that has another address already is found by that one.
        ImmutableDictionary<string, string> targets = _replacedTargets;
        foreach ((string original, string present) in _replacedTargets)
        {
            if (string.Equals(present, target, StringComparison.Ordinal))
            {
                targets = targets.SetItem(original, replacement);
            }
        }

        Volatile.Write(ref _replacedTargets, targets.SetItem(target, replacement));
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    /// <summary>Gives a relationship of the source package the target that <see cref="ReplaceLinkTarget"/> set for it.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <returns>The relationship, or a copy with the other target.</returns>
    internal Relationship WithReplacedTarget(Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.External && Volatile.Read(ref _replacedTargets).TryGetValue(relationship.Target, out string? replacement)
            ? relationship with { Target = replacement }
            : relationship;
    }

    /// <summary>Gets the nodes that carry preserved payloads.</summary>
    /// <returns>The nodes that still belong to this presentation, in the order in which they were read.</returns>
    internal ModelNode[] GetPreservedHolders()
    {
        lock (_preservedLock)
        {
            return [.. _preservedHolders.Where(holder => ReferenceEquals(holder.Presentation, this) && holder.PreservedOrNull is { Count: > 0 })];
        }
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
