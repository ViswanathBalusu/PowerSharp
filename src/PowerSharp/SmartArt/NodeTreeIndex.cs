// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// The node tree of one state of a data model (FR-SMA-021): what <c>parOf</c> connections reach from the document point. It never changes; the
/// data model drops it together with its index when a point or connection changes.
/// </summary>
internal sealed class NodeTreeIndex
{
    private readonly Dictionary<SmartArtNode, NodePlace> _places = new(ReferenceEqualityComparer.Instance);

    // A damaged file can have several document points, several parents of a node, and cycles. The first document point and the first parent in cxnLst
    // order count. Every node then has one parent, so what is reached from the document point is a tree, and a cycle is not reached at all.
    internal NodeTreeIndex(SmartArtDataModel data)
    {
        Document = data.Points.FirstOrDefault(static point => point.Type == PointType.Document)?.Node;
        if (Document is null)
        {
            All = [];
            return;
        }

        var parented = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        var children = new Dictionary<SmartArtPoint, List<(uint Order, SmartArtNode Node)>>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.ParentOf
                && connection.Source is { IsNode: true } source
                && connection.Destination is { IsNode: true, Type: not PointType.Document } destination
                && parented.Add(destination))
            {
                if (!children.TryGetValue(source, out List<(uint Order, SmartArtNode Node)>? list))
                {
                    children.Add(source, list = []);
                }

                list.Add((connection.SourceOrder, destination.Node));
            }
        }

        var all = new List<SmartArtNode>();
        var pending = new Stack<(SmartArtNode Node, SmartArtNode? Parent, int Level, int Position)>();
        pending.Push((Document, null, 0, 0));
        while (pending.TryPop(out (SmartArtNode Node, SmartArtNode? Parent, int Level, int Position) next))
        {
            // OrderBy is stable, so ties keep the order of cxnLst.
            ReadOnlyCollection<SmartArtNode> own = children.TryGetValue(next.Node.Point, out List<(uint Order, SmartArtNode Node)>? list)
                ? Array.AsReadOnly(list.OrderBy(static child => child.Order).Select(static child => child.Node).ToArray())
                : ReadOnlyCollection<SmartArtNode>.Empty;
            _places.Add(next.Node, new NodePlace(next.Parent, own, next.Level, next.Position));
            if (next.Parent is not null)
            {
                all.Add(next.Node);
            }

            for (int i = own.Count - 1; i >= 0; i--)
            {
                pending.Push((own[i], next.Node, next.Level + 1, i));
            }
        }

        All = all.AsReadOnly();
    }

    internal SmartArtNode? Document { get; }

    // Every node in pre-order, without the document node.
    internal IReadOnlyList<SmartArtNode> All { get; }

    internal NodePlace? Find(SmartArtNode node)
    {
        return _places.GetValueOrDefault(node);
    }

    internal sealed record NodePlace(SmartArtNode? Parent, IReadOnlyList<SmartArtNode> Children, int Level, int Position);
}
