// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>Removes and moves nodes of a diagram (spec 18 section 6.2). Each method is one change.</summary>
internal static class NodeEditor
{
    internal static void Remove(SmartArtDiagram diagram, SmartArtNode node, NodeRemoval removal)
    {
        ModelProperty.ThrowIfUndefined(removal, nameof(removal));
        SmartArtDataModel data = diagram.Data;
        SmartArtNode parent = ParentOf(diagram, node, "removed");
        List<SmartArtConnection> siblings = ConnectionsBelow(data, parent);
        int position = node.Position;
        var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { node.ModelId };
        siblings.RemoveAt(position);
        if (removal == NodeRemoval.PromoteChildren)
        {
            siblings.InsertRange(position, ConnectionsBelow(data, node));
        }
        else
        {
            var pending = new Stack<SmartArtNode>(node.Children);
            while (pending.TryPop(out SmartArtNode? next))
            {
                _ = removed.Add(next.ModelId);
                foreach (SmartArtNode child in next.Children)
                {
                    pending.Push(child);
                }
            }
        }

        Edit(diagram, () =>
        {
            // The children are moved first, so that the removal does not take their connections with it.
            Place(parent, siblings);
            Delete(data, removed);
        });
    }

    internal static void Move(SmartArtDiagram diagram, SmartArtNode node, SmartArtNode? newParent, int position)
    {
        SmartArtDataModel data = diagram.Data;
        SmartArtNode parent = ParentOf(diagram, node, "moved");
        SmartArtNode target = newParent ?? diagram.Document;
        if (data.Tree.Find(target) is null)
        {
            throw new ArgumentException("The new parent is not a node of the diagram of the node that is moved.", nameof(newParent));
        }

        for (SmartArtNode? above = target; above is not null; above = above.ParentNode)
        {
            if (ReferenceEquals(above, node))
            {
                throw new InvalidOperationException("A node cannot move under itself or one of its descendants.");
            }
        }

        bool sameParent = ReferenceEquals(target, parent);
        int count = target.Children.Count - (sameParent ? 1 : 0);
        if (position < 0 || position > count)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, FormattableString.Invariant($"The position must be from 0 to {count}, the number of other children."));
        }

        if (sameParent && position == node.Position)
        {
            return;
        }

        List<SmartArtConnection> old = ConnectionsBelow(data, parent);
        SmartArtConnection moved = old[node.Position];
        old.RemoveAt(node.Position);
        List<SmartArtConnection> below = sameParent ? old : ConnectionsBelow(data, target);
        below.Insert(position, moved);
        Edit(diagram, () =>
        {
            if (!sameParent)
            {
                Place(parent, old);
            }

            Place(target, below);
        });
    }

    internal static void Promote(SmartArtDiagram diagram, SmartArtNode node)
    {
        SmartArtDataModel data = diagram.Data;
        SmartArtNode parent = ParentOf(diagram, node, "promoted");
        SmartArtNode grandparent = parent.ParentNode
            ?? throw new InvalidOperationException("A node of the top level cannot be promoted.");
        List<SmartArtConnection> siblings = ConnectionsBelow(data, parent);
        SmartArtConnection own = siblings[node.Position];
        List<SmartArtConnection> followers = siblings.GetRange(node.Position + 1, siblings.Count - node.Position - 1);
        siblings.RemoveRange(node.Position, siblings.Count - node.Position);
        List<SmartArtConnection> children = ConnectionsBelow(data, node);
        children.AddRange(followers);
        List<SmartArtConnection> upper = ConnectionsBelow(data, grandparent);
        upper.Insert(parent.Position + 1, own);
        Edit(diagram, () =>
        {
            Place(parent, siblings);
            Place(node, children);
            Place(grandparent, upper);
        });
    }

    internal static void Demote(SmartArtDiagram diagram, SmartArtNode node)
    {
        SmartArtNode parent = ParentOf(diagram, node, "demoted");
        if (node.Position == 0)
        {
            throw new InvalidOperationException("The node has no previous sibling to be demoted under.");
        }

        SmartArtNode previous = parent.Children[node.Position - 1];
        Move(diagram, node, previous, previous.Children.Count);
    }

    internal static void SetAssistant(SmartArtDiagram diagram, SmartArtNode node, bool isAssistant)
    {
        _ = ParentOf(diagram, node, "changed");
        if (node.IsAssistant != isAssistant)
        {
            Edit(diagram, () => node.Point.TypeToken = isAssistant ? DataModelTokens.ToToken(PointType.Assistant) : null);
        }
    }

    internal static void SetText(SmartArtDiagram diagram, SmartArtNode node, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // A body on its own refuses a bad text before anything changes.
        new TextBody().SetText(text);
        TextBody body = node.Text;
        int source = 0;
        while (source < body.Paragraphs.Count && !body.Paragraphs[source].Runs.Any())
        {
            source++;
        }

        if (source == body.Paragraphs.Count)
        {
            source = 0;
        }

        // The paragraph with the first run stays, and the text gets the format of that run from it.
        using var batch = ChangeBatch.Begin(diagram);
        for (int i = body.Paragraphs.Count - 1; i >= 0; i--)
        {
            if (i != source)
            {
                body.RemoveParagraphAt(i);
            }
        }

        body.SetText(text);
    }

    internal static void SetPicture(SmartArtDiagram diagram, SmartArtNode node, PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _ = ParentOf(diagram, node, "given a picture");
        Presentation presentation = diagram.Presentation
            ?? throw new InvalidOperationException("The diagram is not part of a presentation, which stores its pictures. Add its frame to a slide first.");
        Blip blip = presentation.Images.CreateBlip(image);
        using var batch = ChangeBatch.Begin(diagram);
        SmartArtPoint point = diagram.FindPicturePoint(node.Point)
            ?? throw new InvalidOperationException("The layout of the diagram has no picture placeholder for the node " + node.ModelId + ".");
        (point.ShapeProperties ??= new SmartArtShapeProperties()).Format.Fill = new PictureFill(blip, mode: new StretchMode(RelativeRect.None));
        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
    }

    /// <summary>Replaces the node tree (FR-SMA-052). The plan was checked, so nothing fails after the first change but a limit of the text.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="plan">The nodes, a parent before its children, with the index of the parent or -1 for the top level.</param>
    internal static void Replace(SmartArtDiagram diagram, IReadOnlyList<PlannedNode> plan)
    {
        SmartArtDataModel data = diagram.Data;
        SmartArtNode document = diagram.Document;
        Presentation presentation = diagram.Presentation
            ?? throw new InvalidOperationException("The diagram is not part of a presentation, which gives new nodes their IDs. Add its frame to a slide first.");
        var kept = new HashSet<SmartArtNode>(plan.Select(static item => item.Existing).OfType<SmartArtNode>(), ReferenceEqualityComparer.Instance);
        var removed = new HashSet<string>(data.Tree.All.Where(node => !kept.Contains(node)).Select(static node => node.ModelId), StringComparer.OrdinalIgnoreCase);
        SmartArtConnection?[] connections = [.. plan.Select(item => item.Existing is { } node ? data.Tree.Find(node)!.Connection : null)];
        string kind = ModelIdAllocator.Kind(data);
        var used = new HashSet<string>(data.Points.Select(static point => point.ModelId).Concat(data.Connections.Select(static connection => connection.ModelId)), StringComparer.OrdinalIgnoreCase);
        Edit(diagram, () =>
        {
            string[] ids = new string[plan.Count];
            var children = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < plan.Count; i++)
            {
                PlannedNode item = plan[i];
                string parent = item.Parent < 0 ? document.ModelId : ids[item.Parent];
                uint order = children.GetValueOrDefault(parent);
                children[parent] = order + 1;
                if (item.Existing is { } node)
                {
                    ids[i] = node.ModelId;
                    SmartArtConnection connection = connections[i]!;
                    if (!string.Equals(connection.SourceId, parent, StringComparison.OrdinalIgnoreCase))
                    {
                        connection.SourceId = parent;
                    }

                    connection.SourceOrder = order;
                    if (node.IsAssistant != item.IsAssistant)
                    {
                        node.Point.TypeToken = item.IsAssistant ? DataModelTokens.ToToken(PointType.Assistant) : null;
                    }

                    // Text that stays the same keeps the formatting of each of its runs.
                    if (item.Text is { } text && text != SmartArtTextScope.TextOf(node))
                    {
                        SetText(diagram, node, text);
                    }
                }
                else
                {
                    ids[i] = NodeFactory.Append(
                        data, presentation, () => ModelIdAllocator.Allocate(presentation.Ids, kind, used), parent, order, item.IsAssistant ? PointType.Assistant : PointType.Node, NodeFactory.CreateText(item.Text)).ModelId;
                }
            }

            // Last, so that the removal does not take the connections of nodes that stay with it.
            Delete(data, removed);
        });
    }

    // The parent of a node that is in the tree; the document node has none.
    private static SmartArtNode ParentOf(SmartArtDiagram diagram, SmartArtNode node, string verb)
    {
        return diagram.Data.Tree.Find(node)?.Parent
            ?? throw new InvalidOperationException("The node " + node.ModelId + " cannot be " + verb + ": it is the document node or is not in the node tree of the diagram.");
    }

    // The parOf connections to the children, in sibling order.
    private static List<SmartArtConnection> ConnectionsBelow(SmartArtDataModel data, SmartArtNode parent)
    {
        return [.. parent.Children.Select(child => data.Tree.Find(child)!.Connection!)];
    }

    // Makes the connections the children of a node, in this order. A connection that stays keeps the source ID as written.
    private static void Place(SmartArtNode parent, List<SmartArtConnection> children)
    {
        for (int i = 0; i < children.Count; i++)
        {
            if (!string.Equals(children[i].SourceId, parent.ModelId, StringComparison.OrdinalIgnoreCase))
            {
                children[i].SourceId = parent.ModelId;
            }

            children[i].SourceOrder = (uint)i;
        }
    }

    private static void Edit(SmartArtDiagram diagram, Action change)
    {
        HashSet<SmartArtInvariant>? broken = null;
        SmartArtInvariants.BeforeEdit(diagram, ref broken);
        using (ChangeBatch.Begin(diagram))
        {
            change();
            diagram.MarkStale(SmartArtStaleReason.NodeTree);
        }

        SmartArtInvariants.AfterEdit(diagram, broken);
    }

    // Removes data points with their connections, transition points and presentation points (FR-SMA-042).
    private static void Delete(SmartArtDataModel data, HashSet<string> removed)
    {
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.ParentOf && (removed.Contains(connection.SourceId) || removed.Contains(connection.DestinationId)))
            {
                _ = owners.Add(connection.ModelId);
                if (connection.ParentTransition is { } parent)
                {
                    _ = removed.Add(parent.ModelId);
                }

                if (connection.SiblingTransition is { } sibling)
                {
                    _ = removed.Add(sibling.ModelId);
                }
            }
        }

        foreach (SmartArtPoint point in data.Points)
        {
            if (point.IsTransition && point.ConnectionId is { } owner && owners.Contains(owner))
            {
                _ = removed.Add(point.ModelId);
            }
        }

        DeletePresentation(data, removed);
        if (data.Parent is SmartArtDiagram diagram)
        {
            SmartArtAnimationTargets.OnPointsRemoved(diagram, removed);
        }

        for (int i = data.Connections.Count - 1; i >= 0; i--)
        {
            if (removed.Contains(data.Connections[i].SourceId) || removed.Contains(data.Connections[i].DestinationId))
            {
                _ = data.ConnectionList.Items.DetachAt(i);
            }
        }

        for (int i = data.Points.Count - 1; i >= 0; i--)
        {
            if (removed.Contains(data.Points[i].ModelId))
            {
                _ = data.PointList.Items.DetachAt(i);
            }
        }
    }

    // Adds the presentation points that go to the removed ones. A presentation point below one of them that shows a surviving point
    // keeps its overrides and moves up to the nearest surviving one.
    private static void DeletePresentation(SmartArtDataModel data, HashSet<string> removed)
    {
        var alive = new HashSet<string>(
            data.Points.Where(point => point.Type != PointType.Presentation && !removed.Contains(point.ModelId)).Select(static point => point.ModelId),
            StringComparer.OrdinalIgnoreCase);
        var children = new Dictionary<string, List<SmartArtConnection>>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, SmartArtConnection>(StringComparer.OrdinalIgnoreCase);
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.PresentationParentOf && parents.TryAdd(connection.DestinationId, connection))
            {
                if (!children.TryGetValue(connection.SourceId, out List<SmartArtConnection>? list))
                {
                    children.Add(connection.SourceId, list = []);
                }

                list.Add(connection);
            }
        }

        var pending = new Stack<string>(data.Points
            .Where(point => point.Type == PointType.Presentation && point.PropertySet?.PresentationAssociationId is { } id && removed.Contains(id))
            .Select(static point => point.ModelId));
        removed.UnionWith(pending);
        var orphans = new List<SmartArtConnection>();
        while (pending.TryPop(out string? id))
        {
            foreach (SmartArtConnection connection in children.GetValueOrDefault(id) ?? [])
            {
                if (removed.Contains(connection.DestinationId))
                {
                    continue;
                }

                if (data.FindPoint(connection.DestinationId)?.PropertySet?.PresentationAssociationId is { } shown && alive.Contains(shown))
                {
                    orphans.Add(connection);
                }
                else
                {
                    _ = removed.Add(connection.DestinationId);
                    pending.Push(connection.DestinationId);
                }
            }
        }

        var moves = new List<(SmartArtConnection Connection, string Parent)>();
        foreach (SmartArtConnection orphan in orphans)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string above = orphan.SourceId;
            while (removed.Contains(above) && visited.Add(above) && parents.TryGetValue(above, out SmartArtConnection? up))
            {
                above = up.SourceId;
            }

            if (!removed.Contains(above))
            {
                moves.Add((orphan, above));
            }
        }

        var next = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach ((SmartArtConnection connection, string parent) in moves)
        {
            if (!next.TryGetValue(parent, out uint order))
            {
                order = (children.GetValueOrDefault(parent) ?? []).Aggregate(0u, static (end, child) => Math.Max(end, child.SourceOrder + 1));
            }

            connection.SourceId = parent;
            connection.SourceOrder = order;
            next[parent] = order + 1;
        }
    }

    /// <summary>A node of a new tree.</summary>
    /// <param name="Parent">The index of the parent in the plan, or -1 for the top level.</param>
    /// <param name="Text">The text, or <see langword="null"/> to keep it or, for a new node, for none.</param>
    /// <param name="IsAssistant">Whether the node is an assistant.</param>
    /// <param name="Existing">The node that is used again, or <see langword="null"/> for a new one.</param>
    internal readonly record struct PlannedNode(int Parent, string? Text, bool IsAssistant, SmartArtNode? Existing);
}
