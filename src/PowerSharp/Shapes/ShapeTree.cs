// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

/// <summary>
/// The ordered tree of shapes of one slide-like page (ECMA-376 Part 1, <c>p:spTree</c>; spec 09 sections 3.1 and 3.4).
/// Document order is z-order: the first shape of <see cref="Shapes"/> is backmost.
/// </summary>
/// <remarks>
/// <para>
/// Every slide, slide layout, slide master, notes slide, notes master and handout master owns exactly one tree, created
/// with the page and never replaced or moved to another page (FR-SHP-001).
/// </para>
/// <para>
/// The tree owns the shape IDs of its page (spec 09 sections 3.2 and 3.7, IR-ARC-011): the root of the tree has
/// <see cref="RootId"/>, every shape inserted into the tree or into one of its groups gets an ID from the tree's allocator
/// when it has none or when its ID belongs to another tree (FR-SHP-012), and an ID is never handed out twice, even after its
/// shape was removed. A new ID is one greater than the largest ID the tree ever used. IDs handed out inside a batch of agent operations
/// that is rolled back (a dry run or a rejected batch) were never given, so the next run gives the same ones; undo and redo keep the IDs.
/// </para>
/// <para>
/// Grouping and ungrouping are added by S09.09; the reader that fills
/// <see cref="RootProperties"/> from a file is T09.02.03.
/// </para>
/// </remarks>
public sealed partial class ShapeTree : ModelNode
{
    private const string PresentationMLNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string DrawingMLNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // The ID of the root of a new tree (FR-SHP-008).
    private const uint DefaultRootId = 1;

    // The root properties PowerPoint writes for a new tree (FR-SHP-008): root ID 1, an empty name and an all-zero group
    // transform. Payloads are immutable, so every new tree shares them.
    private static readonly PreservedPayload s_defaultRootNonVisualProperties = PreservedPayload.CreateXml(
        PreservedFormat.Ooxml,
        PreservedKind.Element,
        PreservedAnchor.BeforeChild(0),
        PresentationMLNamespace,
        "nvGrpSpPr",
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>",
        prefix: "p",
        namespaces: [new PreservedNamespace("p", PresentationMLNamespace)]);

    private static readonly PreservedPayload s_defaultRootGroupProperties = PreservedPayload.CreateXml(
        PreservedFormat.Ooxml,
        PreservedKind.Element,
        PreservedAnchor.BeforeChild(0),
        PresentationMLNamespace,
        "grpSpPr",
        "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>",
        prefix: "p",
        namespaces: [new PreservedNamespace("p", PresentationMLNamespace), new PreservedNamespace("a", DrawingMLNamespace)]);

    private static readonly PreservedPayload[] s_defaultRootProperties = [s_defaultRootNonVisualProperties, s_defaultRootGroupProperties];

    private ShapeIdAllocator _ids = new();
    private uint _rootId = DefaultRootId;
    private PreservedPayload _rootNonVisualProperties = s_defaultRootNonVisualProperties;
    private PreservedPayload _rootGroupProperties = s_defaultRootGroupProperties;
    private IReadOnlyList<PreservedPayload> _rootProperties = s_defaultRootProperties;

    /// <summary>
    /// Initializes an empty, detached tree whose root has ID 1, an empty name and an all-zero group transform (FR-SHP-008).
    /// </summary>
    internal ShapeTree()
    {
        Shapes = new ShapeCollection(this);
        _ = _ids.TryReserve(DefaultRootId);
    }

    /// <summary>Gets the top-level shapes of the tree in z-order, index 0 backmost. Groups hold their own children.</summary>
    public ShapeCollection Shapes { get; }

    /// <summary>
    /// Gets the ID of the root of the tree (<c>p:spTree/p:nvGrpSpPr/p:cNvPr@id</c>): 1 for a new tree. No shape of the tree
    /// has it (spec 09 section 3.2).
    /// </summary>
    public uint RootId => _rootId;

    /// <summary>
    /// Gets the non-visual and group properties of the root of the tree, in document order: the <c>p:nvGrpSpPr</c> and the
    /// <c>p:grpSpPr</c> of <c>p:spTree</c>, kept as read and written back unchanged (FR-SHP-008, SR-SHP-001). A new tree has
    /// the root ID 1, an empty name and an all-zero group transform.
    /// </summary>
    public IReadOnlyList<PreservedPayload> RootProperties => _rootProperties;

