// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.Shapes;

// Alignment and distribution (spec 09 section 6.13, S09.12, IR-SHP-010).
public sealed partial class ShapeTree
{
    /// <summary>
    /// Aligns an edge or a center line of the shapes by moving them; sizes and rotations stay (FR-SHP-230..232). The shapes share one parent: the tree, or
    /// a group of it, in whose child space they are then aligned (FR-SHP-236). It is one change of the presentation and one undo step.
    /// </summary>
    /// <param name="shapes">Distinct shapes with the same parent; an empty list changes nothing.</param>
    /// <param name="alignment">What to align.</param>
    /// <param name="options">The reference and the bounds that are measured; <see langword="null"/> for the union of the shapes and their rotated frames.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A shape is not in this tree, is listed twice or has another parent than the others, or the key shape is missing or not one of them.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of an enumeration is not a member of it, or a shape would leave the coordinate range.</exception>
    /// <exception cref="InvalidOperationException">The reference is the slide and the tree is not part of a presentation.</exception>
    public void Align(IReadOnlyList<Shape> shapes, ShapeAlignment alignment, AlignOptions? options = null)
    {
        Aligner.Align(this, shapes, alignment, options ?? new AlignOptions());
    }

    /// <summary>
    /// Spaces the shapes with equal gaps along one axis, in the order of their leading edges, then of their z-order (FR-SHP-233, FR-SHP-234). Relative to
    /// the selection the first and last shapes stay, and fewer than three shapes stay as they are; relative to the slide the first and last shapes go to
    /// its edges and a single shape is centred. The gaps are negative when the shapes are longer than the space. The parents and the undo step are as for
    /// <see cref="Align"/>.
    /// </summary>
    /// <param name="shapes">Distinct shapes with the same parent; an empty list changes nothing.</param>
    /// <param name="direction">The axis.</param>
    /// <param name="options">The reference and the bounds that are measured; <see langword="null"/> for the selection and the rotated frames.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shapes"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A shape is not in this tree, is listed twice or has another parent than the others, or the reference is a key shape.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A value of an enumeration is not a member of it, or a shape would leave the coordinate range.</exception>
    /// <exception cref="InvalidOperationException">The reference is the slide and the tree is not part of a presentation.</exception>
    public void Distribute(IReadOnlyList<Shape> shapes, DistributeDirection direction, DistributeOptions? options = null)
    {
        Distributor.Distribute(this, shapes, direction, options ?? new DistributeOptions());
    }
}
