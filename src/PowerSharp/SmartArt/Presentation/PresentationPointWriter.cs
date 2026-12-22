// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// Writes a build into the data model: its presentation points with their <c>presOf</c> and <c>presParOf</c> connections (FR-SMA-140, FR-SMA-141).
/// </summary>
/// <remarks>
/// A presentation point that the model has for the same data point and layout node stays with its ID, overrides and layout variables; the others go. A
/// connection stays when both of its ends do. What does not change is not touched, so writing the same build again is no change.
/// </remarks>
internal static class PresentationPointWriter
{
    /// <summary>Writes a build. The caller makes it one change.</summary>
    /// <param name="data">The data model that was built from, unchanged since.</param>
    /// <param name="instances">The instances, a parent before its children and siblings in order.</param>
    /// <param name="layoutId">The unique ID of the layout definition (<c>presId</c>).</param>
    /// <param name="ids">The identifier service of the presentation.</param>
    internal static void Write(SmartArtDataModel data, IReadOnlyList<PresentationInstance> instances, string layoutId, DeterministicIds ids)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(instances);
        string kind = ModelIdAllocator.Kind(data);
        var used = new HashSet<string>(data.Points.Select(static point => point.ModelId).Concat(data.Connections.Select(static connection => connection.ModelId)), StringComparer.OrdinalIgnoreCase);
        var points = new Dictionary<PresentationInstance, SmartArtPoint>(instances.Count, ReferenceEqualityComparer.Instance);
        foreach (PresentationInstance instance in instances)
        {
            SmartArtPoint point = instance.Existing ?? Create(instance, ModelIdAllocator.Allocate(ids, kind, used));
            PointPropertySet set = point.PropertySet!;
            set.StyleLabel = instance.StyleLabel;
            set.StyleIndex = instance.StyleLabel is null ? null : instance.StyleIndex;
            set.StyleCount = instance.StyleCount;
            if (set.LayoutVariables is null && instance.Variables is { } variables && VariableResolver.ToPoint(variables) is { Variables.Count: > 0 } declared)
            {
                set.LayoutVariables = declared;
            }

            points.Add(instance, point);
        }

        var known = new Dictionary<(ConnectionType, string, string), SmartArtConnection>();
        foreach (SmartArtConnection connection in data.Connections)
        {
            if (IsPresentation(connection))
            {
                _ = known.TryAdd(Key(connection.Type, connection.SourceId, connection.DestinationId), connection);
            }
        }

        var connections = new List<SmartArtConnection>();
        var shown = new Dictionary<SmartArtPoint, uint>(ReferenceEqualityComparer.Instance);
        foreach (PresentationInstance instance in instances)
        {
            SmartArtPoint point = points[instance];
            foreach (SmartArtPoint source in instance.Superseded)
            {
                _ = NextOrder(source);
            }

            for (int i = 0; i < instance.PresentationOf.Count; i++)
            {
                SmartArtPoint source = instance.PresentationOf[i];
                Connect(ConnectionType.PresentationOf, source, point, NextOrder(source), (uint)(instance.Superseded.Count + i));
            }
        }

        var places = new Dictionary<PresentationInstance, uint>(ReferenceEqualityComparer.Instance);
        foreach (PresentationInstance instance in instances)
        {
            if (instance.Parent is { } parent)
            {
                uint place = places.GetValueOrDefault(parent);
                places[parent] = place + 1;
                Connect(ConnectionType.PresentationParentOf, points[parent], points[instance], place, 0);
            }
        }

        SmartArtPoint[] wanted = [.. instances.Select(instance => points[instance])];
        if (!data.Points.Where(IsPresentation).SequenceEqual(wanted, ReferenceEqualityComparer.Instance))
        {
            Replace(data.PointList.Items, wanted, IsPresentation);
        }

        // PowerPoint writes the connections in an order that changes from one save to the next, so their order is no difference.
        if (!new HashSet<object>(data.Connections.Where(IsPresentation), ReferenceEqualityComparer.Instance).SetEquals(connections))
        {
            Replace(data.ConnectionList.Items, connections, IsPresentation);
        }

        uint NextOrder(SmartArtPoint source)
        {
            uint order = shown.GetValueOrDefault(source);
            shown[source] = order + 1;
            return order;
        }

        void Connect(ConnectionType type, SmartArtPoint source, SmartArtPoint destination, uint sourceOrder, uint destinationOrder)
        {
            if (known.TryGetValue(Key(type, source.ModelId, destination.ModelId), out SmartArtConnection? connection))
            {
                connection.SourceOrder = sourceOrder;
                connection.DestinationOrder = destinationOrder;
            }
            else
            {
                connection = new SmartArtConnection(ModelIdAllocator.Allocate(ids, kind, used), type, source.ModelId, destination.ModelId, sourceOrder, destinationOrder);
            }

            connection.PresentationId = layoutId;
            connections.Add(connection);
        }
    }

    private static SmartArtPoint Create(PresentationInstance instance, string modelId)
    {
        return new SmartArtPoint(modelId, PointType.Presentation)
        {
            PropertySet = new PointPropertySet { PresentationAssociationId = instance.Context.ModelId, PresentationName = instance.LayoutNode.Name },
            ShapeProperties = new SmartArtShapeProperties(),
        };
    }

    private static bool IsPresentation(SmartArtPoint point)
    {
        return point.Type == PointType.Presentation;
    }

    private static bool IsPresentation(SmartArtConnection connection)
    {
        return connection.Type is ConnectionType.PresentationOf or ConnectionType.PresentationParentOf;
    }

    private static (ConnectionType Type, string Source, string Destination) Key(ConnectionType type, string source, string destination)
    {
        return (type, source.ToUpperInvariant(), destination.ToUpperInvariant());
    }

    // The items of a kind stand after the others, in the order of the build.
    private static void Replace<T>(ModelCollection<T> list, IReadOnlyList<T> wanted, Func<T, bool> isOfKind)
        where T : ModelNode
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (isOfKind(list[i]))
            {
                _ = list.DetachAt(i);
            }
        }

        foreach (T item in wanted)
        {
            list.AttachLast(item);
        }
    }
}
