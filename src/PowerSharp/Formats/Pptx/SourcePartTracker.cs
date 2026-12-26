// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// One part of the package that a presentation was loaded from, as the dirty-part planner needs to know it (spec 21 section 3.2 step 7 and section 6.6):
/// its name, content type and relationships as they were read, and whether its bytes can be copied as the source stores them.
/// </summary>
/// <param name="Name">The name of the part in the source package; never a relationships part.</param>
/// <param name="ContentType">The content type of the part as the source declared it.</param>
/// <param name="Relationships">
/// Every relationship of the part's relationships part as it was read, the ones that the reader dropped as dangling included, because the source bytes
/// of the relationships part hold them. Internal targets carry <see cref="Relationship.ResolvedTarget"/>.
/// </param>
internal sealed record SourcePart(PartName Name, string ContentType, ImmutableArray<Relationship> Relationships)
{
    /// <summary>
    /// Gets a value indicating whether the part is reachable from the package relationships, so that the reader loaded it. An unreachable part is
    /// not written (PS2113); it is registered only so that the planner knows the set of parts of the source package.
    /// </summary>
    public bool IsReachable { get; init; } = true;

    /// <summary>Gets a value indicating whether the part is one entry of a ZIP source whose compressed bytes can be copied (not flat OPC, not interleaved).</summary>
    public bool CanCopy { get; init; }

    /// <summary>Gets a value indicating whether the source has a relationships part for the part.</summary>
    public bool HasRelationshipsPart { get; init; }

    /// <summary>Gets a value indicating whether the relationships part is one ZIP entry whose compressed bytes can be copied.</summary>
    public bool CanCopyRelationshipsPart { get; init; }
}

