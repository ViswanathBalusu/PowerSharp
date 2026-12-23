// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// Removes what refers to a shape when the shape is removed from its tree (spec 09 FR-SHP-255): a chapter that keeps references to shapes by ID registers one with the
/// presentation (<see cref="Presentation.RegisterShapeRemovalListener"/>).
/// </summary>
/// <remarks>
/// The connectors, the comments and the animations (spec 20 FR-ANI-250) that refer to the shape are handled by the removal itself. What a listener changes is part of the removal: one version step, one undo step, and undo brings it back.
/// </remarks>
internal interface IShapeRemovalListener
{
    /// <summary>
    /// Called for every shape that is about to leave the tree, while it is still there: the removed shape and, for a group, each shape inside it, in paint order. A group that the removal leaves empty
    /// goes too and is reported (FR-SHP-207).
    /// </summary>
    /// <param name="tree">The tree that the shape is in.</param>
    /// <param name="shape">The shape, with its ID.</param>
    /// <remarks>The listener must not throw and must not add, move or remove shapes of the tree.</remarks>
    void OnShapeRemoving(ShapeTree tree, Shape shape);
}
