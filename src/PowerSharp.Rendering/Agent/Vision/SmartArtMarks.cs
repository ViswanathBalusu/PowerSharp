// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.Vision;

/// <summary>Where the nodes of a SmartArt diagram are, so that images for vision models can mark them with refs <c>…/node:&lt;key&gt;</c> (RR-SMA-015).</summary>
internal static class SmartArtMarks
{
    /// <summary>Gets the ref of a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The ref, or <see langword="null"/> for none, or for a node of a damaged file that has no ref.</returns>
    internal static ElementRef? GetRef(SmartArtNode? node)
    {
        return node is not null && ElementRef.TryOf(node.Point, out ElementRef? reference) ? reference : null;
    }

    /// <summary>Reports the nodes that a diagram shows as parts of the page. The bounds of a node are those around all its shapes.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shapes">The shapes of the diagram.</param>
    internal static void Add(PageBuildState page, IReadOnlyList<DrawnShape> shapes)
    {
        foreach (IGrouping<SmartArtNode, DrawnShape> node in shapes.Where(static shape => shape.Node is not null).GroupBy(static shape => shape.Node!))
        {
            RectangleF[] bounds = [.. node.Select(static shape => shape.Element.Bounds.Geometry).Where(static own => own.IsFinite)];
            if (bounds.Length > 0 && GetRef(node.Key) is { } reference)
            {
                page.SubElements.Add(new SubElementMetrics(reference, bounds.Aggregate(VisualBounds.Unite)));
            }
        }
    }

    /// <summary>Gets the refs of all nodes of the diagrams of a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The refs.</returns>
    internal static HashSet<ElementRef> GetNodes(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return [.. slide.Shapes.Descendants().OfType<SmartArtFrame>().SelectMany(static frame => frame.Diagram.Data.Points)
            .Where(static point => point.IsNode).Select(static point => GetRef(point.Node)).OfType<ElementRef>()];
    }
}
