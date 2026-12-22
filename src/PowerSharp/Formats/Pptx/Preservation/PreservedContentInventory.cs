// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;

namespace PowerSharp.Formats.Pptx;

/// <summary>Why the model keeps a piece of content as it was read instead of modelling it (spec 21 FR-PPTX-110).</summary>
public enum PreservedReason
{
    /// <summary>The model has no mapping for the element, attribute, extension or record, although its namespace is one that PowerSharp understands.</summary>
    NoModel = 0,

    /// <summary>The content is in a namespace that the file lists in <c>mc:Ignorable</c> and that PowerSharp does not model, as Microsoft 365 constructs usually are.</summary>
    IgnorableNamespace,

    /// <summary>The content is in a namespace that is neither understood nor declared ignorable (FR-PPTX-107, PS2110).</summary>
    NotUnderstoodNamespace,

    /// <summary>An <c>mc:AlternateContent</c> block, kept with the branch that was selected (spec 21 section 6.3).</summary>
    AlternateContent,

    /// <summary>The start tag of an <c>mc:ProcessContent</c> wrapper whose content was processed.</summary>
    ProcessContentWrapper,

    /// <summary>A part that a relationship of the package, or of a part the model owns, leads to, and that no reader of the model claims (FR-PPTX-032).</summary>
    UnclaimedRelationship,

    /// <summary>A part that only another preserved part leads to, as the pictures and embedded packages of an unknown part are (the closure of FR-PPTX-032).</summary>
    ReachedFromPreservedPart,
}

/// <summary>
/// One piece of content that the model keeps as read: a payload of <see cref="ModelNode.Preserved"/> with the node that carries it
/// (spec 21 FR-PPTX-110).
/// </summary>
public sealed class PreservedItem
{
    private readonly ModelNode _owner;
    private readonly ElementRef? _ownerRef;
    private readonly PreservedPayload _payload;
    private readonly PreservedReason _reason;

    internal PreservedItem(ModelNode owner, ElementRef? ownerRef, PreservedPayload payload, PreservedReason reason)
    {
        _owner = owner;
        _ownerRef = ownerRef;
        _payload = payload;
        _reason = reason;
    }

    /// <summary>Gets the node that carries the content.</summary>
    public ModelNode Owner => _owner;

    /// <summary>Gets the element ref of <see cref="Owner"/>, or <see langword="null"/> when the node has none: it is not a page or a node inside a page.</summary>
    public ElementRef? OwnerRef => _ownerRef;

    /// <summary>Gets the payload itself.</summary>
    public PreservedPayload Payload => _payload;

    /// <summary>Gets where the content sits in its node.</summary>
    public PreservedAnchor Anchor => _payload.Anchor;

    /// <summary>Gets what the content is: an element, an attribute, an extension, an alternate-content block, a wrapper or a binary record.</summary>
    public PreservedKind Kind => _payload.Kind;

    /// <summary>Gets the format that produced the content.</summary>
    public PreservedFormat Format => _payload.Format;

    /// <summary>
    /// Gets the name of the content: the URI of an extension, otherwise the name of the element or attribute as the file wrote it, with its prefix when
    /// it had one, or the name of the record.
    /// </summary>
    public string Name => _payload.Kind == PreservedKind.Extension && _payload.ExtensionUri is { } uri
        ? uri
        : _payload.Prefix is { Length: > 0 } prefix ? prefix + ":" + _payload.LocalName : _payload.LocalName;

    /// <summary>Gets the namespace name of the element or attribute, or <see langword="null"/> when it has none (an extension, a record or an attribute without a prefix).</summary>
    public string? NamespaceUri => _payload.NamespaceUri;

    /// <summary>Gets the size of the content in bytes (<see cref="PreservedPayload.ByteSize"/>).</summary>
    public long Bytes => _payload.ByteSize;

    /// <summary>Gets why the content is preserved.</summary>
    public PreservedReason Reason => _reason;
}

