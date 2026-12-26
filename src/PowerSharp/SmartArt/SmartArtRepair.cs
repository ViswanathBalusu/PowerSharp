// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Formatting;

namespace PowerSharp.SmartArt;

/// <summary>
/// Repairs a damaged data model (spec 18 section 8.2), only the model: duplicate model IDs (FR-SMA-403, <see cref="RepairIds"/>), then the node tree,
/// that is, the document point (FR-SMA-400), <c>parOf</c> cycles (FR-SMA-401) and nodes without a parent or with several (FR-SMA-402,
/// <see cref="RepairTree"/>), then what refers to nothing (FR-SMA-404, <see cref="RepairReferences"/>). Each step takes time in proportion to the model.
/// It also finds the definitions of the library for those that the file does not have (FR-SMA-405, <see cref="SubstituteDefinitions"/>).
/// </summary>
internal static class SmartArtRepair
{
    /// <summary>Takes the definitions that a file does not have from the built-in library, by the identifiers on the document point (FR-SMA-405).</summary>
    /// <param name="data">The data model as it was read.</param>
    /// <param name="read">The definitions of the file.</param>
    /// <param name="isLayoutMissing">Whether the file has no layout definition.</param>
    /// <param name="isQuickStyleMissing">Whether the file has no quick-style definition.</param>
    /// <param name="isColorsMissing">Whether the file has no colors definition.</param>
    /// <param name="missing">The kinds that were missing, or the one that the library does not have either; <see langword="null"/> when the file has all.</param>
    /// <returns>The definitions, of which a save writes the substituted ones, or <see langword="null"/> when the library does not have one that is missing.</returns>
    public static SmartArtDefinitions? SubstituteDefinitions(
        SmartArtDataModel data, SmartArtDefinitions read, bool isLayoutMissing, bool isQuickStyleMissing, bool isColorsMissing, out string? missing)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(read);
        missing = null;
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;
        PointPropertySet? names = isLayoutMissing || isQuickStyleMissing || isColorsMissing
            ? data.Points.FirstOrDefault(static point => point.Type == PointType.Document)?.PropertySet
            : null;
        SmartArtDefinitions definitions = read;
        var kinds = new List<string>(3);
        if (isLayoutMissing)
        {
            if (names?.LayoutTypeId is not { } id || !library.TryGetLayout(id, out LayoutDefinition? layout))
            {
                missing = "layout";
                return null;
            }

            definitions = definitions.WithLayout(layout);
            kinds.Add("layout");
        }

        if (isQuickStyleMissing)
        {
            if (names?.QuickStyleTypeId is not { } id || library.IdentifyQuickStyle(id) is not { } style || !library.TryGetQuickStyle(style, out QuickStyleDefinition? quickStyle))
            {
                missing = "quick-style";
                return null;
            }

            definitions = definitions.WithQuickStyle(quickStyle);
            kinds.Add("quick-style");
        }

        if (isColorsMissing)
        {
            if (names?.ColorsTypeId is not { } id || library.IdentifyColors(id) is not { } style || !library.TryGetColors(style, out ColorsDefinition? colors))
            {
                missing = "colors";
                return null;
            }

            definitions = definitions.WithColors(colors);
            kinds.Add("colors");
        }

