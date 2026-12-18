// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>One internal relationship that leads to a part: an edge of the <see cref="PartGraph"/>.</summary>
/// <param name="Source">The node that holds the relationship, or <see langword="null"/> for a package relationship.</param>
/// <param name="Relationship">The relationship as the package layer read it.</param>
/// <param name="Target">The node of the part that the target denotes.</param>
internal sealed record PartGraphEdge(PartGraphNode? Source, Relationship Relationship, PartGraphNode Target);

/// <summary>A relationship that was not followed: an external target, or an internal one that was dropped by a repair.</summary>
/// <param name="Source">The part that holds the relationship, or <see langword="null"/> for a package relationship.</param>
/// <param name="Relationship">The relationship as the package layer read it.</param>
/// <param name="Kind"><see cref="RelationshipResolution.External"/>, <see cref="RelationshipResolution.Missing"/> (PS2104) or <see cref="RelationshipResolution.Invalid"/> (PS2107).</param>
internal sealed record PartGraphLink(PartName? Source, Relationship Relationship, RelationshipResolution Kind);

/// <summary>A part of the package that the part graph reached.</summary>
internal sealed class PartGraphNode
{
    private readonly List<PartGraphEdge> _outgoing = [];
    private readonly List<PartGraphEdge> _incoming = [];

    internal PartGraphNode(OpcPart part, int order)
    {
        Part = part;
        Order = order;
        Outgoing = new ReadOnlyCollection<PartGraphEdge>(_outgoing);
        Incoming = new ReadOnlyCollection<PartGraphEdge>(_incoming);
    }

    /// <summary>Gets the part, under the name that the package kept.</summary>
    public OpcPart Part { get; }

    /// <summary>Gets the name of the part.</summary>
    public PartName Name => Part.Name;

    /// <summary>Gets the zero-based position of the part in the breadth-first order, which fixes the order of reading, diagnostics and new-name allocation (spec 21 section 6.1 step 4).</summary>
    public int Order { get; }

    /// <summary>Gets the edges that leave this part, in relationship order.</summary>
    public IReadOnlyList<PartGraphEdge> Outgoing { get; }

    /// <summary>Gets the edges that lead to this part, in the order in which the traversal found them (the edge that discovered the part is first).</summary>
    public IReadOnlyList<PartGraphEdge> Incoming { get; }

    /// <summary>Gets the edge of the relationship with an identifier, or <see langword="null"/> when this part has no such relationship or it was dropped.</summary>
    /// <param name="relationshipId">The <c>Id</c> of the relationship, compared ordinally.</param>
    /// <returns>The edge, or <see langword="null"/>.</returns>
    public PartGraphEdge? FindOutgoing(string relationshipId)
    {
        foreach (PartGraphEdge edge in _outgoing)
        {
            if (string.Equals(edge.Relationship.Id, relationshipId, StringComparison.Ordinal))
            {
                return edge;
            }
        }

        return null;
    }

    internal void AddOutgoing(PartGraphEdge edge)
    {
        _outgoing.Add(edge);
    }

    internal void AddIncoming(PartGraphEdge edge)
    {
        _incoming.Add(edge);
    }
}

/// <summary>
/// The graph of the parts of a PPTX-family package that can be reached from its package relationships (spec 21 section 6.1, FR-PPTX-020,
/// FR-PPTX-033). The reader loads and writes exactly the parts of this graph, in its order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Traversal.</b> <see cref="Build"/> queues the package relationships in file order. For each relationship it resolves the target with
/// <see cref="RelationshipResolver"/>: an external target is recorded in <see cref="Links"/> and never followed; a target that is missing or
/// malformed is dropped with PS2104 or PS2107 and also recorded there; a target that was visited before adds an edge only; any other target
/// becomes a node and is queued. Parts are then taken from the queue in order and their relationships processed the same way, so the order
/// of <see cref="Nodes"/> is breadth first in relationship order, and cycles end where they close. Part names compare ignoring case and the
/// form of percent-encoding, so two spellings of one name are one node (FR-PPTX-033).
/// </para>
/// <para>
/// <b>Unreachable parts.</b> A part of the package that no path of internal relationships leads to is not a node, is listed in
/// <see cref="UnreachableParts"/> in package order, and is reported with PS2113 (information); it is neither loaded nor written. A relationships
/// part is never reported, and a content-types entry that names no part is the package layer's concern (PS0625), not a part to report.
/// </para>
/// <para>
/// The traversal reads the relationships part of every reachable part (the package layer reads each once and keeps it), and never the content
/// of a part. It honours cancellation at every relationship and part.
/// </para>
/// </remarks>
internal sealed class PartGraph
{
    private readonly Dictionary<PartName, PartGraphNode> _byName;

    private PartGraph(
        OpcPackage package,
        Dictionary<PartName, PartGraphNode> byName,
        List<PartGraphNode> nodes,
        List<PartGraphEdge> packageEdges,
        List<PartGraphLink> links,
        List<OpcPart> unreachable)
    {
        Package = package;
        _byName = byName;
        Nodes = new ReadOnlyCollection<PartGraphNode>(nodes);
        PackageEdges = new ReadOnlyCollection<PartGraphEdge>(packageEdges);
        Links = new ReadOnlyCollection<PartGraphLink>(links);
        UnreachableParts = new ReadOnlyCollection<OpcPart>(unreachable);
    }

