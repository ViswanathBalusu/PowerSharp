// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>A relationship that no reader of the model claims, so that the save keeps it as it was read (FR-PPTX-032).</summary>
/// <param name="Owner">
/// The part that holds the relationship, as the source package names it, or <see langword="null"/> for a package relationship. The owner is a part of
/// the model, or a preserved part that the closure of an earlier link reached.
/// </param>
/// <param name="Relationship">
/// The relationship as read, with <see cref="Relationship.ResolvedTarget"/> set to the name of the part it leads to in the source package; an external
/// relationship has none.
/// </param>
internal readonly record struct PreservedLink(PartName? Owner, Relationship Relationship);

/// <summary>
/// A part that the model does not map and that a save therefore copies as it was read, with its relationships (FR-PPTX-032, FR-PPTX-021): a part that no row
/// of the part table claims, or any part that only unclaimed relationships lead to.
/// </summary>
/// <remarks>
/// <para>
/// The part keeps its name, content type and relationships as the source package had them, minus the relationships that the load dropped (PS2104, PS2107).
/// Its content is read from the source package on demand and copied in steps, so that it takes no memory; the source package must therefore stay open
/// while a save from it is possible (spec 21 open question 8), unless <see cref="PreservedPartCopier.Pin"/> moved the content into a blob store.
/// </para>
/// <para>A part belongs to one load and one thread, like the presentation.</para>
/// </remarks>
internal sealed class PreservedPart
{
    private const int CopyBufferLength = 64 * 1024;

    private readonly OpcPart _source;
    private IBlobSource? _pinned;

    internal PreservedPart(OpcPart source, PartKind kind, ImmutableArray<Relationship> relationships, PreservedLink via)
    {
        _source = source;
        Name = source.Name;
        ContentType = source.ContentType;
        Kind = kind;
        Relationships = relationships;
        Via = via;
    }

    /// <summary>Gets the name of the part in the source package.</summary>
    public PartName Name { get; }

    /// <summary>Gets the content type of the part as the source package declares it.</summary>
    public string ContentType { get; }

    /// <summary>Gets the kind that dispatch gave the part: <see cref="PartKind.Unknown"/> for the row "any other part".</summary>
    public PartKind Kind { get; }

    /// <summary>
    /// Gets the relationships of the part in the order of its relationships part: the external ones and the internal ones whose target is a part of the
    /// package, with <see cref="Relationship.ResolvedTarget"/> set. A relationship the load dropped as dangling or malformed is not in the list.
    /// </summary>
    public ImmutableArray<Relationship> Relationships { get; }

    /// <summary>Gets the first relationship, in the order of the traversal of <see cref="PreservedPartCopier.Collect"/>, that led to the part; it says why the part is preserved.</summary>
    public PreservedLink Via { get; }

    /// <summary>Gets a value indicating whether the row of the part table of the kind is binary, so that the loader registers the part as a blob.</summary>
    public bool IsBlob => PptxPartTable.Get(Kind).Payload == PartPayload.Binary;

    /// <summary>Gets a value indicating whether the content is in a blob store (<see cref="PreservedPartCopier.Pin"/>) and no longer read from the source package.</summary>
    public bool IsPinned => _pinned is not null;

    /// <summary>Gets the size of the content in bytes when the source package declares it.</summary>
    public long? Length => _pinned?.Length ?? _source.Length;

    /// <summary>Opens a new stream over the content of the part.</summary>
    /// <returns>The stream; the caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The source package, or the blob store of a pinned part, was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The content cannot be read as the package declares it.</exception>
    public Stream OpenRead()
    {
        return _pinned is { } pinned ? pinned.OpenRead() : _source.OpenRead();
    }