    /// <summary>
    /// Sets the <c>p:nvGrpSpPr</c> of the root as the reader found it (T09.02.03, FR-SHP-008, SR-SHP-001). The root ID is reserved in
    /// the ID allocator of the tree; the default ID 1 is released while no shape is in the tree yet, so that a shape of the file may
    /// have it.
    /// </summary>
    /// <param name="nonVisualProperties">The <c>p:nvGrpSpPr</c> element as read.</param>
    /// <param name="rootId">The <c>p:cNvPr@id</c> of the element, or <see langword="null"/> when it has none that is a valid ID, which keeps the current root ID.</param>
    /// <exception cref="ArgumentNullException"><paramref name="nonVisualProperties"/> is <see langword="null"/>.</exception>
    internal void SetRootNonVisualPropertiesFromFile(PreservedPayload nonVisualProperties, uint? rootId)
    {
        ArgumentNullException.ThrowIfNull(nonVisualProperties);
        if (rootId is { } id && id != _rootId)
        {
            if (Shapes.Count == 0)
            {
                _ids = new ShapeIdAllocator();
            }

            if (_ids.TryReserve(id))
            {
                _rootId = id;
            }
            else
            {
                _ = _ids.TryReserve(_rootId);
            }
        }

        _rootNonVisualProperties = nonVisualProperties;
        _rootProperties = [_rootNonVisualProperties, _rootGroupProperties];
    }

    /// <summary>Sets the <c>p:grpSpPr</c> of the root as the reader found it (T09.02.03, FR-SHP-008, SR-SHP-001).</summary>
    /// <param name="groupProperties">The <c>p:grpSpPr</c> element as read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="groupProperties"/> is <see langword="null"/>.</exception>
    internal void SetRootGroupPropertiesFromFile(PreservedPayload groupProperties)
    {
        ArgumentNullException.ThrowIfNull(groupProperties);
        _rootGroupProperties = groupProperties;
        _rootProperties = [_rootNonVisualProperties, _rootGroupProperties];
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } page ? "ShapeTree of " + page.DiagnosticName : nameof(ShapeTree);

    /// <summary>
    /// Enumerates every shape of the tree depth-first in paint order: each top-level shape in z-order and, right after a
    /// group, the shapes inside it in their own z-order, at any depth (FR-SHP-004). The first shape is painted first.
    /// </summary>
    /// <returns>The shapes; enumeration is lazy and throws <see cref="InvalidOperationException"/> when the tree changes.</returns>
    public IEnumerable<Shape> Descendants()
    {
        return EnumerateSubtrees(Shapes);
    }

