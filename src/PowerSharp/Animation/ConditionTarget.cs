// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>
/// What a <see cref="TimeCondition"/> refers to (spec 20 section 3.4, FR-ANI-040, SR-ANI-040): a time node by ID
/// (<see cref="TimeNodeReference"/>), the running instances of a node (<see cref="RuntimeNodeReference"/>) or an element of the
/// slide (<see cref="ElementReference"/>). The kinds are the three choices of the schema, so only the model of this library derives
/// from this type.
/// </summary>
[ModelHierarchy]
public abstract record ConditionTarget
{
    private protected ConditionTarget()
    {
    }
}

/// <summary>
/// A reference to a time node of the same timing by its ID (<c>p:tn@val</c>). The reference is kept as read even when no node has the
/// ID; <see cref="TimeCondition.Resolve"/> reports that with PS2011 (FR-ANI-043).
/// </summary>
/// <param name="TimeNodeId">The ID of the <see cref="CommonTimeNode"/> that is referred to.</param>
public sealed record TimeNodeReference(uint TimeNodeId) : ConditionTarget;

/// <summary>A reference to the first, the last or every running instance of the node that the condition belongs to (<c>p:rtn@val</c>).</summary>
public sealed record RuntimeNodeReference : ConditionTarget
{
    /// <summary>Initializes the reference.</summary>
    /// <param name="node">The instances that are referred to.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="node"/> is not a member of <see cref="RuntimeNode"/>.</exception>
    public RuntimeNodeReference(RuntimeNode node)
    {
        ModelProperty.ThrowIfUndefined(node, nameof(node));
        Node = node;
    }

    /// <summary>Gets the instances that are referred to.</summary>
    public RuntimeNode Node { get; }
}

/// <summary>
/// A reference to an element of the slide (<c>p:tgtEl</c>): the slide, a shape or an ink shape, and for a media bookmark trigger the
/// name of the bookmark (FR-ANI-040, FR-ANI-044, FR-ANI-045).
/// </summary>
/// <remarks>
/// The sound target and the sub-targets of a shape (text ranges, chart and SmartArt elements) belong to the animation target model
/// of T20.06.01; until it exists, a condition with such a target keeps it as preserved content of its reader and this record covers
/// the targets that the canonical structure of spec 20 section 6.2 uses.
/// </remarks>
public sealed record ElementReference : ConditionTarget
{
    private ElementReference(ElementTargetKind kind, uint? shapeId, string? bookmarkName)
    {
        Kind = kind;
        ShapeId = shapeId;
        BookmarkName = bookmarkName;
    }

    /// <summary>Gets what the reference points at.</summary>
    public ElementTargetKind Kind { get; }

    /// <summary>Gets the ID of the shape or ink shape (<c>spid</c>), or <see langword="null"/> for the slide.</summary>
    public uint? ShapeId { get; }

    /// <summary>Gets the name of the media bookmark of a bookmark trigger, or <see langword="null"/> when the reference is no bookmark.</summary>
    public string? BookmarkName { get; }

    /// <summary>Creates a reference to the slide.</summary>
    /// <returns>The reference.</returns>
    public static ElementReference ForSlide()
    {
        return new ElementReference(ElementTargetKind.Slide, null, null);
    }

    /// <summary>Creates a reference to a shape.</summary>
    /// <param name="shapeId">The ID of the shape (<c>cNvPr@id</c>).</param>
    /// <param name="bookmarkName">The name of the media bookmark of a bookmark trigger, or <see langword="null"/>.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="ArgumentException"><paramref name="bookmarkName"/> is empty.</exception>
    public static ElementReference ForShape(uint shapeId, string? bookmarkName = null)
    {
        if (bookmarkName is { Length: 0 })
        {
            throw new ArgumentException("A bookmark name cannot be empty; pass null for a reference without a bookmark.", nameof(bookmarkName));
        }

        return new ElementReference(ElementTargetKind.Shape, shapeId, bookmarkName);
    }

    /// <summary>Creates a reference to an ink shape.</summary>
    /// <param name="shapeId">The ID of the ink shape.</param>
    /// <returns>The reference.</returns>
    public static ElementReference ForInk(uint shapeId)
    {
        return new ElementReference(ElementTargetKind.Ink, shapeId, null);
    }
}
