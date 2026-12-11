// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// A group of shapes (ECMA-376 Part 1, <c>p:grpSp</c>; spec 09 sections 3.3 and 3.4). Its children are painted at the
/// group's position in its parent, in their own z-order.
/// </summary>
/// <remarks>
/// This type currently carries the child collection that <see cref="Shape.ParentGroup"/> and <see cref="Shape.Tree"/>
/// build on (T09.01.01). The group transform, formatting, <c>RecalculateBounds</c> and the removal of a group left empty
/// are added by T09.01.07 and S09.09.
/// </remarks>
public sealed class GroupShape : Shape
{
    /// <summary>Initializes an empty, detached group without an ID.</summary>
    internal GroupShape()
    {
        Shapes = new ShapeCollection(this);
    }

    /// <summary>Gets <see cref="ShapeKind.Group"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Group;

    /// <summary>Gets the children of the group in z-order, index 0 backmost.</summary>
    public ShapeCollection Shapes { get; }
}
