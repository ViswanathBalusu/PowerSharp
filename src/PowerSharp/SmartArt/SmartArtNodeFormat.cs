// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// The formatting of one node, which the file keeps on the presentation points of the node (spec 18 section 3.4, FR-SMA-060 to FR-SMA-065). A node that the
/// presentation points do not show yet gets them built when it is asked for its shapes, if its diagram has a readable layout definition and is in a presentation.
/// </summary>
public sealed class SmartArtNodeFormat
{
    private readonly SmartArtNode _node;

    internal SmartArtNodeFormat(SmartArtNode node)
    {
        _node = node;
    }

    /// <summary>Gets the main shape of the node (spec 18 section 6.6).</summary>
    /// <exception cref="InvalidOperationException">The layout shows no shape for the node, or the node was removed from its diagram.</exception>
    public SmartArtShapeFormat Primary => FindPrimary()
        ?? throw new InvalidOperationException("The node " + _node.ModelId + " has no shape: the layout shows none for it.");

    /// <summary>Gets one shape per presentation point that <c>presOf</c> leads to from the node, in the order of the presentation tree.</summary>
    public IReadOnlyList<SmartArtShapeFormat> Shapes => [.. Points().Select(static point => new SmartArtShapeFormat(point))];

    /// <summary>Gets a value indicating whether the node, or one of its shapes, declares formatting or placement of its own.</summary>
    public bool HasOverrides => SmartArtShapeFormat.HasShapeOverrides(_node.Point)
        || All().Exists(static point => new SmartArtShapeFormat(point).HasOverrides);

    /// <summary>Returns the shape of a layout node, bullets, accents and picture shapes included (<c>prSet@presName</c>).</summary>
    /// <param name="presentationName">The name of the layout node.</param>
    /// <returns>The first shape with the name, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentationName"/> is <see langword="null"/>.</exception>
    public SmartArtShapeFormat? GetShape(string presentationName)
    {
        ArgumentNullException.ThrowIfNull(presentationName);
        SmartArtPoint? found = All().Find(point => string.Equals(point.PropertySet?.PresentationName, presentationName, StringComparison.Ordinal));
        return found is null ? null : new SmartArtShapeFormat(found);
    }

    /// <summary>Removes every override of the node: the formatting and the <c>cust*</c> attributes of its presentation points and of the node itself (FR-SMA-065).</summary>
    public void Reset()
    {
        if (!HasOverrides)
        {
            return;
        }

        SmartArtDiagram diagram = _node.Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        foreach (SmartArtPoint point in All())
        {
            SmartArtShapeFormat.Clear(point);
        }

        SmartArtShapeFormat.Clear(_node.Point);
        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
    }

    internal SmartArtShapeFormat? FindPrimary()
    {
        List<SmartArtPoint> shown = Points();
        return SmartArtShapePoints.Primary(_node.Diagram, _node.Point, shown) is { } point ? new SmartArtShapeFormat(point) : null;
    }

    private List<SmartArtPoint> Points()
    {
        SmartArtDiagram diagram = _node.Diagram;
        List<SmartArtPoint> points = SmartArtShapePoints.OfNode(diagram.Data, _node.Point);
        if (points.Count == 0 && diagram.Presentation is not null && diagram.RebuildPresentation())
        {
            points = SmartArtShapePoints.OfNode(diagram.Data, _node.Point);
        }

        return points;
    }

    // The points that presOf leads to and those that belong to the node without showing it.
    private List<SmartArtPoint> All()
    {
        List<SmartArtPoint> points = Points();
        points.AddRange(SmartArtShapePoints.AssociatedWith(_node.Diagram.Data, _node.Point).Where(point => !points.Contains(point)));
        return points;
    }
}
