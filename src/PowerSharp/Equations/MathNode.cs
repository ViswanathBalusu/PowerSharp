// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// One node of a math zone or of an argument of a structure: a run or one of the structures of Office Math (spec 19 section 3.3,
/// FR-MTH-003).
/// </summary>
/// <remarks>
/// <para>
/// The hierarchy is closed: the kinds listed in spec 19 section 3.3 are the only ones, so a <c>switch</c> over them is exhaustive.
/// A node has a single owner (FR-MTH-009, spec 01 section 6.1): a <see cref="MathZone"/> or a <see cref="MathArgument"/> that holds
/// it. Inserting a node that already has an owner throws <see cref="InvalidOperationException"/>; <see cref="Clone"/> makes a
/// detached deep copy to insert instead.
/// </para>
/// <para>
/// Every change to a node that lies in a text body marks that body layout-dirty and increases
/// <see cref="PowerSharp.Presentation.Version"/> once per call (FR-MTH-010, FR-TXT-014).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class MathNode : ModelNode
{
    private RunProperties? _controlProperties;

    /// <summary>Initializes a detached node. Only the model types of the document core derive from this class.</summary>
    internal MathNode()
    {
    }

    /// <summary>
    /// Gets the control properties (<c>m:ctrlPr</c>) of a structure: the DrawingML character formatting of its own glyphs, such as
    /// the delimiters, the operator or the radical sign (FR-MTH-006, FR-MTH-051). The properties are created, declaring nothing,
    /// the first time they are read; <see langword="null"/> for a node that has none: a <see cref="MathRun"/>, which formats its
    /// text through its own properties, and a preserved node.
    /// </summary>
    public RunProperties? ControlProperties
    {
        get
        {
            if (!HasControlProperties)
            {
                return null;
            }

            RunProperties? existing = Volatile.Read(ref _controlProperties);
            if (existing is not null)
            {
                return existing;
            }

            // The loser of a race discards its instance, which is attached to this node but referenced by nothing else.
            RunProperties created = Adopt(new RunProperties());
            return Interlocked.CompareExchange(ref _controlProperties, created, null) ?? created;
        }
    }

    /// <summary>Gets a value indicating whether the kind of node has control properties; a run and a preserved node do not.</summary>
    internal virtual bool HasControlProperties => true;

    /// <summary>Gets the control properties if they were created, without creating them; for writers, which write <c>m:ctrlPr</c> only for a node that has them.</summary>
    internal RunProperties? ControlPropertiesOrNull => Volatile.Read(ref _controlProperties);

    /// <summary>
    /// Creates a detached deep copy: the declared values, the control properties, the arguments with their nodes and the preserved
    /// content (FR-MTH-009). The copy has no owner and shares no node with this node.
    /// </summary>
    /// <returns>The copy.</returns>
    public abstract MathNode Clone();

    /// <summary>
    /// Adds the arguments that the node owns, in document order, to <paramref name="arguments"/>: none for a run and a preserved node.
    /// The walks of the model that must not recurse (the nesting check of FR-MTH-008) use it to visit a subtree with an explicit stack.
    /// </summary>
    /// <param name="arguments">The list that receives the arguments; it is not cleared.</param>
    internal abstract void CollectArguments(List<MathArgument> arguments);

    /// <summary>Marks the text body that holds the node layout-dirty before a change is recorded (FR-MTH-010).</summary>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>Creates an argument that this node owns for its whole life, for the constructor of a structure (spec 19 section 3.2 invariant 1).</summary>
    /// <returns>An empty argument that declares nothing.</returns>
    private protected MathArgument CreateArgument()
    {
        return Adopt(new MathArgument());
    }

    /// <summary>Copies the control properties and the preserved content of this node onto the detached <paramref name="copy"/> (FR-MTH-009).</summary>
    /// <param name="copy">The clone, of the same kind, whose declared values and arguments the caller copied.</param>
    private protected void CopyCommonTo(MathNode copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (Volatile.Read(ref _controlProperties) is { } source)
        {
            copy._controlProperties = copy.Adopt(source.Clone());
        }

        MathCloning.CopyPreserved(this, copy);
    }
}

/// <summary>The ordered nodes of a <see cref="MathZone"/> or of a <see cref="MathArgument"/>.</summary>
/// <remarks>
/// Every mutating member marks the text body layout-dirty before the collection records its single change (FR-MTH-010), and checks
/// ownership before it marks, so that a refused insertion changes nothing.
/// </remarks>
internal sealed class MathNodeList : ModelCollection<MathNode>
{
    /// <summary>Initializes the empty list of <paramref name="owner"/>.</summary>
    /// <param name="owner">The zone or argument that holds the nodes.</param>
    internal MathNodeList(ModelNode owner)
        : base(owner)
    {
    }

