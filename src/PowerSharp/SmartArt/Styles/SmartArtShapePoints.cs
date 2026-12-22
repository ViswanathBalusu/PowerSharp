// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>The presentation points of a node and which of them is its primary shape (spec 18 section 6.6, FR-SMA-060).</summary>
internal static class SmartArtShapePoints
{
    /// <summary>Gets the presentation points that <c>presOf</c> leads to from a node, in the order of the presentation tree.</summary>
    internal static List<SmartArtPoint> OfNode(SmartArtDataModel data, SmartArtPoint node)
    {
        List<SmartArtPoint> points = [.. data.GetConnectionsFrom(node.ModelId)
            .Where(static connection => connection.Type == ConnectionType.PresentationOf)
            .Select(static connection => connection.Destination)
            .OfType<SmartArtPoint>()
            .Where(static point => point.Type == PointType.Presentation)
            .Distinct()];
        return InTreeOrder(data, points);
    }

    /// <summary>Gets the presentation points that only belong to a node by <c>presAssocID</c>, such as bullets, accents and picture shapes.</summary>
    internal static List<SmartArtPoint> AssociatedWith(SmartArtDataModel data, SmartArtPoint node)
    {
        return InTreeOrder(data, [.. data.GetPresentationPoints(node.ModelId)]);
    }

    /// <summary>Gets the data point that a presentation point shows, the first of several, or else the one it belongs to.</summary>
    internal static SmartArtPoint? NodeOf(SmartArtDataModel data, SmartArtPoint point)
    {
        SmartArtPoint? shown = data.GetConnectionsTo(point.ModelId)
            .Where(static connection => connection.Type == ConnectionType.PresentationOf && connection.Source is { IsNode: true })
            .MinBy(static connection => connection.DestinationOrder)?.Source;
        return shown ?? (point.PropertySet?.PresentationAssociationId is { } id ? data.FindPoint(id) : null);
    }

    /// <summary>
    /// Gets the primary shape: the first point of <paramref name="shown"/> whose layout node takes the text, else the first with an output shape, else the
    /// first associated point with one.
    /// </summary>
    internal static SmartArtPoint? Primary(SmartArtDiagram diagram, SmartArtPoint node, List<SmartArtPoint> shown)
    {
        if (shown.Count > 1 && diagram.Definitions?.Layout is { } layout)
        {
            HashSet<string> text = SmartArtDiagram.NamesOf(layout.Root, static shape => shape.Algorithm == AlgorithmType.Text);
            if (shown.Find(point => point.PropertySet?.PresentationName is { } name && text.Contains(name)) is { } taking)
            {
                return taking;
            }
        }

        return shown.Find(HasShape) ?? (shown.Count > 0 ? shown[0] : AssociatedWith(diagram.Data, node).Find(HasShape));

        static bool HasShape(SmartArtPoint point)
        {
            return point.PropertySet?.StyleLabel is { Length: > 0 };
        }
    }

    // Depth first along presParOf, siblings by their order; a point outside the tree keeps its place after those in it.
    private static List<SmartArtPoint> InTreeOrder(SmartArtDataModel data, List<SmartArtPoint> points)
    {
        if (points.Count < 2)
        {
            return points;
        }

        var parents = new Dictionary<SmartArtPoint, List<SmartArtConnection>>(ReferenceEqualityComparer.Instance);
        var children = new HashSet<SmartArtPoint>(ReferenceEqualityComparer.Instance);
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (connection.Type == ConnectionType.PresentationParentOf && connection.Source is { } source && connection.Destination is { } destination)
            {
                if (!parents.TryGetValue(source, out List<SmartArtConnection>? list))
                {
                    parents[source] = list = [];
                }

                list.Add(connection);
                _ = children.Add(destination);
            }
        }

        var order = new Dictionary<SmartArtPoint, int>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<SmartArtPoint>(parents.Keys.Where(point => !children.Contains(point)).Reverse());
        while (pending.TryPop(out SmartArtPoint? next))
        {
            if (order.TryAdd(next, order.Count) && parents.TryGetValue(next, out List<SmartArtConnection>? below))
            {
                foreach (SmartArtConnection connection in below.OrderByDescending(static connection => connection.SourceOrder))
                {
                    pending.Push(connection.Destination!);
                }
            }
        }

        return [.. points.OrderBy(point => order.GetValueOrDefault(point, int.MaxValue))];
    }
}