        missing = kinds.Count == 0 ? null : string.Join(' ', kinds);
        return definitions;
    }

    /// <summary>
    /// Gives every later holder of a model ID a new one; points and connections share the IDs, and the points come first. References keep naming the
    /// first holder, except that the transition points of a connection that lost its ID to a point follow it.
    /// </summary>
    /// <param name="data">A model that was just read.</param>
    /// <param name="ids">What gives the new IDs.</param>
    /// <returns>The new model IDs; empty when nothing was wrong.</returns>
    public static IReadOnlyList<string> RepairIds(SmartArtDataModel data, DeterministicIds ids)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(ids);
        var seen = new HashSet<string>(data.Points.Count + data.Connections.Count, StringComparer.OrdinalIgnoreCase);
        SmartArtPoint[] points = [.. data.Points.Where(point => !seen.Add(point.ModelId))];
        var connections = new List<(SmartArtConnection Connection, SmartArtPoint[] Followers)>();

        // The IDs of the connections in front of the current one, from the first one on that has to have another.
        HashSet<string>? connectionIds = null;
        for (int i = 0; i < data.Connections.Count; i++)
        {
            SmartArtConnection connection = data.Connections[i];
            bool isFree = seen.Add(connection.ModelId);
            if (!isFree && connectionIds is null)
            {
                connectionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                connectionIds.UnionWith(data.Connections.Take(i).Select(static other => other.ModelId));
            }

            bool first = connectionIds?.Add(connection.ModelId) ?? true;
            if (isFree)
            {
                continue;
            }

            SmartArtPoint[] followers = !first
                ? []
                : [.. new[] { connection.ParentTransition, connection.SiblingTransition }
                    .OfType<SmartArtPoint>()
                    .Where(point => string.Equals(point.ConnectionId, connection.ModelId, StringComparison.OrdinalIgnoreCase))];
            connections.Add((connection, followers));
        }

        if (points.Length == 0 && connections.Count == 0)
        {
            return [];
        }

        string kind = ModelIdAllocator.Kind(data);
        var affected = new List<string>();
        foreach (SmartArtPoint point in points)
        {
            point.ModelId = ModelIdAllocator.Allocate(ids, kind, seen);
            affected.Add(point.ModelId);
        }

        foreach ((SmartArtConnection connection, SmartArtPoint[] followers) in connections)
        {
            connection.ModelId = ModelIdAllocator.Allocate(ids, kind, seen);
            affected.Add(connection.ModelId);
            foreach (SmartArtPoint follower in followers)
            {
                follower.ConnectionId = connection.ModelId;
            }
        }

        return affected;
    }

    /// <summary>
    /// Gives every <c>parOf</c> connection its two transition points, removes the transition points that no connection has and the connections that lead to
    /// no point, and closes the gaps in the order of siblings. It expects unique IDs and a sound node tree.
    /// </summary>
    /// <param name="data">The model.</param>
    /// <param name="ids">What gives new transition points their IDs.</param>
    /// <param name="isPresentationBroken">Whether a connection of the presentation points was removed, so that they are no whole tree any more (I6).</param>
    /// <returns>The model IDs of what was removed, created or renumbered, without repetitions; empty when nothing was wrong.</returns>
    public static IReadOnlyList<string> RepairReferences(SmartArtDataModel data, DeterministicIds ids, out bool isPresentationBroken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(ids);
        var affected = new List<string>();
        // Everything is found before anything changes, because a change throws the index of the model away.
        var resolved = new List<(SmartArtConnection Connection, SmartArtPoint? Source, SmartArtPoint? Destination)>(data.Connections.Count);
        resolved.AddRange(data.Connections.Select(static connection => (connection, connection.Source, connection.Destination)));

        var claimed = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        var wanted = new List<(SmartArtConnection Connection, PointType Type, SmartArtPoint? Named, bool Create)>();
        foreach ((SmartArtConnection connection, SmartArtPoint? source, SmartArtPoint? destination) in resolved)
        {
            if (connection.Type != ConnectionType.ParentOf || source is null || destination is null)
            {
                continue;
            }

            Claim(connection, PointType.ParentTransition, connection.ParentTransitionId, source.IsNode && destination.IsNode);
            Claim(connection, PointType.SiblingTransition, connection.SiblingTransitionId, source.IsNode && destination.IsNode);
        }

        // Only now, so that no connection takes a transition point that is another one\u0027s by both of its references.
        var spare = new Dictionary<(PointType, string), Queue<SmartArtPoint>>();
        foreach (SmartArtPoint point in data.Points)
        {
            if (point.IsTransition && point.ConnectionId is { } owner && !claimed.Contains(point))
            {
                (PointType, string) key = (point.Type, owner.ToUpperInvariant());
                if (!spare.TryGetValue(key, out Queue<SmartArtPoint>? queue))
                {
                    spare.Add(key, queue = new Queue<SmartArtPoint>());
                }

                queue.Enqueue(point);
            }
        }

        var assigned = new List<(SmartArtConnection Connection, PointType Type, SmartArtPoint Point)>();
        var missing = new List<(SmartArtConnection Connection, PointType Type)>();
        foreach ((SmartArtConnection connection, PointType type, SmartArtPoint? named, bool create) in wanted)
        {
            if (named is not null && claimed.Add(named))
            {
                assigned.Add((connection, type, named));
                continue;
            }

            SmartArtPoint? found = null;
            if (spare.TryGetValue((type, connection.ModelId.ToUpperInvariant()), out Queue<SmartArtPoint>? queue))
            {
                while (found is null && queue.TryDequeue(out SmartArtPoint? next))
                {
                    found = claimed.Add(next) ? next : null;
                }
            }

            if (found is not null)
            {
                assigned.Add((connection, type, found));
            }
            else if (create)
            {
                missing.Add((connection, type));
            }
        }

        var orphans = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        orphans.UnionWith(data.Points.Where(point => point.IsTransition && !claimed.Contains(point)));
        var dangling = new HashSet<SmartArtConnection>(ReferenceEqualityComparer.Instance);
        foreach ((SmartArtConnection connection, SmartArtPoint? source, SmartArtPoint? destination) in resolved)
        {
            if (source is null || destination is null || orphans.Contains(source) || orphans.Contains(destination))
            {
                _ = dangling.Add(connection);
                affected.Add(connection.ModelId);
            }
        }

        isPresentationBroken = dangling.Any(static connection => connection.Type is ConnectionType.PresentationOf or ConnectionType.PresentationParentOf);
        affected.AddRange(orphans.Select(static point => point.ModelId).Order(StringComparer.Ordinal));

        var created = new List<SmartArtPoint>();
        if (missing.Count > 0)
        {
            var used = new HashSet<string>(data.Points.Select(static point => point.ModelId), StringComparer.OrdinalIgnoreCase);
            used.UnionWith(data.Connections.Select(static connection => connection.ModelId));
            string kind = ModelIdAllocator.Kind(data);
            foreach ((SmartArtConnection connection, PointType type) in missing)
            {
                // The ID that the connection names is kept when it is free; 0 is the default, which names nothing.
                string? id = type == PointType.ParentTransition ? connection.ParentTransitionId : connection.SiblingTransitionId;
                if (id is null or "" or "0" || !used.Add(id))
                {
                    id = ModelIdAllocator.Allocate(ids, kind, used);
                }

                SmartArtPoint point = NodeFactory.CreateTransition(type, connection.ModelId, id, null);
                created.Add(point);
                assigned.Add((connection, type, point));
                affected.Add(id);
            }
        }

        foreach ((SmartArtConnection connection, PointType type, SmartArtPoint point) in assigned)
        {
            if (!string.Equals(point.ConnectionId, connection.ModelId, StringComparison.OrdinalIgnoreCase))
            {
                point.ConnectionId = connection.ModelId;
                affected.Add(point.ModelId);
            }

            string? before = type == PointType.ParentTransition ? connection.ParentTransitionId : connection.SiblingTransitionId;
            if (!string.Equals(before, point.ModelId, StringComparison.OrdinalIgnoreCase))
            {
                if (type == PointType.ParentTransition)
                {
                    connection.ParentTransitionId = point.ModelId;
                }
                else
                {
                    connection.SiblingTransitionId = point.ModelId;
                }

                affected.Add(connection.ModelId);
            }
        }

        var children = new Dictionary<SmartArtPoint, List<SmartArtConnection>>(ReferenceEqualityComparer.Instance);
        foreach ((SmartArtConnection connection, SmartArtPoint? source, _) in resolved)
        {
            if (connection.Type == ConnectionType.ParentOf && !dangling.Contains(connection))
            {
                if (!children.TryGetValue(source!, out List<SmartArtConnection>? list))
                {
                    children.Add(source!, list = []);
                }

                list.Add(connection);
            }
        }

        foreach (List<SmartArtConnection> siblings in children.Values)
        {
            uint order = 0;
            foreach (SmartArtConnection connection in siblings.OrderBy(static connection => connection.SourceOrder))
            {
                if (connection.SourceOrder != order)
                {
                    connection.SourceOrder = order;
                    affected.Add(connection.ModelId);
                }

                order++;
            }
        }

        Detach(data.ConnectionList.Items, dangling);
        Detach(data.PointList.Items, orphans);

        foreach (SmartArtPoint point in created)
        {
            data.PointList.Items.AttachLast(point);
        }

        return [.. affected.Distinct(StringComparer.OrdinalIgnoreCase)];

        // A transition point that names the connection that names it is taken at once.
        void Claim(SmartArtConnection connection, PointType type, string? id, bool create)
        {
            SmartArtPoint? named = id is not null && data.FindPoint(id) is { } point && point.Type == type ? point : null;
            if (named is null
                || !string.Equals(named.ConnectionId, connection.ModelId, StringComparison.OrdinalIgnoreCase)
                || !claimed.Add(named))
            {
                wanted.Add((connection, type, named, create));
            }
        }
    }

    /// <summary>Repairs the node tree of a model that was just read.</summary>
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
        var order = new Dictionary<SmartArtConnection, int>(data.Connections.Count, ReferenceEqualityComparer.Instance);
        var incoming = new Dictionary<SmartArtPoint, List<SmartArtConnection>>(ReferenceEqualityComparer.Instance);
        var removed = new HashSet<SmartArtConnection>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            order[connection] = order.Count;
            if (connection.Type == ConnectionType.ParentOf && connection.Destination is { IsNode: false } other)
            {
                // Only nodes have a place in the tree.
                _ = removed.Add(connection);
                affected.Add(other.ModelId);
            }

            if (connection.Type == ConnectionType.ParentOf && connection.Destination is { IsNode: true } destination)
            {
                if (!incoming.TryGetValue(destination, out List<SmartArtConnection>? list))
                {
                    incoming.Add(destination, list = []);
                }

                list.Add(connection);
            }
        }

        foreach (SmartArtConnection connection in incoming.GetValueOrDefault(document) ?? [])
        {
            if (connection.Source is { IsNode: true })
            {
                _ = removed.Add(connection);
                affected.Add(document.ModelId);
            }
        }

        // A point that repeats the ID of an earlier one cannot be referred to; RepairIds, which runs first, leaves none.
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
            SmartArtPoint parentTransition = NodeFactory.CreateTransition(PointType.ParentTransition, id, ModelIdAllocator.Allocate(ids, data), null);
            SmartArtPoint siblingTransition = NodeFactory.CreateTransition(PointType.SiblingTransition, id, ModelIdAllocator.Allocate(ids, data), null);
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

        Detach(data.ConnectionList.Items, removed);
        Detach(data.PointList.Items, unused);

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

    // From the end, so that the items before keep their places.
    private static void Detach<T>(DataModelList<T>.ItemCollection items, HashSet<T> removed)
        where T : ModelNode
    {
        for (int i = items.Count - 1; i >= 0 && removed.Count > 0; i--)
        {
            if (removed.Contains(items[i]))
            {
                _ = items.DetachAt(i);
            }
        }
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
