// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// Repairs the node tree of a damaged data model: the document point (FR-SMA-400), <c>parOf</c> cycles (FR-SMA-401), and nodes without
/// a parent or with several (FR-SMA-402). Only the model changes.
/// </summary>
internal static class SmartArtRepair
{
    /// <summary>Repairs a model that was just read.</summary>
    /// <param name="data">The model.</param>
    /// <param name="ids">What gives new connections and transition points their IDs.</param>
    /// <returns>The model IDs of the points that were repaired, without repetitions; empty when nothing was wrong.</returns>
    public static IReadOnlyList<string> RepairTree(SmartArtDataModel data, DeterministicIds ids)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(ids);
        var affected = new List<string>();
        SmartArtPoint document = RepairDocument(data, affected);

        // The index of the model is built again after a change, so everything is found and every ID made before anything changes.
        var order = new Dictionary<SmartArtConnection, int>(ReferenceEqualityComparer.Instance);
        var incoming = new Dictionary<SmartArtPoint, List<SmartArtConnection>>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            order[connection] = order.Count;
            if (connection.Type == ConnectionType.ParentOf && connection.Destination is { IsNode: true } destination)
            {
                if (!incoming.TryGetValue(destination, out List<SmartArtConnection>? list))
                {
                    incoming.Add(destination, list = []);
                }

                list.Add(connection);
            }
        }

        var removed = new HashSet<SmartArtConnection>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in incoming.GetValueOrDefault(document) ?? [])
        {
            if (connection.Source is { IsNode: true })
            {
                _ = removed.Add(connection);
                affected.Add(document.ModelId);
            }
        }

        // A point that repeats the ID of an earlier one cannot be referred to; it is left to the repair of duplicate IDs.
        SmartArtPoint[] nodes = [.. data.Points.Where(point => point.IsNode && !ReferenceEquals(point, document) && ReferenceEquals(data.FindPoint(point.ModelId), point))];
        var parents = new Dictionary<SmartArtPoint, SmartArtConnection>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtPoint node in nodes)
        {
            foreach (SmartArtConnection connection in incoming.GetValueOrDefault(node) ?? [])
            {
                if (connection.Source is { IsNode: true } && !parents.TryAdd(node, connection))
                {
                    _ = removed.Add(connection);
                    affected.Add(node.ModelId);
                }
            }
        }

        Dictionary<SmartArtPoint, SmartArtConnection> cut = BreakCycles(nodes, parents, order);

        // Nodes without a parent go below the document point. A connection that was cut or names no node as its source is kept for that.
        var attached = new List<(SmartArtPoint Node, SmartArtConnection? Connection)>();
        foreach (SmartArtPoint node in nodes)
        {
            if (parents.ContainsKey(node))
            {
                continue;
            }

            SmartArtConnection? connection = cut.GetValueOrDefault(node);
            foreach (SmartArtConnection dangling in incoming.GetValueOrDefault(node) ?? [])
            {
                if (dangling.Source is { IsNode: true })
                {
                    continue;
                }

                if (connection is null)
                {
                    connection = dangling;
                }
                else
                {
                    _ = removed.Add(dangling);
                }
            }

            attached.Add((node, connection));
            affected.Add(node.ModelId);
        }

        if (attached.Count == 0 && removed.Count == 0)
        {
            return [.. affected.Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        var created = new List<SmartArtPoint>();
        var connections = new List<SmartArtConnection>();
        var appended = new List<SmartArtConnection>();
        foreach ((SmartArtPoint node, SmartArtConnection? existing) in attached)
        {
            if (existing is not null)
            {
                appended.Add(existing);
                continue;
            }

            string id = ModelIdAllocator.Allocate(ids, data);
            SmartArtPoint parentTransition = NodeFactory.CreateTransition(PointType.ParentTransition, id, ids, null, data);
            SmartArtPoint siblingTransition = NodeFactory.CreateTransition(PointType.SiblingTransition, id, ids, null, data);
            var connection = new SmartArtConnection(id, ConnectionType.ParentOf, document.ModelId, node.ModelId)
            {
                ParentTransitionId = parentTransition.ModelId,
                SiblingTransitionId = siblingTransition.ModelId,
            };
            created.Add(parentTransition);
            created.Add(siblingTransition);
            connections.Add(connection);
            appended.Add(connection);
        }

        // The parents whose children change, with the children that stay, in their order.
        var changed = new Dictionary<SmartArtPoint, List<SmartArtConnection>>(ReferenceEqualityComparer.Instance);
        if (appended.Count > 0)
        {
            changed.Add(document, []);
        }

        foreach (SmartArtConnection connection in removed)
        {
            if (connection.Source is { IsNode: true } source)
            {
                _ = changed.TryAdd(source, []);
            }
        }

        foreach (SmartArtConnection connection in parents.Values.OrderBy(connection => connection.SourceOrder).ThenBy(connection => order[connection]))
        {
            if (changed.TryGetValue(connection.Source!, out List<SmartArtConnection>? children))
            {
                children.Add(connection);
            }
        }

        // Transition points of the removed connections go with them, unless another connection names them.
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unused = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            foreach (SmartArtPoint? transition in new[] { connection.ParentTransition, connection.SiblingTransition })
            {
                if (transition is not null)
                {
                    _ = removed.Contains(connection) ? unused.Add(transition) : named.Add(transition.ModelId);
                }
            }
        }

        _ = unused.RemoveWhere(point => named.Contains(point.ModelId));

        foreach (SmartArtConnection connection in appended)
        {
            connection.SourceId = document.ModelId;
        }

        if (appended.Count > 0)
        {
            changed[document].AddRange(appended);
        }

        foreach (List<SmartArtConnection> children in changed.Values)
        {
            for (int i = 0; i < children.Count; i++)
            {
                children[i].SourceOrder = (uint)i;
            }
        }

        for (int i = data.Connections.Count - 1; i >= 0; i--)
        {
            if (removed.Contains(data.Connections[i]))
            {
                _ = data.ConnectionList.Items.DetachAt(i);
            }
        }

        for (int i = data.Points.Count - 1; i >= 0; i--)
        {
            if (unused.Contains(data.Points[i]))
            {
                _ = data.PointList.Items.DetachAt(i);
            }
        }

        foreach (SmartArtPoint point in created)
        {
            data.PointList.Items.AttachLast(point);
        }

        foreach (SmartArtConnection connection in connections)
        {
            data.ConnectionList.Items.AttachLast(connection);
        }

        return [.. affected.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    // The first document point stays; later ones become nodes. A model without one gets one with a free integer ID.
    private static SmartArtPoint RepairDocument(SmartArtDataModel data, List<string> affected)
    {
        SmartArtPoint[] documents = [.. data.Points.Where(static point => point.Type == PointType.Document)];
        if (documents.Length == 0)
        {
            int id = 0;
            while (data.FindPoint(id.ToString(CultureInfo.InvariantCulture)) is not null || data.FindConnection(id.ToString(CultureInfo.InvariantCulture)) is not null)
            {
                id++;
            }

            var created = new SmartArtPoint(id.ToString(CultureInfo.InvariantCulture), PointType.Document) { PropertySet = new PointPropertySet() };
            data.PointList.IsDeclared = true;
            data.PointList.Items.AttachAt(0, created);
            affected.Add(created.ModelId);
            return created;
        }

        for (int i = 1; i < documents.Length; i++)
        {
            documents[i].TypeToken = null;
            affected.Add(documents[i].ModelId);
        }

        return documents[0];
    }

    // Each node has one parent here at most. In every ring of parents, the connection that comes last in cxnLst closes it and is cut.
    private static Dictionary<SmartArtPoint, SmartArtConnection> BreakCycles(
        SmartArtPoint[] nodes, Dictionary<SmartArtPoint, SmartArtConnection> parents, Dictionary<SmartArtConnection, int> order)
    {
        var cut = new Dictionary<SmartArtPoint, SmartArtConnection>(ReferenceEqualityComparer.Instance);
        var done = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        var path = new List<SmartArtPoint>();
        var onPath = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtPoint node in nodes)
        {
            path.Clear();
            onPath.Clear();
            SmartArtPoint? current = node;
            while (current is not null && !done.Contains(current) && onPath.Add(current))
            {
                path.Add(current);
                current = parents.GetValueOrDefault(current)?.Source;
            }

            if (current is not null && onPath.Contains(current))
            {
                SmartArtPoint last = path.Skip(path.IndexOf(current)).MaxBy(point => order[parents[point]])!;
                cut.Add(last, parents[last]);
                _ = parents.Remove(last);
            }

            done.UnionWith(path);
        }

        return cut;
    }
}