    /// <summary>Copies the content of the part to a stream in steps of 64 KiB; the stream is neither seeked nor closed.</summary>
    /// <param name="output">The writable stream, for example the stream of the ZIP entry of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The source package, or the blob store of a pinned part, was disposed.</exception>
    public void CopyTo(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using Stream input = OpenRead();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferLength);
        try
        {
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    internal void Pin(BlobStore blobs, CancellationToken cancellationToken)
    {
        if (_pinned is not null)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        using Stream input = _source.OpenRead();
        BlobId id = blobs.Add(input, cancellationToken);
        _pinned = blobs.Get(id);
    }
}

/// <summary>
/// The preserved parts and links of a load (spec 21 section 3.2 step 7 and section 6.5, FR-PPTX-032, FR-PPTX-108): the parts that only relationships of
/// unknown type lead to, copied as they were read with their own relationships and their whole closure, and the unknown relationships of the parts the
/// model does map, which a save writes back into their owners. <see cref="Relink"/> then gives a save the parts and links under the names it chose, and
/// the static <c>RemapReferences</c> methods rewrite the relationship references inside preserved payloads when the save renumbers a relationships part.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is preserved.</b> A relationship is <i>modelled</i> when a reader of the model reads it, which the caller tells with a predicate
/// (<see cref="Collect"/>): the loader knows the relationships its mappers consumed. Without a predicate the table decides: an internal relationship is
/// modelled when its type is in the part table (<see cref="PptxPartTable.TryGetByRelationshipType"/>), and an external one always is, because the readers
/// of the owner keep external targets (FR-PPTX-020). The parts that the model owns are those reached from the package relationships through modelled
/// relationships only. Every unmodelled relationship of such an owner, or of the package, is a <see cref="PreservedLink"/>; its target, when the model does
/// not own it, is a <see cref="PreservedPart"/> with every part reachable from it by any relationship, which is what lets an unknown part keep its own
/// pictures, embedded packages and other unknown parts. A target that the model owns stays the model's: a preserved relationship to it follows its name
/// but does not preserve it.
/// </para>
/// <para>
/// <b>Bounded, without recursion.</b> The closure is a breadth-first walk of the part graph that visits each part once, so a cycle ends where it closes, a
/// chain of any length takes no stack, and the work is bounded by the parts and relationships of the package, which chapter 5's limits bound
/// (<c>MaxPackageEntries</c>, <c>MaxRelationshipsPerPart</c>). Cancellation is honoured every few steps.
/// </para>
/// <para>
/// <b>Relinking.</b> Preserved parts keep their names unless the caller's rename map says otherwise (spec 21 section 5.2, "preserved name"), and the
/// writer reserves them in its name allocator (<see cref="ReserveNames"/>) so that no new part takes one. When the writer renames a part, for example a
/// slide, every preserved relationship that leads to it is written with the new name (<see cref="PreservedPartPlan.GetLinks"/>,
/// <see cref="PreservedPart.Relationships"/> through <see cref="Relink"/>); the relationship part writer computes the target text from the resolved name, so
/// the text that was read is not kept. A relationship whose target the save drops is dropped by the part plan (FR-PPTX-069).
/// </para>
/// <para>
/// <b>Identifiers.</b> Every preserved link keeps its identifier, so that a part that was loaded and not touched keeps its relationships part verbatim and
/// the identifiers that the preserved payloads of the owner refer to stay valid (FR-PPTX-064). A preserved part is never renumbered, whatever
/// <c>PartNaming</c> or the identifier policy says, because its content is not interpreted (spec 21 section 8.3): the references inside its bytes keep
/// meaning what they meant. When the writer does renumber an owner (<see cref="RelationshipIdAllocator.Normalize"/>), it passes the links through the
/// renumbering with the owner's other relationships and rewrites its preserved payloads with <see cref="RemapReferences(PreservedPayload, RelationshipRenumbering)"/>.
/// </para>
/// <para>The instance is immutable apart from <see cref="Pin"/>, and belongs to one load and one thread.</para>
/// </remarks>
internal sealed class PreservedPartCopier
{
    private readonly Dictionary<PartName, PreservedPart> _byName;
    private readonly Dictionary<PartName, ImmutableArray<PreservedLink>> _linksByOwner;
    private readonly ImmutableArray<PreservedLink> _packageLinks;