    /// <summary>Returns the shape of the tree, at any depth, whose <see cref="Shape.Id"/> is <paramref name="id"/> (FR-SHP-011).</summary>
    /// <param name="id">The shape ID.</param>
    /// <returns>The shape, or <see langword="null"/> when no shape of the tree has the ID (the root's ID included).</returns>
    public Shape? FindById(uint id)
    {
        foreach (Shape shape in Descendants())
        {
            if (shape.Id == id)
            {
                return shape;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns every shape of the tree, at any depth, whose <see cref="Shape.Name"/> is <paramref name="name"/>, compared
    /// ordinally, in paint order (FR-SHP-011). Names need not be unique.
    /// </summary>
    /// <param name="name">The name; the empty string finds the shapes without a name.</param>
    /// <returns>The matching shapes in paint order; empty when none matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public IReadOnlyList<Shape> FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        List<Shape>? matches = null;
        foreach (Shape shape in Descendants())
        {
            if (string.Equals(shape.Name, name, StringComparison.Ordinal))
            {
                (matches ??= []).Add(shape);
            }
        }

        return matches is null ? [] : matches;
    }

    /// <summary>
    /// Returns the first shape of the tree in paint order, at any depth, whose <see cref="Shape.AltText"/> is
    /// <paramref name="altText"/>, compared ordinally (FR-SHP-011). Shapes without alternative text never match.
    /// </summary>
    /// <param name="altText">The alternative text.</param>
    /// <returns>The shape, or <see langword="null"/> when none matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="altText"/> is <see langword="null"/>.</exception>
    public Shape? FindByAltText(string altText)
    {
        ArgumentNullException.ThrowIfNull(altText);
        foreach (Shape shape in Descendants())
        {
            if (string.Equals(shape.AltText, altText, StringComparison.Ordinal))
            {
                return shape;
            }
        }

        return null;
    }

    /// <summary>
    /// Gives an ID of this tree to <paramref name="subtreeRoot"/> and every shape inside it, in paint order, before the
    /// subtree is attached to the tree or to one of its groups. A shape whose ID this tree issued keeps it; a shape whose ID
    /// was read from a file keeps it when the tree has not used it yet; every other shape, a new one (ID 0) or one that comes
    /// from another tree, gets a new ID (FR-SHP-012, IR-ARC-011).
    /// </summary>
    /// <param name="subtreeRoot">The detached shape about to be attached.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Every shape ID of the tree is used.</exception>
    internal void AssignIds(Shape subtreeRoot)
    {
        if (IsIdAssignmentDeferred)
        {
            return;
        }

        // The tree may be detached and join the transaction only when the shape, which the transaction tracks, is attached to it.
        IAllocatorJournal? journal = ModelJournal.FindAllocators(this, subtreeRoot);
        AssignId(subtreeRoot, journal);
        if (subtreeRoot is GroupShape group)
        {
            foreach (Shape shape in EnumerateSubtrees(group.Shapes))
            {
                AssignId(shape, journal);
            }
        }
    }

    // Depth-first, pre-order and without recursion, so the nesting depth does not touch the call stack. Enumerators of the
    // collections are kept, so a change to any of them during enumeration throws. Most trees have no group, and then there is no stack.
    private static IEnumerable<Shape> EnumerateSubtrees(ShapeCollection shapes)
    {
        ModelCollection<Shape>.Enumerator current = shapes.GetEnumerator();
        Stack<ModelCollection<Shape>.Enumerator>? outer = null;
        while (true)
        {
            while (current.MoveNext())
            {
                Shape shape = current.Current;
                yield return shape;
                if (shape is GroupShape group)
                {
                    (outer ??= []).Push(current);
                    current = group.Shapes.GetEnumerator();
                }
            }

            if (outer is null || !outer.TryPop(out current))
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shapes that join the tree keep the ID they were read with and are not entered in the ID
    /// allocator. A reader of a file sets it while it builds the tree and clears it before it settles the IDs of the whole tree at once
    /// (<see cref="TryAdoptReadId"/>, <see cref="ReserveAliasId"/>, <see cref="AssignNewId"/>), because an ID that the tree gave to a duplicate on
    /// arrival could be one that a shape later in the file declares (spec 09 section 6.14, T09.07.02).
    /// </summary>
    internal bool IsIdAssignmentDeferred { get; set; }

    /// <summary>
    /// Enters the ID that a shape was read with in the allocator of the tree and records that the tree issued it, when the shape has an ID
    /// and the tree has not used it yet. The ID keeps its value, 0 and the values above 2,147,483,647 included (FR-SHP-275, IR-ARC-011).
    /// </summary>
    /// <param name="shape">The shape; its ID was assigned outside any tree.</param>
    /// <returns><see langword="true"/> when the tree now owns the ID; <see langword="false"/> when the shape has no ID, or the tree used it already (a duplicate).</returns>
    internal bool TryAdoptReadId(Shape shape)
    {
        return TryReserveReadId(shape, ModelJournal.FindAllocators(this, shape));
    }

    /// <summary>
    /// Marks an ID that a branch of an <c>mc:AlternateContent</c> block uses as taken, so that new IDs are allocated above it (spec 09 section
    /// 6.14 step 2). An ID that is taken already stays as it is.
    /// </summary>
    /// <param name="id">The ID that the branch declares.</param>
    internal void ReserveAliasId(uint id)
    {
        _ = _ids.TryReserve(id, ModelJournal.FindAllocators(this));
    }

    /// <summary>Gives a shape a new ID from the allocator of the tree and records that the tree issued it.</summary>
    /// <param name="shape">The shape.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">Every shape ID of the tree is used.</exception>
    internal void AssignNewId(Shape shape)
    {
        AllocateId(shape, ModelJournal.FindAllocators(this, shape));
    }

    /// <summary>Gives a shape of the tree another ID when the tree has not used it yet, as a merge does with a shape that has this ID in another deck.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the shape has the ID now.</returns>
    internal bool TryGiveId(Shape shape, uint id)
    {
        if (shape.Id == id)
        {
            return true;
        }

        IAllocatorJournal? journal = ModelJournal.FindAllocators(this, shape);
        if (!_ids.TryReserve(id, journal))
        {
            return false;
        }

        shape.IssueId(id, this, journal);
        return true;
    }

    private bool TryReserveReadId(Shape shape, IAllocatorJournal? journal)
    {
        if (!shape.HasId || !_ids.TryReserve(shape.Id, journal))
        {
            return false;
        }

        shape.IssueId(shape.Id, this, journal);
        return true;
    }

    private void AllocateId(Shape shape, IAllocatorJournal? journal)
    {
        shape.IssueId(_ids.Allocate(journal), this, journal);
    }

    private void AssignId(Shape shape, IAllocatorJournal? journal)
    {
        if (ReferenceEquals(shape.IdTree, this))
        {
            return;
        }

        if (shape.IdTree is not null || !TryReserveReadId(shape, journal))
        {
            AllocateId(shape, journal);
        }
    }
}
