// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// A group of shapes (ECMA-376 Part 1, PresentationML <c>p:grpSp</c>; spec 09 sections 3.3, 3.4 and 4.12, IR-SHP-001,
/// FR-SHP-002). Its children are painted at the group's position in its parent, in their own z-order.
/// </summary>
/// <remarks>
/// <para>
/// A group in a shape tree always has at least one child (spec 09 section 3.7): removing the last child through
/// <see cref="ShapeCollection.Remove"/>, <see cref="ShapeCollection.RemoveAt"/> or <see cref="ShapeCollection.Clear"/>
/// removes the group too, and so every enclosing group that would be left empty (FR-SHP-207). A group that is not in a
/// collection may be empty, for example while it is being built. Groups have no connection sites, so connector ends cannot
/// be glued to them (FR-SHP-188).
/// </para>
/// <para>
/// The other members of spec 09 section 3.4 are added by the tasks that own them: <c>RecalculateBounds</c> (T09.09.04) and the formatting
/// (<c>Format</c>, chapter 10).
/// </para>
/// </remarks>
public sealed partial class GroupShape : Shape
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

    /// <summary>
    /// Finds the group to remove when this group is left empty (FR-SHP-207): the outermost enclosing group that holds nothing but this one, at any depth, or this group itself.
    /// </summary>
    /// <returns>The group; it is in a collection when this group is.</returns>
    internal GroupShape FindOutermostEmptied()
    {
        GroupShape outermost = this;
        while (outermost.ParentGroup is { Shapes.Count: 1, ParentCollection: not null } parent)
        {
            outermost = parent;
        }

        return outermost;
    }

    /// <summary>
    /// Takes the children out of this group and the groups out of each other, up to <paramref name="outermost"/>, which was just removed from its collection. Nothing is recorded, because the subtree belongs
    /// to no presentation any more: afterwards every removed shape is detached, keeps its ID and can be inserted elsewhere.
    /// </summary>
    /// <param name="outermost">The group that <see cref="FindOutermostEmptied"/> found.</param>
    internal void TakeApart(GroupShape outermost)
    {
        Shapes.DetachAll();
        for (GroupShape group = this; !ReferenceEquals(group, outermost);)
        {
            GroupShape parent = group.ParentGroup!;
            parent.Shapes.DetachAll();
            group = parent;
        }
    }
}