    private PreservedPartCopier(
        ImmutableArray<PreservedPart> parts,
        ImmutableArray<PreservedLink> links,
        Dictionary<PartName, PreservedPart> byName,
        Dictionary<PartName, ImmutableArray<PreservedLink>> linksByOwner,
        ImmutableArray<PreservedLink> packageLinks)
    {
        Parts = parts;
        Links = links;
        _byName = byName;
        _linksByOwner = linksByOwner;
        _packageLinks = packageLinks;
    }

    /// <summary>Gets the preserved parts in the order of the part graph.</summary>
    public ImmutableArray<PreservedPart> Parts { get; }

    /// <summary>Gets the preserved relationships of the package and of the parts that the model owns, the package's first, each owner's in the order of its relationships part.</summary>
    public ImmutableArray<PreservedLink> Links { get; }

    /// <summary>Gets a value indicating whether the load preserved no part and no link.</summary>
    public bool IsEmpty => Parts.IsEmpty && Links.IsEmpty;

    /// <summary>
    /// Finds the preserved parts and links of a loaded package: every unmodelled relationship of the package and of the parts the model owns, and the parts
    /// that only such relationships lead to, with the closure of the parts they relate to.
    /// </summary>
    /// <param name="graph">The part graph of the package (spec 21 section 6.1).</param>
    /// <param name="dispatched">The result of <see cref="PartDispatcher.DispatchAll"/> for the graph; it gives the kind of each part.</param>
    /// <param name="scope">The operation, which supplies the cancellation.</param>
    /// <param name="isModelled">
    /// Tells whether a reader of the model reads a relationship, from the part that holds it (<see langword="null"/> for the package) and the relationship;
    /// <see langword="null"/> uses the part table (see the remarks of the type). It must give the same answer for the same relationship every time.
    /// </param>
    /// <returns>The preserved parts and links.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="isModelled"/> is <see langword="null"/>, or <paramref name="dispatched"/> holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="dispatched"/> lacks a part of the graph.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static PreservedPartCopier Collect(
        PartGraph graph,
        IReadOnlyList<DispatchedPart> dispatched,
        OperationScope scope,
        Func<PartName?, Relationship, bool>? isModelled = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(dispatched);
        ArgumentNullException.ThrowIfNull(scope);
        isModelled ??= IsModelledByTable;
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();

        var kinds = new Dictionary<PartName, PartKind>(dispatched.Count);
        foreach (DispatchedPart part in dispatched)
        {
            ArgumentNullException.ThrowIfNull(part, nameof(dispatched));
            kinds[part.Node.Name] = part.Kind;
        }

        HashSet<PartName> owned = FindOwned(graph, isModelled, ref checkpoint);

        // The unmodelled relationships of the package and of the owned parts, and the targets among them that the model does not own: the roots.
        var links = new List<PreservedLink>();
        var packageLinks = new List<PreservedLink>();
        var linksByOwner = new Dictionary<PartName, List<PreservedLink>>();
        var roots = new List<(PartGraphNode Target, PreservedLink Via)>();
        CollectLinks(null, graph.Package.Relationships, EdgesById(graph.PackageEdges), isModelled, owned, packageLinks, roots, ref checkpoint);
        links.AddRange(packageLinks);
        foreach (PartGraphNode node in graph.Nodes)
        {
            checkpoint.Tick();
            if (!owned.Contains(node.Name))
            {
                continue;
            }

            var own = new List<PreservedLink>();
            CollectLinks(node.Name, node.Part.Relationships, EdgesById(node.Outgoing), isModelled, owned, own, roots, ref checkpoint);
            if (own.Count > 0)
            {
                linksByOwner.Add(node.Name, own);
                links.AddRange(own);
            }
        }

        Dictionary<PartName, PreservedLink> preserved = Close(roots, owned, ref checkpoint);

