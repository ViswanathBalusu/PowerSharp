// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A sequence of math nodes, the content of inline math or one line of display math (<c>m:oMath</c>, <c>CT_OMath</c> of ECMA-376-1
/// section 22.1.2.77; spec 19 section 3.3, FR-MTH-001, FR-MTH-074).
/// </summary>
/// <remarks>
/// <para>
/// A zone is a model node with a single owner (FR-MTH-009): create it with the constructor and give it to a
/// <see cref="MathParagraph"/> or to a math item. Its <see cref="Nodes"/> follow single ownership too: adding a node that already
/// has an owner throws <see cref="InvalidOperationException"/> naming it. Every call that changes the zone records one change and
/// marks the text body that holds it layout-dirty (FR-MTH-010).
/// </para>
/// </remarks>
public sealed partial class MathZone : MathContent
{
    private readonly MathNodeList _nodes;

    /// <summary>Initializes a detached, empty zone.</summary>
    public MathZone()
    {
        _nodes = new MathNodeList(this);
    }

    /// <summary>Gets the nodes of the zone in document order.</summary>
    public IReadOnlyList<MathNode> Nodes => _nodes;

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathZone";

    /// <summary>Appends a detached node.</summary>
    /// <param name="node">The node; it must have no owner, for example because it was built or cloned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="node"/> already has an owner; the message names it. Nothing changes.</exception>
    public void Add(MathNode node)
    {
        _nodes.Add(node);
    }

    /// <summary>Appends a node to a zone that only carries nodes to a builder, which checks them all when it takes them (<see cref="MathNodeList.AddForRead"/>). The nodes are not counted.</summary>
    /// <param name="node">The node.</param>
    internal void AddForRead(MathNode node)
    {
        _nodes.AddForRead(node);
    }

    /// <summary>Inserts a detached node at <paramref name="index"/>; the nodes from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to the number of nodes inclusive.</param>
    /// <param name="node">The node; it must have no owner.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of nodes.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="node"/> already has an owner; the message names it. Nothing changes.</exception>
    public void Insert(int index, MathNode node)
    {
        _nodes.Insert(index, node);
    }

    /// <summary>Removes the node at <paramref name="index"/>; it is detached and keeps its content.</summary>
    /// <param name="index">The position of the node.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of nodes.</exception>
    public void RemoveAt(int index)
    {
        _nodes.RemoveAt(index);
    }

    /// <summary>Removes every node. Clearing an empty zone changes nothing.</summary>
    public void Clear()
    {
        _nodes.Clear();
    }

    /// <summary>
    /// Moves the nodes of a detached zone to the end of this zone as one change (FR-MTH-074). <paramref name="other"/> is empty
    /// afterwards.
    /// </summary>
    /// <param name="other">A detached zone; joining an empty zone changes nothing.</param>
    /// <returns>This zone, so that joins chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="other"/> is this zone, or has an owner (the message names it): join a clone, or remove the zone from its owner
    /// first. Nothing changes.
    /// </exception>
    public MathZone Join(MathZone other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            throw new InvalidOperationException("Cannot join a math zone to itself. Join a clone instead.");
        }

        if (other.IsAttached)
        {
            throw new InvalidOperationException(
                "Cannot join " + other.DiagnosticName + " because it is owned by " + (other.Parent?.DiagnosticName ?? "the presentation")
                + ". Remove it from its owner first, or join a clone.");
        }

        _nodes.AppendAllFrom(other._nodes);
        return this;
    }

    /// <summary>Creates a detached deep copy of the zone: a clone of every node and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathZone Clone()
    {
        var copy = new MathZone();
        copy._nodes.AppendClonesOf(_nodes);
        copy.NodeBound = MathNodeCount.Of(copy);
        MathCloning.CopyPreserved(this, copy);
        return copy;
    }
}