/// <summary>
/// Remembers what a presentation was loaded from and which source parts its edits touched since (spec 21 section 3.1 "Source part", section 3.2
/// step 7, section 6.6; FR-PPTX-067, FR-PPTX-068): the parts of the source package, the source part of the model nodes that the reader mapped
/// from them, and the parts that a mutation made dirty.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registration.</b> The reader registers the parts of the package (<see cref="RegisterPart"/>, <see cref="RegisterGraph"/>), the package
/// relationships, the content-types stream and the main part, and, for every node that is the root of what it read from one part (a slide, a layout,
/// a master, a theme, a chart and so on), the node and its part (<see cref="Register"/>). A node that is not registered belongs to the part of its
/// nearest registered ancestor, so the reader registers only the nodes whose part differs from their parent's, and a node that an edit moves to
/// another parent belongs to the part of its new parent at once. Nodes are held by reference identity in a table of this tracker rather than in a
/// field of every node, so that nodes stay small and a presentation that was not loaded from a package pays nothing.
/// </para>
/// <para>
/// <b>Mutations.</b> <see cref="Attach"/> subscribes to the change feed of the presentation (chapter 01, <see cref="PresentationVersion"/>,
/// FR-ARC-031), the one point that every mutation of the model reports to, after the transaction journal has seen it. Each change marks dirty the
/// part of the node whose state or children changed (<see cref="PresentationChange.Scope"/>); a change whose scope is the presentation itself (the
/// slide and master lists, the slide size, a rollback) and a change of a node that no registered node contains mark the main part, which holds the
/// presentation-level content (section 6.6: the main part is dirty whenever the slide, master, section or custom show lists change). A removal also
/// marks every part registered inside the removed subtree: edits of a detached subtree are not reported (it belongs to no presentation), so a subtree
/// that is inserted again later must not be copied from its source. The tracker records edits, not differences: an edit that is undone still counts.
/// The mutations inside a change batch count one by one (<see cref="PresentationVersion.Mutated"/>), because the one change of the batch does not name
/// the parts it touched: applying a theme or a footer changes many pages as one change. That one change marks nothing itself, so a part that the batch
/// left alone is copied from the source. An undo, a redo and a rollback put back what a change marked before.
/// A change that is reported before the main part is registered makes every part dirty.
/// </para>
/// <para>
/// The tracker belongs to one presentation and one thread, like the presentation (spec 01 section 8). Attach it after the reader has built the
/// model, so that the mutations of the load itself do not count, and dispose it to stop listening.
/// </para>
/// </remarks>
internal sealed class SourcePartTracker : IDisposable
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";

    private readonly Dictionary<PartName, SourcePart> _parts = [];
    private readonly List<PartName> _order = [];
    private readonly Dictionary<ModelNode, PartName> _nodes = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PartName> _dirty = [];

    // The parts in the order edits first dirtied them, so that an exact rollback can take back the marks made after a point (see Mark).
    private readonly List<PartName> _edits = [];

    // The parts that MarkDirty named. A rollback does not take them back: what they stand for is not an edit that a transaction records.
    private readonly HashSet<PartName> _marked = [];
    private PresentationVersion? _stamp;
    private bool _everythingDirty;

    // The scope of the last change whose part was marked. A scope below it needs no second look; a node cannot come to another part without a change of another scope in between.
    private ModelNode? _lastMarked;

    /// <summary>Gets the main part, the target of the <c>officeDocument</c> package relationship, or <see langword="null"/> while it is not registered.</summary>
    public PartName? MainPart { get; private set; }

    /// <summary>Gets the package relationships as they were read.</summary>
    public ImmutableArray<Relationship> PackageRelationships { get; private set; } = [];

    /// <summary>Gets a value indicating whether <c>_rels/.rels</c> is one ZIP entry of the source whose compressed bytes can be copied.</summary>
    public bool CanCopyPackageRelationships { get; private set; }

    /// <summary>Gets a value indicating whether <c>[Content_Types].xml</c> is one ZIP entry of the source whose compressed bytes can be copied.</summary>
    public bool CanCopyContentTypes { get; private set; }

    /// <summary>Gets the conformance class the package was read in; never <see cref="OoxmlConformance.AsLoaded"/>.</summary>
    public OoxmlConformance Conformance { get; private set; } = OoxmlConformance.Transitional;

    /// <summary>Gets the registered parts, reachable and unreachable, in the order of registration.</summary>
    public IEnumerable<SourcePart> Parts
    {
        get
        {
            foreach (PartName name in _order)
            {
                yield return _parts[name];
            }
        }
    }

    /// <summary>Gets a value indicating whether a change could not be attributed to a part, so that every part counts as dirty.</summary>
    public bool IsEverythingDirty => _everythingDirty;

    /// <summary>A point in the edits that the tracker has seen.</summary>
    /// <param name="Edits">How many parts edits had dirtied.</param>
    /// <param name="Everything">Whether every part counted as dirty.</param>
    /// <param name="LastMarked">The node whose marks were already made.</param>
    internal readonly record struct Point(int Edits, bool Everything, ModelNode? LastMarked);

    /// <summary>Gets the parts that are dirty, in the ordinal order of their names (case-insensitive, as part names compare).</summary>
    public ImmutableArray<PartName> DirtyParts
    {
        get
        {
            var sorted = new List<PartName>(_dirty.Union(_marked));
            sorted.Sort(static (left, right) => left.CompareTo(right));
            return [.. sorted];
        }
    }

    /// <summary>Registers every part of a package that the reader has built the graph of: the reachable parts with their relationships, the unreachable ones, the package relationships, the content types and the main part.</summary>
    /// <param name="graph">The graph of the source package (spec 21 section 6.1).</param>
    /// <param name="conformance">The conformance class the package was read in.</param>
    /// <returns>The tracker, with the parts registered and no node registered yet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    /// <remarks>
    /// The package layer does not say publicly whether a part is backed by a single entry of its source (an interleaved part is not), so a part of a
    /// ZIP package is taken to be copyable; a part of a flat OPC document never is. A part has a relationships part when it has relationships.
    /// </remarks>
    public static SourcePartTracker RegisterGraph(PartGraph graph, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var tracker = new SourcePartTracker();
        tracker.SetConformance(conformance);
        bool zip = graph.Package.Format == PackageFormat.Zip;
        foreach (PartGraphNode node in graph.Nodes)
        {
            tracker.RegisterPart(Describe(node.Part, zip, reachable: true));
        }

        foreach (Packaging.Opc.OpcPart part in graph.UnreachableParts)
        {
            tracker.RegisterPart(new SourcePart(part.Name, part.ContentType, []) { IsReachable = false });
        }

        tracker.RegisterPackageRelationships([.. graph.Package.Relationships], zip);
        tracker.RegisterContentTypes(zip);
        foreach (PartGraphEdge edge in graph.PackageEdges)
        {
            if (string.Equals(edge.Relationship.Type, OfficeDocumentType, StringComparison.Ordinal))
            {
                tracker.RegisterMainPart(edge.Target.Name);
                break;
            }
        }

        return tracker;
    }

    /// <summary>Records the conformance class the package was read in.</summary>
    /// <param name="conformance">The class; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public void SetConformance(OoxmlConformance conformance)
    {
        if (conformance == OoxmlConformance.AsLoaded || !Enum.IsDefined(conformance))
        {
            throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The class a package was read in is Transitional, Strict or Ecma376First.");
        }

        Conformance = conformance;
    }

    /// <summary>Registers a part of the source package.</summary>
    /// <param name="part">The part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is <c>default</c> or names a relationships part, the relationships are not initialized, or a part with the name is registered already.</exception>
    public void RegisterPart(SourcePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (part.Name == default || part.Name.IsRelationshipsPart)
        {
            throw new ArgumentException("A source part name is default or names a relationships part.", nameof(part));
        }

        if (part.Relationships.IsDefault)
        {
            throw new ArgumentException("The relationships of the source part " + part.Name.Value + " are not initialized.", nameof(part));
        }

        if (!_parts.TryAdd(part.Name, part))
        {
            throw new ArgumentException("The source part " + part.Name.Value + " is registered already.", nameof(part));
        }

        _order.Add(part.Name);
    }

    /// <summary>Registers the package relationships as they were read.</summary>
    /// <param name="relationships">The relationships of <c>_rels/.rels</c>.</param>
    /// <param name="canCopy"><see langword="true"/> when <c>_rels/.rels</c> is one ZIP entry whose compressed bytes can be copied.</param>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public void RegisterPackageRelationships(ImmutableArray<Relationship> relationships, bool canCopy)
    {
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The package relationships are not initialized.", nameof(relationships));
        }

        PackageRelationships = relationships;
        CanCopyPackageRelationships = canCopy;
    }

    /// <summary>Registers the content-types stream of the source.</summary>
    /// <param name="canCopy"><see langword="true"/> when <c>[Content_Types].xml</c> is one ZIP entry whose compressed bytes can be copied.</param>
    public void RegisterContentTypes(bool canCopy)
    {
        CanCopyContentTypes = canCopy;
    }

    /// <summary>Registers the main part, which receives the presentation-level changes.</summary>
    /// <param name="name">The name of a registered part.</param>
    /// <exception cref="ArgumentException">The part is not registered.</exception>
    public void RegisterMainPart(PartName name)
    {
        RequirePart(name, nameof(name));
        MainPart = name;
    }

    /// <summary>Records that a node was read from a part: the node and the nodes under it that are not registered themselves belong to the part.</summary>
    /// <param name="node">The node, typically the root of what the reader built from the part.</param>
    /// <param name="part">The name of a registered part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The part is not registered, or the node is registered with another part.</exception>
    public void Register(ModelNode node, PartName part)
    {
        ArgumentNullException.ThrowIfNull(node);
        RequirePart(part, nameof(part));
        if (_nodes.TryGetValue(node, out PartName existing) && existing != part)
        {
            throw new ArgumentException("The node " + node.DiagnosticName + " is registered with the part " + existing.Value + " already.", nameof(node));
        }

        _nodes[node] = part;
        _lastMarked = null;
    }

    /// <summary>Finds the source part of a node: its own, or that of its nearest registered ancestor.</summary>
    /// <param name="node">The node.</param>
    /// <param name="part">The part, when found.</param>
    /// <returns><see langword="true"/> when the node or an ancestor is registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public bool TryGetSourcePart(ModelNode node, out PartName part)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (_nodes.TryGetValue(current, out part))
            {
                return true;
            }
        }

        part = default;
        return false;
    }

    /// <summary>Gets a registered source part.</summary>
    /// <param name="name">The name.</param>
    /// <param name="part">The part, when registered.</param>
    /// <returns><see langword="true"/> when a part with the name is registered.</returns>
    public bool TryGetPart(PartName name, out SourcePart? part)
    {
        return _parts.TryGetValue(name, out part);
    }

    /// <summary>Starts listening to the mutations of a presentation.</summary>
    /// <param name="presentation">The presentation that was loaded from the registered package.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The tracker is attached already.</exception>
    public void Attach(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (_stamp is not null)
        {
            throw new InvalidOperationException("The source part tracker listens to a presentation already.");
        }

        _stamp = presentation.VersionStamp;
        _stamp.Mutated += OnMutated;
    }

    /// <summary>Marks a part dirty: it is written from the model on the next save. Writers and lazy parts use it for changes that the model does not report.</summary>
    /// <param name="name">The name of the source part; a name that is not registered is ignored (it is a new part, which is written anyway).</param>
    public void MarkDirty(PartName name)
    {
        if (_parts.ContainsKey(name))
        {
            _marked.Add(name);
        }
    }

    /// <summary>Tells whether a source part is dirty: a node mapped to it changed since the load, or it was marked.</summary>
    /// <param name="name">The name of the source part.</param>
    /// <returns><see langword="true"/> when the part must be written from the model.</returns>
    public bool IsDirty(PartName name)
    {
        return _everythingDirty || _dirty.Contains(name) || _marked.Contains(name);
    }

    /// <summary>Remembers what edits dirtied so far, for <see cref="Restore"/>.</summary>
    /// <returns>The point.</returns>
    public Point Mark()
    {
        return new Point(_edits.Count, _everythingDirty, _lastMarked);
    }

    /// <summary>
    /// Takes back the marks of the edits made since a point. Only a rollback that restored the exact model of that point may call it: the parts
    /// that were clean then hold the content of the model again, so the next save copies them.
    /// </summary>
    /// <param name="point">A point that <see cref="Mark"/> gave.</param>
    public void Restore(Point point)
    {
        for (int i = _edits.Count - 1; i >= point.Edits; i--)
        {
            _dirty.Remove(_edits[i]);
            _edits.RemoveAt(i);
        }

        _everythingDirty = point.Everything;
        _lastMarked = point.LastMarked;
    }

    /// <summary>Stops listening to the presentation.</summary>
    public void Dispose()
    {
        if (_stamp is { } stamp)
        {
            stamp.Mutated -= OnMutated;
            _stamp = null;
        }
    }

    private static SourcePart Describe(Packaging.Opc.OpcPart part, bool zip, bool reachable)
    {
        ImmutableArray<Relationship> relationships = [.. part.Relationships];
        bool hasRelationships = !relationships.IsEmpty;
        return new SourcePart(part.Name, part.ContentType, relationships)
        {
            IsReachable = reachable,
            CanCopy = zip,
            HasRelationshipsPart = hasRelationships,
            CanCopyRelationshipsPart = zip && hasRelationships,
        };
    }

    private void RequirePart(PartName name, string parameter)
    {
        if (!_parts.ContainsKey(name))
        {
            throw new ArgumentException("The part " + name.Value + " is not a registered source part.", parameter);
        }
    }

    // Observers must not throw (PresentationVersion): nothing here can, apart from running out of memory.
    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        if (scope is SignatureEdits)
        {
            // The signatures of the next save are no part of the document.
            return;
        }

        switch (kind)
        {
            case ChangeKind.Remove:
                MarkSubtree(node);
                break;
            case ChangeKind.Replace:
                MarkSubtree(previous);
                break;
            case ChangeKind.Clear when removed is not null:
                foreach (ModelNode child in removed)
                {
                    MarkSubtree(child);
                }

                break;
        }

        for (var current = scope as ModelNode; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, _lastMarked))
            {
                return;
            }

            if (_nodes.TryGetValue(current, out PartName part))
            {
                Dirty(part);
                _lastMarked = (ModelNode)scope;
                return;
            }
        }

        _lastMarked = null;
        if (MainPart is { } main)
        {
            Dirty(main);
        }
        else
        {
            _everythingDirty = true;
        }
    }

    private void Dirty(PartName part)
    {
        if (_dirty.Add(part))
        {
            _edits.Add(part);
        }
    }

    // A removed subtree may be edited while detached, which is not reported; mark the parts registered inside it.
    private void MarkSubtree(ModelNode? root)
    {
        if (root is null or RichText.Paragraph or RichText.InlineItem)
        {
            // Text holds no node of another part, and text edits remove many of them: they need no look at every registered node.
            return;
        }

        foreach (KeyValuePair<ModelNode, PartName> entry in _nodes)
        {
            if (root.IsSelfOrAncestorOf(entry.Key))
            {
                Dirty(entry.Value);
            }
        }
    }
}