        ImmutableArray<PreservedPart>.Builder parts = ImmutableArray.CreateBuilder<PreservedPart>(preserved.Count);
        var byName = new Dictionary<PartName, PreservedPart>(preserved.Count);
        foreach (PartGraphNode node in graph.Nodes)
        {
            checkpoint.Tick();
            if (!preserved.TryGetValue(node.Name, out PreservedLink via))
            {
                continue;
            }

            if (!kinds.TryGetValue(node.Name, out PartKind kind))
            {
                throw new ArgumentException("The dispatch result has no entry for the part " + node.Name.Value + ".", nameof(dispatched));
            }

            var part = new PreservedPart(node.Part, kind, RelationshipsOf(node), via);
            parts.Add(part);
            byName.Add(part.Name, part);
        }

        var frozen = new Dictionary<PartName, ImmutableArray<PreservedLink>>(linksByOwner.Count);
        foreach (KeyValuePair<PartName, List<PreservedLink>> entry in linksByOwner)
        {
            frozen.Add(entry.Key, [.. entry.Value]);
        }

        return new PreservedPartCopier(parts.MoveToImmutable(), [.. links], byName, frozen, [.. packageLinks]);
    }

    /// <summary>Finds a preserved part by its name in the source package.</summary>
    /// <param name="name">The name; names compare ignoring the case of ASCII letters.</param>
    /// <param name="part">The part, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part is preserved.</returns>
    public bool TryGetPart(PartName name, out PreservedPart? part)
    {
        return _byName.TryGetValue(name, out part);
    }

    /// <summary>Gets the preserved relationships of a part of the source package or of the package, as read.</summary>
    /// <param name="owner">The name of the part in the source package, or <see langword="null"/> for the package relationships.</param>
    /// <returns>The links in the order of the relationships part; empty when the owner has none.</returns>
    public ImmutableArray<PreservedLink> GetLinks(PartName? owner)
    {
        if (owner is not { } name)
        {
            return _packageLinks;
        }

        return _linksByOwner.TryGetValue(name, out ImmutableArray<PreservedLink> links) ? links : [];
    }

    /// <summary>
    /// Records the names of the preserved parts in the name allocator of the save, so that no new part takes one and a preserved part keeps its number in its
    /// family (spec 21 section 6.4).
    /// </summary>
    /// <param name="allocator">The allocator of the save.</param>
    /// <exception cref="ArgumentNullException"><paramref name="allocator"/> is <see langword="null"/>.</exception>
    public void ReserveNames(PartNameAllocator allocator)
    {
        ArgumentNullException.ThrowIfNull(allocator);
        foreach (PreservedPart part in Parts)
        {
            _ = allocator.Reserve(part.Name);
        }
    }

    /// <summary>
    /// Moves the content of every preserved part into a blob store, so that the parts outlive the source package. A binary part that the loader registered
    /// in the same store is hashed again and found there by content, so it is stored once.
    /// </summary>
    /// <param name="blobs">The blob store, which must outlive the saves from these parts.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blobs"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The source package or the store was disposed.</exception>
    public void Pin(BlobStore blobs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        foreach (PreservedPart part in Parts)
        {
            part.Pin(blobs, cancellationToken);
        }
    }

    /// <summary>
    /// Gives a save the preserved parts and links under the names it chose: each relationship that leads to a renamed part is relinked to the new name
    /// (FR-PPTX-032).
    /// </summary>
    /// <param name="renames">
    /// The name in the saved package by name in the source package, for the parts whose name the save changes (a renumbered slide, for example); parts that
    /// are not in it keep their name. It may name preserved parts too, and may be <see langword="null"/>.
    /// </param>
    /// <returns>The plan entries of the preserved parts, and the preserved links of every owner, relinked.</returns>
    /// <exception cref="ArgumentException">Two preserved parts get one name in the saved package.</exception>
    public PreservedPartPlan Relink(IReadOnlyDictionary<PartName, PartName>? renames = null)
    {
        ImmutableArray<PartPlanEntry>.Builder entries = ImmutableArray.CreateBuilder<PartPlanEntry>(Parts.Length);
        var bySavedName = new Dictionary<PartName, PreservedPart>(Parts.Length);
        foreach (PreservedPart part in Parts)
        {
            PartName saved = Rename(part.Name, renames);
            if (!bySavedName.TryAdd(saved, part))
            {
                throw new ArgumentException("Two preserved parts get the name " + saved.Value + " in the saved package.", nameof(renames));
            }

            var planned = new PlannedPart(saved, part.ContentType, RelinkAll(part.Relationships, renames)) { Source = part.Name };
            entries.Add(new PartPlanEntry(planned, part.Kind));
        }

        return new PreservedPartPlan(this, renames, entries.MoveToImmutable(), bySavedName);
    }

