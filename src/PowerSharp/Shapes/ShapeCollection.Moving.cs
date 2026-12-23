// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

// The move of shapes between the collections of one tree, which is no removal: what refers to the shapes stays (spec 09 FR-SHP-012, FR-SHP-208, FR-SHP-259).
public sealed partial class ShapeCollection
{
    // Whether a shape that leaves this collection goes to another one of the same tree.
    private bool _isMovingOut;

    /// <summary>
    /// Moves a shape to another collection of the same tree. It keeps its ID, and with it the connectors, comments, hyperlinks and animations that refer to it; its frame is that of the caller. The caller
    /// holds the change batch, and removes this group when it is empty.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <param name="target">The other collection.</param>
    /// <param name="index">The position in it.</param>
    internal void MoveOut(Shape shape, ShapeCollection target, int index)
    {
        // Noted before the shape leaves: a shape that only changes its parent stays on its place, and so do its connectors.
        using ChangeBatch follow = ConnectorUpdater.Begin(shape);
        _isMovingOut = true;
        try
        {
            _ = DetachAt(IndexOf(shape));
        }
        finally
        {
            _isMovingOut = false;
        }

        target.AttachAt(index, shape);
    }

    /// <summary>
    /// Moves a shape to a collection of another page of the presentation. What refers to it on its page is cleaned up as by a removal, and it gets a new ID; the connectors that go with it stay glued to the
    /// shapes that go with it.
    /// </summary>
    /// <param name="shape">A shape of this collection.</param>
    /// <param name="target">The other collection.</param>
    /// <param name="index">The position in it.</param>
    internal void MoveToOtherTree(Shape shape, ShapeCollection target, int index)
    {
        List<Shape> moved = ListSubtrees([shape]);
        uint[] oldIds = [.. moved.ConvertAll(static node => node.Id)];
        NotifyRemoving(moved);
        FreeConnectorEnds(moved);
        _ = DetachAt(IndexOf(shape));
        target.AttachAt(index, shape);

        var newIds = new Dictionary<uint, uint>(moved.Count);
        for (int i = 0; i < moved.Count; i++)
        {
            _ = newIds.TryAdd(oldIds[i], moved[i].Id);
        }

        foreach (Shape node in moved)
        {
            switch (node)
            {
                case Connector connector:
                    connector.SetEndsAsRead(Rewrite(connector.Start), Rewrite(connector.End));
                    break;
                case UnknownShape unknown:
                    unknown.ReplaceElement(PreservedShapeIds.Replace(unknown.Element, unknown.Id, null));
                    break;
                case UnknownContentPart part:
                    part.ReplaceElement(PreservedShapeIds.Replace(part.Element, part.Id, null));
                    break;
                default:
                    break;
            }
        }

        ConnectionEnd? Rewrite(ConnectionEnd? end)
        {
            return end is { } glue && newIds.TryGetValue(glue.ShapeId, out uint id) ? new ConnectionEnd(id, glue.SiteIndex) : null;
        }
    }

    /// <summary>Removes the group of this collection when nothing is left in it, with the groups around it that held nothing else (FR-SHP-207).</summary>
    internal void RemoveGroupIfEmpty()
    {
        if (Count == 0 && Owner is GroupShape { ParentCollection: not null })
        {
            _ = RemoveEmptiedGroup();
        }
    }

    // Tells the listeners about shapes that are about to leave their tree.
    private void NotifyRemoving(List<Shape> removed)
    {
        if (OwningTree is not { } tree)
        {
            return;
        }

        PowerSharp.Animation.TimingMaintenance.OnShapesRemoving(tree, removed);
        foreach (IShapeRemovalListener listener in FindPresentation()?.ShapeRemovalListeners ?? [])
        {
            foreach (Shape shape in removed)
            {
                listener.OnShapeRemoving(tree, shape);
            }
        }
    }
}
