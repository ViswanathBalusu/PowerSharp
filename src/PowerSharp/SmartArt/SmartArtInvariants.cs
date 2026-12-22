// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>The invariants of a SmartArt diagram; the values are the numbers of spec 18 section 3.1.</summary>
internal enum SmartArtInvariant
{
    /// <summary>I1: there is one document point.</summary>
    DocumentPoint = 1,

    /// <summary>I2: the nodes are a tree below the document point.</summary>
    NodeTree = 2,

    /// <summary>I3: the source orders of siblings are 0 to n−1.</summary>
    SiblingOrder = 3,

    /// <summary>I4: each <c>parOf</c> connection has its two transition points.</summary>
    Transitions = 4,

    /// <summary>I5: points and connections share one space of unique model IDs.</summary>
    UniqueIds = 5,

    /// <summary>I6: the presentation points are a tree below the one of the document point.</summary>
    PresentationTree = 6,

    /// <summary>I7: presentation points carry no text.</summary>
    PresentationText = 7,

    /// <summary>I8: the diagram has its definitions.</summary>
    Definitions = 8,

    /// <summary>I9: node keys are unique.</summary>
    NodeKeys = 9,
}

/// <summary>One violation of an invariant.</summary>
/// <param name="Invariant">The invariant.</param>
/// <param name="PointIds">The model IDs of the points concerned.</param>
/// <param name="ConnectionIds">The model IDs of the connections concerned.</param>
internal sealed record SmartArtViolation(SmartArtInvariant Invariant, IReadOnlyList<string> PointIds, IReadOnlyList<string> ConnectionIds)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        return "I" + ((int)Invariant).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Invariant
            + " points [" + string.Join(", ", PointIds) + "] connections [" + string.Join(", ", ConnectionIds) + "]";
    }
}