    /// <summary>
    /// Rewrites the relationship identifiers that a preserved payload records, for a part whose relationships were renumbered (spec 21 section 6.5,
    /// FR-PPTX-108); text outside the recorded places is never touched (<see cref="RelationshipReferenceRewriter"/>).
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <param name="renumbering">The renumbering of the relationships part of the part that holds the payload.</param>
    /// <returns><paramref name="payload"/> when no recorded identifier changes; otherwise a new payload with the new identifiers, whose recorded places follow.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static PreservedPayload RemapReferences(PreservedPayload payload, RelationshipRenumbering renumbering)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(renumbering);
        return RelationshipReferenceRewriter.Remap(payload, id => renumbering.TryGetNewId(id, out string? newId) ? newId : null);
    }

    /// <summary>Rewrites the recorded relationship identifiers of every payload of a node, as <see cref="RemapReferences(PreservedPayload, RelationshipRenumbering)"/> does for one.</summary>
    /// <param name="payloads">The payloads, for example the <c>Preserved</c> content of a node.</param>
    /// <param name="renumbering">The renumbering of the relationships part of the part that holds them.</param>
    /// <returns>The new payload of each payload that changed, by reference to the old one; payloads that did not change are not in it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, or <paramref name="payloads"/> holds <see langword="null"/>.</exception>
    public static IReadOnlyDictionary<PreservedPayload, PreservedPayload> RemapReferences(IEnumerable<PreservedPayload> payloads, RelationshipRenumbering renumbering)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(renumbering);
        var changed = new Dictionary<PreservedPayload, PreservedPayload>(ReferenceEqualityComparer.Instance);
        foreach (PreservedPayload payload in payloads)
        {
            ArgumentNullException.ThrowIfNull(payload, nameof(payloads));
            PreservedPayload remapped = RemapReferences(payload, renumbering);
            if (!ReferenceEquals(remapped, payload))
            {
                changed[payload] = remapped;
            }
        }

        return changed;
    }

    // The default of the predicate: an internal relationship is read when the part table knows its type; the external ones are kept by their owners.
    private static bool IsModelledByTable(PartName? owner, Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.External
            || PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? _);
    }

    // The parts that are reached from the package through modelled relationships only, through parts that are reached the same way.
    private static HashSet<PartName> FindOwned(PartGraph graph, Func<PartName?, Relationship, bool> isModelled, ref CancellationCheckpoint checkpoint)
    {
        var owned = new HashSet<PartName>();
        var queue = new Queue<PartGraphNode>();
        foreach (PartGraphEdge edge in graph.PackageEdges)
        {
            checkpoint.Tick();
            if (isModelled(null, edge.Relationship) && owned.Add(edge.Target.Name))
            {
                queue.Enqueue(edge.Target);
            }
        }

        while (queue.Count > 0)
        {
            PartGraphNode node = queue.Dequeue();
            foreach (PartGraphEdge edge in node.Outgoing)
            {
                checkpoint.Tick();
                if (isModelled(node.Name, edge.Relationship) && owned.Add(edge.Target.Name))
                {
                    queue.Enqueue(edge.Target);
                }
            }
        }

        return owned;
    }

    // The unmodelled relationships of one owner, as links; a relationship that the load dropped has no edge and is not external, so it is skipped.
    private static void CollectLinks(
        PartName? owner,
        IEnumerable<Relationship> relationships,
        Dictionary<string, PartGraphEdge> edges,
        Func<PartName?, Relationship, bool> isModelled,
        HashSet<PartName> owned,
        List<PreservedLink> links,
        List<(PartGraphNode Target, PreservedLink Via)> roots,
        ref CancellationCheckpoint checkpoint)
    {
        foreach (Relationship relationship in relationships)
        {
            checkpoint.Tick();
            PartGraphEdge? edge = null;
            if (relationship.TargetMode != TargetMode.External && !edges.TryGetValue(relationship.Id, out edge))
            {
                continue;
            }

            if (isModelled(owner, relationship))
            {
                continue;
            }

            var link = new PreservedLink(owner, edge is null ? relationship : relationship with { ResolvedTarget = edge.Target.Name });
            links.Add(link);
            if (edge is not null && !owned.Contains(edge.Target.Name))
            {
                roots.Add((edge.Target, link));
            }
        }
    }

    // The roots and every part reachable from them that the model does not own, breadth first; each part once, with the link that found it first.
    private static Dictionary<PartName, PreservedLink> Close(
        List<(PartGraphNode Target, PreservedLink Via)> roots,
        HashSet<PartName> owned,
        ref CancellationCheckpoint checkpoint)
    {
        var preserved = new Dictionary<PartName, PreservedLink>();
        var queue = new Queue<PartGraphNode>();
        foreach ((PartGraphNode target, PreservedLink via) in roots)
        {
            if (preserved.TryAdd(target.Name, via))
            {
                queue.Enqueue(target);
            }
        }

        while (queue.Count > 0)
        {
            PartGraphNode node = queue.Dequeue();
            foreach (PartGraphEdge edge in node.Outgoing)
            {
                checkpoint.Tick();
                PartName target = edge.Target.Name;
                if (!owned.Contains(target) && preserved.TryAdd(target, new PreservedLink(node.Name, edge.Relationship with { ResolvedTarget = target })))
                {
                    queue.Enqueue(edge.Target);
                }
            }
        }

        return preserved;
    }

    // The relationships a preserved part is written with: external ones as read, internal ones that have an edge, with the name of the part that was reached.
    private static ImmutableArray<Relationship> RelationshipsOf(PartGraphNode node)
    {
        Dictionary<string, PartGraphEdge> edges = EdgesById(node.Outgoing);
        ImmutableArray<Relationship>.Builder result = ImmutableArray.CreateBuilder<Relationship>(node.Part.Relationships.Count);
        foreach (Relationship relationship in node.Part.Relationships)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                result.Add(relationship);
            }
            else if (edges.TryGetValue(relationship.Id, out PartGraphEdge? edge))
            {
                result.Add(relationship with { ResolvedTarget = edge.Target.Name });
            }
        }

        return result.ToImmutable();
    }

    private static Dictionary<string, PartGraphEdge> EdgesById(IReadOnlyList<PartGraphEdge> edges)
    {
        var byId = new Dictionary<string, PartGraphEdge>(edges.Count, StringComparer.Ordinal);
        foreach (PartGraphEdge edge in edges)
        {
            _ = byId.TryAdd(edge.Relationship.Id, edge);
        }

        return byId;
    }

    internal static PartName Rename(PartName name, IReadOnlyDictionary<PartName, PartName>? renames)
    {
        return renames is not null && renames.TryGetValue(name, out PartName renamed) ? renamed : name;
    }

    internal static ImmutableArray<Relationship> RelinkAll(ImmutableArray<Relationship> relationships, IReadOnlyDictionary<PartName, PartName>? renames)
    {
        if (renames is null || renames.Count == 0 || relationships.IsEmpty)
        {
            return relationships;
        }

        ImmutableArray<Relationship>.Builder? result = null;
        for (int i = 0; i < relationships.Length; i++)
        {
            Relationship relationship = relationships[i];
            if (relationship.TargetMode == TargetMode.Internal
                && relationship.ResolvedTarget is { } target
                && renames.TryGetValue(target, out PartName renamed)
                && renamed != target)
            {
                result ??= relationships.ToBuilder();
                result[i] = relationship with { ResolvedTarget = renamed };
            }
        }

        return result is null ? relationships : result.ToImmutable();
    }
}

