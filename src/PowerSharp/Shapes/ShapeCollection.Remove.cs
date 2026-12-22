// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

/// <content>Removal with the cleanup of what refers to the removed shapes (spec 09 FR-SHP-186, FR-SHP-207, FR-SHP-255, FR-SHP-256).</content>
public sealed partial class ShapeCollection
{
    /// <summary>
    /// Removes <paramref name="shape"/> from this collection and detaches it, with its subtree and its ID. When it is the last
    /// child of a group, the group is removed too (FR-SHP-207).
    /// </summary>
    /// <remarks>
    /// Nothing of the slide refers to the shape afterwards (FR-SHP-255): the connectors that were glued to it, or to a shape inside it, get a free end and stay where they are
    /// (FR-SHP-186), and the comments anchored to it become comments of the slide. It is one change of the presentation, and undo brings all of it back.
    /// </remarks>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool Remove(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        int index = IndexOf(shape);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Removes the shape at <paramref name="index"/> and detaches it, with its subtree and its ID. When it is the last child of
    /// a group, the group is removed too (FR-SHP-207).
    /// </summary>
    /// <remarks>Connectors, comments and undo behave as for <see cref="Remove"/>.</remarks>
    /// <param name="index">The z position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the count.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        if (Count == 1 && RemoveEmptiedGroup())
        {
            return;
        }

        RemoveWithReferences([this[index]], ChangeKind.Remove, index);
    }

    /// <summary>
    /// Removes and detaches every shape of this collection; the collection of a group removes the group too (FR-SHP-207).
    /// Clearing an empty collection changes nothing.
    /// </summary>
    /// <remarks>Connectors, comments and undo behave as for <see cref="Remove"/>.</remarks>
    public void Clear()
    {
        if (Count == 0)
        {
            return;
        }

        if (RemoveEmptiedGroup())
        {
            return;
        }

        RemoveWithReferences([.. this], ChangeKind.Clear, -1);
    }

    // Removes the group that holds this collection, with the enclosing groups that hold nothing else, instead of leaving it empty (FR-SHP-207). A group that is in no collection may be empty.
    private bool RemoveEmptiedGroup()
    {
        if (Owner is not GroupShape { ParentCollection: not null } group)
        {
            return false;
        }

        GroupShape outermost = group.FindOutermostEmptied();
        ShapeCollection holder = outermost.ParentCollection!;
        holder.RemoveWithReferences([outermost], ChangeKind.Remove, holder.IndexOf(outermost), group);
        return true;
    }
    /// <summary>Removes shapes of this collection with everything that refers to them, as one change of the presentation.</summary>
    /// <param name="roots">The shapes to remove: one of this collection, or all.</param>
    /// <param name="kind">The change to record: <see cref="ChangeKind.Remove"/> for one shape, <see cref="ChangeKind.Clear"/> for all.</param>
    /// <param name="index">The position of the one shape, or -1.</param>
    /// <param name="emptied">The group whose children are taken out of it after the removal, or <see langword="null"/>.</param>
    private void RemoveWithReferences(Shape[] roots, ChangeKind kind, int index, GroupShape? emptied = null)
    {
        var owner = (ModelNode)Owner;
        var stamp = PresentationVersion.Find(owner);
        using var mutation = MutationScope.Begin(stamp);
        stamp?.BeginBatch();
        try
        {
            List<Shape> removed = ListSubtrees(roots);
            if (OwningTree is { } tree)
            {
                foreach (IShapeRemovalListener listener in FindPresentation()?.ShapeRemovalListeners ?? [])
                {
                    foreach (Shape shape in removed)
                    {
                        listener.OnShapeRemoving(tree, shape);
                    }
                }
            }

            FreeConnectorEnds(removed);
            if (kind == ChangeKind.Clear)
            {
                DetachAll();
            }
            else
            {
                _ = DetachAt(index);
                emptied?.TakeApart((GroupShape)roots[0]);
            }
        }
        finally
        {
            stamp?.EndBatch(kind, owner, kind == ChangeKind.Clear ? null : roots[0], index, kind == ChangeKind.Clear ? roots : null);
        }
    }

    // Frees the ends of the connectors outside the removed shapes that are glued to one of them (FR-SHP-186). A connector that is removed too keeps its ends, so that a removed group can be added again
    // with its connectors in place.
    private void FreeConnectorEnds(List<Shape> removed)
    {
        var ids = new HashSet<uint>(removed.Count);
        var gone = new HashSet<Shape>(removed.Count, ReferenceEqualityComparer.Instance);
        foreach (Shape shape in removed)
        {
            _ = gone.Add(shape);
            if (shape.HasId)
            {
                _ = ids.Add(shape.Id);
            }
        }

        // Found first and changed afterwards: the walk does not go on over a change.
        ShapeCollection top = this;
        while (top.Owner is GroupShape { ParentCollection: { } outer })
        {
            top = outer;
        }

        List<Connector>? glued = null;
        foreach (Shape shape in ListSubtrees(top))
        {
            if (shape is Connector connector && (Names(connector.Start) || Names(connector.End)) && !gone.Contains(connector))
            {
                (glued ??= []).Add(connector);
            }
        }

        foreach (Connector connector in glued ?? [])
        {
            connector.Start = Names(connector.Start) ? null : connector.Start;
            connector.End = Names(connector.End) ? null : connector.End;
        }

        bool Names(ConnectionEnd? end)
        {
            return end is { } glue && ids.Contains(glue.ShapeId);
        }
    }

    // The shapes and everything inside them in paint order, without recursion, so that the nesting depth does not touch the call stack.
    private static List<Shape> ListSubtrees(IReadOnlyList<Shape> roots)
    {
        var shapes = new List<Shape>(roots.Count);
        var pending = new Stack<Shape>();
        for (int i = roots.Count - 1; i >= 0; i--)
        {
            pending.Push(roots[i]);
        }

        while (pending.TryPop(out Shape? shape))
        {
            shapes.Add(shape);
            if (shape is GroupShape group)
            {
                for (int i = group.Shapes.Count - 1; i >= 0; i--)
                {
                    pending.Push(group.Shapes[i]);
                }
            }
        }

        return shapes;
    }
}
