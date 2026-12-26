// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>The diagrams of the SmartArt benchmarks (T18.29.01).</summary>
public static class SmartArtBenchmarkDeck
{
    /// <summary>Creates a presentation of one slide with one diagram.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="nodes">The number of nodes: a flat list, or in an organization chart a tree in which every node has up to five children.</param>
    /// <returns>The presentation and the frame of the diagram.</returns>
    public static (Presentation Presentation, SmartArtFrame Frame) Create(SmartArtLayout layout, int nodes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(nodes, 1);
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return (presentation, Add(slide, Box(40, 40, 880, 460), layout, nodes));
    }

    /// <summary>Changes and restores the list of nodes, so that nothing that was computed from it is kept.</summary>
    /// <param name="diagram">The diagram.</param>
    public static void Touch(SmartArtDiagram diagram)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        diagram.AddNode("added").Remove();
    }

    internal static SmartArtFrame Add(Slide slide, Rect2D bounds, SmartArtLayout layout, int nodes)
    {
        SmartArtNodeSpec[] content = layout == SmartArtLayout.OrganizationChart ? [Branch(0, nodes)] : [.. Enumerable.Range(0, nodes).Select(static i => new SmartArtNodeSpec(Text(i)))];
        return slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions { Nodes = content });
    }

    internal static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    // The children of node i of a tree in breadth-first order are 5i + 1 to 5i + 5.
    private static SmartArtNodeSpec Branch(int index, int count)
    {
        List<SmartArtNodeSpec> children = [.. Enumerable.Range((5 * index) + 1, 5).Where(child => child < count).Select(child => Branch(child, count))];
        return new SmartArtNodeSpec(Text(index), children);
    }

    private static string Text(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Step number {index + 1}");
    }
}