/// <summary>
/// The preserved parts and links of a load under the names of one save (<see cref="PreservedPartCopier.Relink"/>): the candidates for the part plan, the
/// relationships to write into each owner, and the content of each part.
/// </summary>
/// <remarks>
/// The writer wires it in three places: <see cref="Entries"/> go to <see cref="PartPlan.Build"/> with the parts of the model; the relationships of the
/// package and of each owner, which the writer takes from <see cref="GetLinks"/>, are merged into the relationships it writes for that owner, with the
/// identifiers they have; and the writer's <see cref="IPptxPartContent"/> asks <see cref="Write"/> first and <see cref="TryGetPart"/> for the blob of a
/// binary part before it asks the area writers.
/// </remarks>
internal sealed class PreservedPartPlan
{
    private readonly PreservedPartCopier _copier;
    private readonly IReadOnlyDictionary<PartName, PartName>? _renames;
    private readonly Dictionary<PartName, PreservedPart> _bySavedName;

    internal PreservedPartPlan(
        PreservedPartCopier copier,
        IReadOnlyDictionary<PartName, PartName>? renames,
        ImmutableArray<PartPlanEntry> entries,
        Dictionary<PartName, PreservedPart> bySavedName)
    {
        _copier = copier;
        _renames = renames;
        Entries = entries;
        _bySavedName = bySavedName;
    }