/// <summary>A part that the model does not map and that a save copies as it was read, with why it is kept (spec 21 FR-PPTX-032, FR-PPTX-110).</summary>
public sealed class PreservedPartInfo
{
    internal PreservedPartInfo(string partName, string contentType, string relationshipType, long? bytes, PreservedReason reason, string? leadsFrom)
    {
        PartName = partName;
        ContentType = contentType;
        RelationshipType = relationshipType;
        Bytes = bytes;
        Reason = reason;
        LeadsFrom = leadsFrom;
    }

    /// <summary>Gets the name of the part in the package it was read from, for example <c>/ppt/revisionInfo.xml</c>.</summary>
    public string PartName { get; }

    /// <summary>Gets the content type of the part as the package declares it.</summary>
    public string ContentType { get; }

    /// <summary>Gets the type of the first relationship that led to the part, in the order of the traversal of the package.</summary>
    public string RelationshipType { get; }

    /// <summary>Gets the size of the part in bytes when the package declares it, otherwise <see langword="null"/>.</summary>
    public long? Bytes { get; }

    /// <summary>Gets why the part is preserved: <see cref="PreservedReason.UnclaimedRelationship"/> or <see cref="PreservedReason.ReachedFromPreservedPart"/>.</summary>
    public PreservedReason Reason { get; }

    /// <summary>Gets the name of the part that holds the relationship that led to this part, or <see langword="null"/> for a relationship of the package.</summary>
    public string? LeadsFrom { get; }
}

/// <summary>
/// Everything that the model keeps without modelling it: the payloads of the nodes and the parts of the package (spec 21 FR-PPTX-109, FR-PPTX-110). It is
/// what <see cref="Presentation.PreservedContent"/> returns, for DeckView, the command line and the inspector of chapter 40.
/// </summary>
/// <remarks>
/// <para>
/// The inventory is a snapshot: it does not change when the presentation does. <see cref="Items"/> lists the payloads of the nodes that are part of the
/// presentation, in the order in which the readers registered their nodes and, within a node, in the order of <see cref="ModelNode.Preserved"/>, so
/// that two loads of one file give the same list. <see cref="Parts"/> lists the parts in the order of the part graph of the package they were read from.
/// A presentation that was not read from a PPTX-family package, or that has no content of this kind, has an empty inventory.
/// </para>
/// <para>
/// Microsoft 365 content that has no model, such as 3D models (<c>am3d</c>), live camera feeds, narration markers, laser traces, designer metadata,
/// Loop components, revision and changes-info parts, web extensions and task panes, travels the same two ways and is listed like any other
/// content (FR-PPTX-109): as the payload of the node that holds it, or as a part.
/// </para>
/// </remarks>
public sealed class PreservedContentInventory
{
    private readonly ImmutableArray<PreservedItem> _items;
    private readonly ImmutableArray<PreservedPartInfo> _parts;

    private PreservedContentInventory(ImmutableArray<PreservedItem> items, ImmutableArray<PreservedPartInfo> parts)
    {
        _items = items;
        _parts = parts;
    }

    /// <summary>Gets the inventory of a presentation that preserves nothing.</summary>
    public static PreservedContentInventory Empty { get; } = new([], []);

    /// <summary>Gets the preserved payloads with their owners, anchors, kinds, names or URIs, sizes and reasons.</summary>
    public IReadOnlyList<PreservedItem> Items => _items;

    /// <summary>Gets the preserved parts with their names, content types, relationship types, sizes and reasons.</summary>
    public IReadOnlyList<PreservedPartInfo> Parts => _parts;

    /// <summary>Gets a value indicating whether nothing is preserved: no payload and no part.</summary>
    public bool IsEmpty => _items.IsEmpty && _parts.IsEmpty;

    /// <summary>Gets the total size of the payloads and of the parts of which the size is known, in bytes.</summary>
    public long TotalBytes
    {
        get
        {
            long total = 0;
            foreach (PreservedItem item in _items)
            {
                total += item.Bytes;
            }

            foreach (PreservedPartInfo part in _parts)
            {
                total += part.Bytes ?? 0;
            }

            return total;
        }
    }

