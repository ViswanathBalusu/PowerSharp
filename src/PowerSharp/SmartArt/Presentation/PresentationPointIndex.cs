// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>
/// The presentation points of a data model by the data point and the layout node that they stand for (<c>presAssocID</c> and <c>presName</c>, FR-SMA-141). A
/// build makes one instance per pair, so the pair names a point; of several with the same pair, the first that is connected counts.
/// </summary>
internal sealed class PresentationPointIndex
{
    private readonly Dictionary<(string Association, string Name), SmartArtPoint> _points = [];

    internal PresentationPointIndex(SmartArtDataModel data)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (SmartArtPoint point in data.Points)
        {
            if (point.Type == PointType.Presentation && point.PropertySet is { PresentationAssociationId: { } association } set)
            {
                (string, string) key = Key(association, set.PresentationName);
                if (!_points.TryGetValue(key, out SmartArtPoint? other) || (!IsConnected(data, other) && IsConnected(data, point)))
                {
                    _points[key] = point;
                }
            }
        }
    }

    /// <summary>Returns the presentation point of an instance.</summary>
    /// <param name="layoutNode">The layout node.</param>
    /// <param name="context">The data point.</param>
    /// <returns>The point, or <see langword="null"/> when the model has none.</returns>
    internal SmartArtPoint? Find(LayoutNode layoutNode, SmartArtPoint context)
    {
        return _points.GetValueOrDefault(Key(context.ModelId, layoutNode.Name));
    }

    private static (string Association, string Name) Key(string association, string? name)
    {
        return (association.ToUpperInvariant(), name ?? string.Empty);
    }

    private static bool IsConnected(SmartArtDataModel data, SmartArtPoint point)
    {
        return data.GetConnectionsTo(point.ModelId).Count + data.GetConnectionsFrom(point.ModelId).Count > 0;
    }
}