    /// <summary>
    /// Gets the preserved parts as candidates of the part plan, in the order of the part graph. Each names its source part, so that an unchanged part is
    /// copied verbatim, and carries its relationships relinked to the names of the saved package.
    /// </summary>
    public ImmutableArray<PartPlanEntry> Entries { get; }

    /// <summary>Gets the preserved relationships of an owner with their targets under the names of the saved package; the identifiers are those that were read.</summary>
    /// <param name="owner">The name of the owner in the <b>source</b> package, or <see langword="null"/> for the package relationships.</param>
    /// <returns>The relationships in the order of the relationships part; empty when the owner has none.</returns>
    public ImmutableArray<Relationship> GetLinks(PartName? owner)
    {
        ImmutableArray<PreservedLink> links = _copier.GetLinks(owner);
        if (links.IsEmpty)
        {
            return [];
        }

        ImmutableArray<Relationship>.Builder result = ImmutableArray.CreateBuilder<Relationship>(links.Length);
        foreach (PreservedLink link in links)
        {
            result.Add(link.Relationship);
        }

        return PreservedPartCopier.RelinkAll(result.MoveToImmutable(), _renames);
    }

    /// <summary>Finds the preserved part that a part of the saved package is.</summary>
    /// <param name="savedName">The name in the saved package, as <see cref="PartPlanEntry.Name"/> gives it.</param>
    /// <param name="part">The part, or <see langword="null"/> when the name is not one of a preserved part.</param>
    /// <returns><see langword="true"/> for a preserved part.</returns>
    public bool TryGetPart(PartName savedName, out PreservedPart? part)
    {
        return _bySavedName.TryGetValue(savedName, out part);
    }

    /// <summary>Writes the content of a preserved part, as read, into the stream of its ZIP entry.</summary>
    /// <param name="entry">The entry that the part plan gave the writer.</param>
    /// <param name="output">The stream of the ZIP entry; it is neither closed nor disposed.</param>
    /// <returns><see langword="true"/> when the entry is a preserved part and was written; <see langword="false"/> when it is not, and nothing was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool Write(PartPlanEntry entry, Stream output)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(output);
        if (!_bySavedName.TryGetValue(entry.Name, out PreservedPart? part))
        {
            return false;
        }

        part.CopyTo(output);
        return true;
    }
}
