// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// Links the shapes of the cached drawing to the nodes of the diagram (FR-SMA-029): the model ID of a shape names its presentation point, and <c>presOf</c> leads from the node to
/// that point. The links are found when they are asked for, so they follow the edits of the data model while the drawing is stale.
/// </summary>
internal static class DrawingLinker
{
    /// <summary>Finds the presentation point that a shape shows.</summary>
    /// <param name="data">The data model.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The point, or <see langword="null"/> for a shape that belongs to no point.</returns>
    public static SmartArtPoint? FindPresentationPoint(SmartArtDataModel data, SmartArtDrawingShape shape)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(shape);
        return data.FindPoint(shape.ModelId) is { Type: PointType.Presentation } point ? point : null;
    }

    /// <summary>Finds the node that a shape shows. Of several nodes in one shape it is the first.</summary>
    /// <param name="data">The data model.</param>
    /// <param name="shape">The shape.</param>
    /// <returns>The node, or <see langword="null"/> for a decoration and for a shape of a transition.</returns>
    public static SmartArtNode? FindNode(SmartArtDataModel data, SmartArtDrawingShape shape)
    {
        return FindPresentationPoint(data, shape) is not { } point ? null : FindNode(data, point.ModelId);
    }

    /// <summary>Finds the node that a presentation point shows. Of several nodes in one shape it is the first.</summary>
    /// <param name="data">The data model.</param>
    /// <param name="pointId">The model ID of the presentation point.</param>
    /// <returns>The node, or <see langword="null"/> when the point shows none.</returns>
    public static SmartArtNode? FindNode(SmartArtDataModel data, string pointId)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.GetConnectionsTo(pointId)
            .Where(static connection => connection.Type == ConnectionType.PresentationOf && connection.Source is { IsNode: true })
            .MinBy(static connection => connection.DestinationOrder)?.Source?.Node;
    }

    /// <summary>Finds the shapes that show a data point.</summary>
    /// <param name="data">The data model.</param>
    /// <param name="drawing">The drawing.</param>
    /// <param name="point">The data point.</param>
    /// <returns>The shapes in z-order.</returns>
    public static IReadOnlyList<SmartArtDrawingShape> FindShapes(SmartArtDataModel data, SmartArtDrawing drawing, SmartArtPoint point)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(point);
        return drawing.FindShapes(data.GetConnectionsFrom(point.ModelId)
            .Where(static connection => connection.Type == ConnectionType.PresentationOf && connection.Destination is { Type: PointType.Presentation })
            .Select(static connection => connection.DestinationId));
    }
}