/// <summary>Checks the invariants I1 to I9 of a SmartArt diagram (spec 18 section 3.1). It changes nothing; the repairs of a damaged file are made from its findings.</summary>
internal static class SmartArtInvariants
{
    /// <summary>Checks a diagram.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <returns>The violations by invariant, and those of one invariant in the order of the file.</returns>
    public static IReadOnlyList<SmartArtViolation> Check(SmartArtDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        SmartArtDataModel data = diagram.Data;
        var found = new List<SmartArtViolation>();
        CheckDocument(data, found);
        CheckNodeTree(data, found);
        CheckSiblingOrder(data, found);
        CheckTransitions(data, found);
        CheckIds(data, found);
        CheckPresentationTree(data, found);
        foreach (SmartArtPoint point in data.Points)
        {
            if (point.Type == PointType.Presentation && point.TextBody is { } text && text.GetPlainText().Length > 0)
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.PresentationText, [point.ModelId], []));
            }
        }

        if (diagram.Definitions is null)
        {
            found.Add(new SmartArtViolation(SmartArtInvariant.Definitions, [], []));
        }

        CheckKeys(data.Tree.All, static node => node.Key, found);
        return found;
    }

    /// <summary>Notes in debug builds which invariants a diagram violates before an edit; a damaged file can violate some.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="broken">The violated invariants.</param>
    [Conditional("DEBUG")]
    public static void BeforeEdit(SmartArtDiagram diagram, ref HashSet<SmartArtInvariant>? broken)
    {
        broken = [.. Check(diagram).Select(static violation => violation.Invariant)];
    }

    /// <summary>Fails in debug builds when an edit broke an invariant that held before it.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="broken">What <see cref="BeforeEdit"/> noted.</param>
    [Conditional("DEBUG")]
    public static void AfterEdit(SmartArtDiagram diagram, HashSet<SmartArtInvariant>? broken)
    {
        SmartArtViolation? violation = Check(diagram).FirstOrDefault(violation => broken?.Contains(violation.Invariant) != true);
        Debug.Assert(violation is null, "The edit broke the invariant " + violation);
    }

    /// <summary>Checks that no two nodes have the same key (I9). <see cref="SmartArtDataModel"/> makes the keys distinct, so only a fault of the library breaks it.</summary>
    /// <param name="nodes">The nodes.</param>
    /// <param name="keyOf">Gets the key of a node.</param>
    /// <param name="found">The list that the violations are added to.</param>
    internal static void CheckKeys(IReadOnlyList<SmartArtNode> nodes, Func<SmartArtNode, SmartArtNodeKey> keyOf, List<SmartArtViolation> found)
    {
        var holders = new Dictionary<SmartArtNodeKey, SmartArtNode>(nodes.Count);
        foreach (SmartArtNode node in nodes)
        {
            SmartArtNodeKey key = keyOf(node);
            if (!holders.TryAdd(key, node))
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.NodeKeys, [holders[key].ModelId, node.ModelId], []));
            }
        }
    }

    private static void CheckDocument(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        string[] documents = [.. data.Points.Where(static point => point.Type == PointType.Document).Select(static point => point.ModelId)];
        if (documents.Length != 1)
        {
            found.Add(new SmartArtViolation(SmartArtInvariant.DocumentPoint, documents, []));
        }
    }

    private static void CheckNodeTree(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        foreach (SmartArtPoint point in data.Points)
        {
            if (!point.IsNode)
            {
                continue;
            }

            string[] parents = [.. data.GetConnectionsTo(point.ModelId).Where(static connection => connection.Type == ConnectionType.ParentOf).Select(static connection => connection.ModelId)];
            bool holds = point.Type == PointType.Document ? parents.Length == 0 : parents.Length == 1 && data.Tree.Find(point.Node) is not null;
            if (!holds)
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.NodeTree, [point.ModelId], parents));
            }
        }

        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.ParentOf && connection.Destination is not { IsNode: true })
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.NodeTree, [connection.DestinationId], [connection.ModelId]));
            }
        }
    }

    private static void CheckSiblingOrder(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        foreach (IGrouping<string, SmartArtConnection> siblings in data.Connections
            .Where(static connection => connection.Type == ConnectionType.ParentOf)
            .GroupBy(static connection => connection.SourceId, StringComparer.OrdinalIgnoreCase))
        {
            SmartArtConnection[] ordered = [.. siblings.OrderBy(static connection => connection.SourceOrder)];
            for (int i = 0; i < ordered.Length; i++)
            {
                if (ordered[i].SourceOrder != i)
                {
                    found.Add(new SmartArtViolation(SmartArtInvariant.SiblingOrder, [siblings.Key], [.. ordered.Select(static connection => connection.ModelId)]));
                    break;
                }
            }
        }
    }

    private static void CheckTransitions(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.ParentOf && !(IsOwn(connection.ParentTransition) && IsOwn(connection.SiblingTransition)))
            {
                string[] points = [.. new[] { connection.ParentTransitionId, connection.SiblingTransitionId }.OfType<string>()];
                found.Add(new SmartArtViolation(SmartArtInvariant.Transitions, points, [connection.ModelId]));
            }

            bool IsOwn(SmartArtPoint? transition)
            {
                return string.Equals(transition?.ConnectionId, connection.ModelId, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static void CheckIds(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        Dictionary<string, int> points = Count(data.Points.Select(static point => point.ModelId));
        Dictionary<string, int> connections = Count(data.Connections.Select(static connection => connection.ModelId));
        foreach (string id in points.Keys.Union(connections.Keys, StringComparer.OrdinalIgnoreCase))
        {
            int ofPoints = points.GetValueOrDefault(id);
            int ofConnections = connections.GetValueOrDefault(id);
            if (ofPoints + ofConnections > 1)
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.UniqueIds, ofPoints > 0 ? [id] : [], ofConnections > 0 ? [id] : []));
            }
        }

        static Dictionary<string, int> Count(IEnumerable<string> ids)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in ids)
            {
                counts[id] = counts.GetValueOrDefault(id) + 1;
            }

            return counts;
        }
    }

    // A model without presentation points has none yet: they are built from the layout definition.
    private static void CheckPresentationTree(SmartArtDataModel data, List<SmartArtViolation> found)
    {
        var children = new Dictionary<SmartArtPoint, List<SmartArtPoint>>(ReferenceEqualityComparer.Instance);
        var parented = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            SmartArtPoint? source = connection.Source;
            SmartArtPoint? destination = connection.Destination;
            if (connection.Type == ConnectionType.PresentationOf && !(IsData(source) && destination?.Type == PointType.Presentation))
            {
                Report(connection);
            }
            else if (connection.Type == ConnectionType.PresentationParentOf)
            {
                if (source?.Type != PointType.Presentation || destination?.Type != PointType.Presentation || !parented.Add(destination))
                {
                    Report(connection);
                    continue;
                }

                if (!children.TryGetValue(source, out List<SmartArtPoint>? own))
                {
                    children.Add(source, own = []);
                }

                own.Add(destination);
            }
        }

        SmartArtPoint? root = data.Tree.Document is { } document
            ? data.Points.FirstOrDefault(point => point.Type == PointType.Presentation
                && !parented.Contains(point)
                && string.Equals(point.PropertySet?.PresentationAssociationId, document.ModelId, StringComparison.OrdinalIgnoreCase))
            : null;
        var reached = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SmartArtPoint>();
        if (root is not null)
        {
            pending.Push(root);
        }

        // Each point has one parent at most, so none is reached twice.
        while (pending.TryPop(out SmartArtPoint? point))
        {
            _ = reached.Add(point);
            foreach (SmartArtPoint child in children.GetValueOrDefault(point) ?? [])
            {
                pending.Push(child);
            }
        }

        foreach (SmartArtPoint point in data.Points)
        {
            if (point.Type == PointType.Presentation && !reached.Contains(point))
            {
                found.Add(new SmartArtViolation(SmartArtInvariant.PresentationTree, [point.ModelId], []));
            }
        }

        static bool IsData(SmartArtPoint? point)
        {
            return point is not null && (point.IsNode || point.IsTransition);
        }

        void Report(SmartArtConnection connection)
        {
            found.Add(new SmartArtViolation(SmartArtInvariant.PresentationTree, [connection.SourceId, connection.DestinationId], [connection.ModelId]));
        }
    }
}
