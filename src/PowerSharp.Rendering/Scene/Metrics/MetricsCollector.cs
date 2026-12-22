// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Collects the metrics of the elements while they are drawn (FR-SCN-450). Content that pages share keeps them with its commands, so that a cache
/// changes nothing (FR-SCN-454).
/// </summary>
internal sealed class MetricsCollector
{
    private readonly List<ElementMetrics> _elements = [];

    /// <summary>Gets the elements that were drawn; their indexes are given at the end.</summary>
    internal IReadOnlyList<ElementMetrics> Elements => _elements;

    /// <summary>Adds an element that was drawn and the parts of it that were reported since a place in <see cref="PageBuildState.SubElements"/>.</summary>
    internal void Add(ElementContext element, int firstPart)
    {
        AddElement(element);
        List<SubElementMetrics> parts = element.Page.SubElements;
        for (int i = firstPart; i < parts.Count; i++)
        {
            _elements.Add(new ElementMetrics(parts[i].Ref, ElementKind.Part, 0, parts[i].GeometryBounds, parts[i].GeometryBounds, null));
        }
    }

    /// <summary>Adds a group, before its children are drawn.</summary>
    internal void AddElement(ElementContext element)
    {
        // Content of a damaged file can be without a ref.
        if (ElementRef.TryOf(element.Shape, out ElementRef? reference))
        {
            VisualBounds bounds = element.Bounds;
            _elements.Add(new ElementMetrics(reference, GetKind(element.Shape.Kind), 0, bounds.Geometry, bounds.Visual, bounds.Outline));
        }
    }

    /// <summary>Adds the elements of shared content.</summary>
    internal void AddRange(IReadOnlyList<ElementMetrics> elements)
    {
        _elements.AddRange(elements);
    }

    private static ElementKind GetKind(ShapeKind kind)
    {
        return kind switch
        {
            ShapeKind.AutoShape => ElementKind.Shape,
            ShapeKind.TextBox => ElementKind.TextBox,
            ShapeKind.Connector => ElementKind.Connector,
            ShapeKind.Picture => ElementKind.Picture,
            ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed => ElementKind.Media,
            ShapeKind.Group => ElementKind.Group,
            ShapeKind.Table => ElementKind.Table,
            ShapeKind.Chart => ElementKind.Chart,
            ShapeKind.SmartArt => ElementKind.SmartArt,
            ShapeKind.OleObject => ElementKind.OleObject,
            ShapeKind.SlideZoom or ShapeKind.SectionZoom or ShapeKind.SummaryZoom => ElementKind.Zoom,
            ShapeKind.Model3D => ElementKind.Model3D,
            ShapeKind.Ink or ShapeKind.InkActions => ElementKind.Ink,
            _ => ElementKind.Unknown,
        };
    }
}