    /// <summary>Lists the preserved payloads of one node, for the per-element fields of DeckView (spec 21 section 12.1).</summary>
    /// <param name="node">The node.</param>
    /// <returns>The payloads in the order of <see cref="ModelNode.Preserved"/>; empty when the node preserves nothing. Allocates nothing for a node that never had preserved content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<PreservedItem> Describe(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        ImmutableArray<PreservedItem>.Builder items = ImmutableArray.CreateBuilder<PreservedItem>();
        AddItems(node, items);
        return items.ToImmutable();
    }

    /// <summary>Makes the inventory of a presentation.</summary>
    /// <param name="presentation">The presentation. Only the nodes that are part of it count, so a registered node that was removed since is skipped.</param>
    /// <param name="holders">The nodes that carry preserved content, in the order they were registered.</param>
    /// <param name="parts">The preserved parts of the package the presentation was read from, or <see langword="null"/>.</param>
    /// <returns>The inventory.</returns>
    internal static PreservedContentInventory Create(Presentation presentation, IReadOnlyList<ModelNode> holders, PreservedPartCopier? parts)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(holders);
        ImmutableArray<PreservedItem>.Builder items = ImmutableArray.CreateBuilder<PreservedItem>();
        foreach (ModelNode holder in holders)
        {
            if (ReferenceEquals(holder.Presentation, presentation))
            {
                AddItems(holder, items);
            }
        }

        ImmutableArray<PreservedPartInfo> partInfos = parts is null ? [] : DescribeParts(presentation, parts);
        return items.Count == 0 && partInfos.IsEmpty ? Empty : new PreservedContentInventory(items.ToImmutable(), partInfos);
    }

    private static void AddItems(ModelNode node, ImmutableArray<PreservedItem>.Builder items)
    {
        PreservedContent? preserved = node.PreservedOrNull;
        if (preserved is null || preserved.Count == 0)
        {
            return;
        }

        _ = ElementRef.TryOf(node, out ElementRef? reference);
        foreach (PreservedPayload payload in preserved)
        {
            items.Add(new PreservedItem(node, reference, payload, ReasonOf(payload)));
        }
    }

    private static ImmutableArray<PreservedPartInfo> DescribeParts(Presentation presentation, PreservedPartCopier copier)
    {
        ImmutableArray<PreservedPartInfo>.Builder infos = ImmutableArray.CreateBuilder<PreservedPartInfo>(copier.Parts.Length);
        foreach (PreservedPart part in copier.Parts)
        {
            if (presentation.IsPreservedPartRemoved(part.Name))
            {
                continue;
            }

            PreservedLink via = part.Via;
            bool fromPreservedPart = via.Owner is { } owner && copier.TryGetPart(owner, out _);
            infos.Add(new PreservedPartInfo(
                part.Name.Value,
                part.ContentType,
                via.Relationship.Type,
                part.Length,
                fromPreservedPart ? PreservedReason.ReachedFromPreservedPart : PreservedReason.UnclaimedRelationship,
                via.Owner?.Value));
        }

        return infos.ToImmutable();
    }

    // The payload does not record why it was kept, so the reason is read from what it is and from the markup-compatibility context it was read in. The
    // understood set is the default one of the markup-compatibility reader; a load with a wider set can have kept less.
    private static PreservedReason ReasonOf(PreservedPayload payload)
    {
        switch (payload.Kind)
        {
            case PreservedKind.AlternateContent:
                return PreservedReason.AlternateContent;
            case PreservedKind.ProcessContentWrapper:
                return PreservedReason.ProcessContentWrapper;
            case PreservedKind.Extension:
            case PreservedKind.Record:
                return PreservedReason.NoModel;
        }

        string? namespaceUri = payload.NamespaceUri;
        if (payload.Format != PreservedFormat.Ooxml || string.IsNullOrEmpty(namespaceUri))
        {
            return PreservedReason.NoModel;
        }

        if (payload.Prefix is { Length: > 0 } prefix && payload.Mce is { } context && IsListed(context.Ignorable, prefix))
        {
            return PreservedReason.IgnorableNamespace;
        }

        return UnderstoodNamespaces.Default.IsUnderstood(namespaceUri) ? PreservedReason.NoModel : PreservedReason.NotUnderstoodNamespace;
    }

    private static bool IsListed(IReadOnlyList<string> tokens, string prefix)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (string.Equals(tokens[i], prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