    private ModelNode OwnerNode => (ModelNode)Owner;

    /// <summary>Appends a detached node.</summary>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The node has an owner (the message names it), contains the owner of the list, or would nest the equation deeper than
    /// <c>MathMaxNestingDepth</c> (FR-MTH-008).
    /// </exception>
    internal void Add(MathNode node)
    {
        Insert(Count, node);
    }

    /// <summary>Inserts a detached node at <paramref name="index"/>.</summary>
    /// <param name="index">The position, from 0 to the number of nodes inclusive.</param>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of nodes.</exception>
    /// <exception cref="InvalidOperationException">
    /// The node has an owner (the message names it), contains the owner of the list, or would nest the equation deeper than
    /// <c>MathMaxNestingDepth</c> (FR-MTH-008).
    /// </exception>
    internal void Insert(int index, MathNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        node.ThrowIfCannotAttachTo(OwnerNode);
        MathNesting.ThrowIfTooDeep(OwnerNode, node);
        if (MathNodeCount.IsCounted(OwnerNode))
        {
            MathNodeCount.Reserve(OwnerNode, MathNodeCount.Of(node));
        }

        TextBody.MarkLayoutDirty(OwnerNode);
        if (Count == 0)
        {
            // Most arguments hold one node (NFR-MTH-005).
            SetCapacity(1);
        }

        AttachAt(index, node);
    }

    /// <summary>Appends a detached node that a reader made. The reader counts nodes and levels itself, and the zone checks the whole when it takes it, so that a tree is not walked again for each of its levels.</summary>
    /// <param name="node">The node.</param>
    internal void AddForRead(MathNode node)
    {
        if (Count == 0)
        {
            SetCapacity(1);
        }

        AttachLastForRead(node);
    }

    /// <summary>Removes the node at <paramref name="index"/>; it is detached and keeps its subtree.</summary>
    /// <param name="index">The position of the node.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of nodes.</exception>
    internal void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        TextBody.MarkLayoutDirty(OwnerNode);
        _ = DetachAt(index);
    }

    /// <summary>Removes every node; clearing an empty list changes nothing.</summary>
    internal void Clear()
    {
        if (Count == 0)
        {
            return;
        }

        TextBody.MarkLayoutDirty(OwnerNode);
        DetachAll();
    }

    /// <summary>
    /// Moves every node of <paramref name="source"/> to the end of this list as one mutation. The source must not be part of a
    /// presentation, so that emptying it records nothing.
    /// </summary>
    /// <param name="source">The list of a detached zone; it is empty afterwards.</param>
    internal void AppendAllFrom(MathNodeList source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Count == 0)
        {
            return;
        }

        // A zone never lies inside the nodes of another zone, so the detached nodes cannot contain this list's owner.
        MathNesting.ThrowIfTooDeep(OwnerNode, source);
        int added = 0;
        foreach (MathNode node in source)
        {
            added += MathNodeCount.Of(node);
        }

        MathNodeCount.Reserve(OwnerNode, added);
        var nodes = new List<MathNode>(source);
        source.DetachAll();
        TextBody.MarkLayoutDirty(OwnerNode);
        AttachRangeAt(Count, nodes);
    }

    /// <summary>
    /// Appends a deep copy of every node of <paramref name="source"/> to this list of a detached owner, recording nothing. The copy has
    /// the shape of the source, which is within the limits, so it is not checked again; a zone copies its <see cref="MathContent.NodeBound"/>.
    /// </summary>
    /// <param name="source">The list to copy.</param>
    internal void AppendClonesOf(MathNodeList source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (Count == 0 && source.Count > 0)
        {
            SetCapacity(source.Count);
        }

        foreach (MathNode node in source)
        {
            AttachLast(node.Clone());
        }
    }
}

/// <summary>Helpers shared by the clone implementations of the math nodes.</summary>
internal static class MathCloning
{
    /// <summary>
    /// Copies the preserved content of <paramref name="source"/> onto the detached <paramref name="copy"/>; payloads are immutable, so the
    /// copy shares them (spec 01 section 6.4).
    /// </summary>
    /// <param name="source">The node whose preserved content is copied.</param>
    /// <param name="copy">The detached copy.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is not { Count: > 0 })
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            copy.Preserved.Add(payload);
        }
    }
}
