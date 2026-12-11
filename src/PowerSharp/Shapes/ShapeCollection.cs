// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// The shapes of a <see cref="ShapeTree"/> or a <see cref="GroupShape"/>, in z-order: index 0 is backmost (spec 09
/// sections 3.2 and 3.4, IR-SHP-002, FR-SHP-003).
/// </summary>
/// <remarks>
/// <para>
/// Every shape of the collection is owned by the tree or group that holds it: its <see cref="ModelNode.Parent"/> is that
/// node. Inserting a shape that already has an owner throws <see cref="System.InvalidOperationException"/> naming the
/// owner; removing a shape detaches it.
/// </para>
/// <para>
/// The typed mutation methods (<c>Add…</c>, <c>Insert…</c>, <c>Remove</c>, <c>RemoveAt</c>, <c>Clear</c>, <c>Move</c>)
/// and the ID allocation on insert are added by T09.01.02; the z-order methods by S09.10; the kind-specific factories by
/// the chapters that own each kind (IR-SHP-002).
/// </para>
/// </remarks>
public sealed class ShapeCollection : ModelCollection<Shape>
{
    /// <summary>Initializes the root collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The tree that holds the collection.</param>
    internal ShapeCollection(ShapeTree owner)
        : base(owner)
    {
    }

    /// <summary>Initializes the child collection of <paramref name="owner"/>.</summary>
    /// <param name="owner">The group that holds the collection.</param>
    internal ShapeCollection(GroupShape owner)
        : base(owner)
    {
    }
}
