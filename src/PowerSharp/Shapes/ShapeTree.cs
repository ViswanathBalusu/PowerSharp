// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// The ordered tree of shapes of one slide-like page (ECMA-376 Part 1, <c>p:spTree</c>; spec 09 sections 3.1 and 3.4).
/// Document order is z-order: the first shape of <see cref="Shapes"/> is backmost.
/// </summary>
/// <remarks>
/// <para>
/// Every slide, slide layout, slide master, notes slide, notes master and handout master owns exactly one tree
/// (FR-SHP-001). A tree is created by its page or by a reader and is never moved between pages.
/// </para>
/// <para>
/// This type currently carries the root collection that <see cref="Shape.Tree"/>, <see cref="Shape.ParentGroup"/> and
/// <see cref="Shape.ZIndex"/> build on (T09.01.01). The page ownership, ID allocation, root properties, search and
/// paint-order members of spec 09 section 3.4 are added by T09.01.02; grouping by S09.09 and alignment by S09.12.
/// </para>
/// </remarks>
public sealed class ShapeTree : ModelNode
{
    /// <summary>Initializes an empty, detached tree.</summary>
    internal ShapeTree()
    {
        Shapes = new ShapeCollection(this);
    }

    /// <summary>Gets the top-level shapes of the tree in z-order, index 0 backmost. Groups hold their own children.</summary>
    public ShapeCollection Shapes { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } page ? "ShapeTree of " + page.DiagnosticName : nameof(ShapeTree);
}