    /// <summary>Gets the package that the graph was built from.</summary>
    public OpcPackage Package { get; }

    /// <summary>Gets the reachable parts in breadth-first order from the package relationships, each part once.</summary>
    public IReadOnlyList<PartGraphNode> Nodes { get; }

    /// <summary>Gets the edges of the package relationships, in file order.</summary>
    public IReadOnlyList<PartGraphEdge> PackageEdges { get; }

    /// <summary>
    /// Gets the relationships that are not edges, in traversal order (the package relationships first): the external relationships, which are
    /// kept as written (FR-PPTX-020), and the internal ones that were dropped by PS2104 or PS2107.
    /// </summary>
    public IReadOnlyList<PartGraphLink> Links { get; }

    /// <summary>Gets the parts of the package that no relationship path reaches, in package order; they are not loaded and not written (PS2113).</summary>
    public IReadOnlyList<OpcPart> UnreachableParts { get; }

    /// <summary>Builds the graph of a package and reports the repairs PS2104, PS2105, PS2107 and PS2113.</summary>
    /// <param name="package">The package.</param>
    /// <param name="scope">The operation, which supplies the diagnostics reporter and the cancellation.</param>
    /// <param name="repairs">
    /// The repair log of the load, or <see langword="null"/>: with a log the repairs go through it, once per (code, part) (FR-PPTX-240); without one they are
    /// reported to the reporter of <paramref name="scope"/> directly.
    /// </param>
    /// <returns>The graph.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="ObjectDisposedException">The relationships of a part were not read yet, and the package or its operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part exceeds a limit.</exception>
    public static PartGraph Build(OpcPackage package, OperationScope scope, RepairLog? repairs = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();

        var byName = new Dictionary<PartName, PartGraphNode>();
        var nodes = new List<PartGraphNode>();
        var packageEdges = new List<PartGraphEdge>();
        var links = new List<PartGraphLink>();

        // The nodes list is the queue: a node is appended when it is discovered, and the next node to process is the one at the cursor.
        foreach (Relationship relationship in package.Relationships)
        {
            checkpoint.Tick();
            Follow(package, null, null, relationship, diagnostics, repairs, byName, nodes, packageEdges, links);
        }

        for (int cursor = 0; cursor < nodes.Count; cursor++)
        {
            checkpoint.Tick();
            PartGraphNode node = nodes[cursor];
            foreach (Relationship relationship in node.Part.Relationships)
            {
                checkpoint.Tick();
                Follow(package, node, node.Name, relationship, diagnostics, repairs, byName, nodes, null, links);
            }
        }

        var unreachable = new List<OpcPart>();
        foreach (OpcPart part in package.Parts)
        {
            checkpoint.Tick();
            if (!byName.ContainsKey(part.Name) && !part.Name.IsRelationshipsPart)
            {
                unreachable.Add(part);
                if (repairs is not null)
                {
                    _ = repairs.Report(DiagnosticDescriptors.UnreachablePartDropped, part.Name.Value);
                }
                else
                {
                    diagnostics.Report(DiagnosticDescriptors.UnreachablePartDropped, new DiagnosticLocation(PartName: part.Name.Value));
                }
            }
        }

        return new PartGraph(package, byName, nodes, packageEdges, links, unreachable);
    }

    /// <summary>Gets the node of a part by name; names compare ignoring the case of ASCII letters (FR-PPTX-033).</summary>
    /// <param name="name">The part name.</param>
    /// <returns>The node, or <see langword="null"/> when the part was not reached.</returns>
    public PartGraphNode? GetNode(PartName name)
    {
        return _byName.GetValueOrDefault(name);
    }

    /// <summary>Gets the node of a part by name.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="node">The node, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part was reached.</returns>
    public bool TryGetNode(PartName name, [NotNullWhen(true)] out PartGraphNode? node)
    {
        return _byName.TryGetValue(name, out node);
    }

    private static void Follow(
        OpcPackage package,
        PartGraphNode? sourceNode,
        PartName? source,
        Relationship relationship,
        DiagnosticsReporter diagnostics,
        RepairLog? repairs,
        Dictionary<PartName, PartGraphNode> byName,
        List<PartGraphNode> nodes,
        List<PartGraphEdge>? packageEdges,
        List<PartGraphLink> links)
    {
        ResolvedRelationship resolved = RelationshipResolver.Resolve(package, source, relationship, diagnostics, repairs);
        if (!resolved.IsEdge)
        {
            links.Add(new PartGraphLink(source, relationship, resolved.Kind));
            return;
        }

        OpcPart part = resolved.Part!;
        if (!byName.TryGetValue(part.Name, out PartGraphNode? target))
        {
            target = new PartGraphNode(part, nodes.Count);
            byName.Add(part.Name, target);
            nodes.Add(target);
        }

        var edge = new PartGraphEdge(sourceNode, relationship, target);
        target.AddIncoming(edge);
        if (sourceNode is null)
        {
            packageEdges!.Add(edge);
        }
        else
        {
            sourceNode.AddOutgoing(edge);
        }
    }
}
