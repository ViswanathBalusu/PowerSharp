// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// Adds fields to the <see cref="DeckView"/> nodes of one kind of model node (spec 38 section 5.1, AP9 of spec 01, FR-AIX-110). Core and
/// area chapters each describe their part of the model through contributors that are registered explicitly with a
/// <see cref="DeckViewContributors"/> set; the pipeline does not change when an area adds fields.
/// </summary>
/// <remarks>
/// <para>
/// The node kind is the model type: the pipeline gives a node to every registered contributor whose <see cref="NodeType"/> the node is an
/// instance of, in registration order, so a contributor for <c>Shape</c> and one for a picture type both describe a picture. Nothing is
/// discovered by reflection, which keeps the pipeline safe under NativeAOT and trimming (NFR-AIX-003).
/// </para>
/// <para>
/// <see cref="Fields"/> declares every field the contributor writes, with its static name, detail level and kind; registration reads it
/// once. <see cref="Contribute(object, DeckViewNodeBuilder)"/> writes declared fields only, and the builder drops a field whose level is
/// above the requested one, so the same contributor serves every detail level. A contributor that adds child nodes
/// (<see cref="DeckViewNodeBuilder.AddChild(DeckViewField, object)"/>) lets the contributors of the child's type describe it; the
/// pipeline walks the tree without recursion.
/// </para>
/// <para>
/// An implementation must be deterministic, must read the model without changing it, must not keep the builder after it returns and must
/// be safe to call from several threads on an unchanged presentation. It never builds a field name from document text.
/// </para>
/// </remarks>
public interface IDeckViewContributor
{
    /// <summary>Gets the model type whose nodes this contributor describes: a class or an interface.</summary>
    Type NodeType { get; }

    /// <summary>
    /// Gets a value indicating whether the contributor adds fields that are measured from the drawn slides, which is what <see cref="DescribeOptions.Measure"/> asks for;
    /// <see langword="false"/> unless a contributor says otherwise.
    /// </summary>
    bool Measures => false;

    /// <summary>Gets every field this contributor writes, in declaration order.</summary>
    IReadOnlyList<DeckViewField> Fields { get; }

    /// <summary>Adds this contributor's fields to the view node of <paramref name="node"/>.</summary>
    /// <param name="node">The model node, an instance of <see cref="NodeType"/>.</param>
    /// <param name="builder">The builder of the view node, valid until the method returns.</param>
    void Contribute(object node, DeckViewNodeBuilder builder);
}

/// <summary>A base for contributors of one model type, which receive the node already cast (see <see cref="IDeckViewContributor"/>).</summary>
/// <typeparam name="TNode">The model type whose nodes the contributor describes.</typeparam>
[ModelHierarchy]
public abstract class DeckViewContributor<TNode> : IDeckViewContributor
    where TNode : class
{
    /// <inheritdoc/>
    public Type NodeType => typeof(TNode);

    /// <inheritdoc/>
    public virtual bool Measures => false;

    /// <inheritdoc/>
    public abstract IReadOnlyList<DeckViewField> Fields { get; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="node"/> is not a <typeparamref name="TNode"/>.</exception>
    public void Contribute(object node, DeckViewNodeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(builder);
        if (node is not TNode typed)
        {
            throw new ArgumentException("The contributor describes " + typeof(TNode).Name + " nodes; it was given a " + node.GetType().Name + ".", nameof(node));
        }

        ContributeCore(typed, builder);
    }

    /// <summary>Adds this contributor's fields to the view node of <paramref name="node"/>.</summary>
    /// <param name="node">The model node.</param>
    /// <param name="builder">The builder of the view node, valid until the method returns.</param>
    protected abstract void ContributeCore(TNode node, DeckViewNodeBuilder builder);
}
