// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
    private readonly SceneWorkCounters _work;
    private readonly List<ElementMetrics> _elements = [];

    internal MetricsCollector(SceneWorkCounters work)
    {
        _work = work;
    }

    /// <summary>Gets the elements that were drawn; their indexes are given at the end.</summary>
    internal IReadOnlyList<ElementMetrics> Elements => _elements;

    /// <summary>
    /// Adds an element that was drawn, and the parts and texts of it that were reported since places in <see cref="PageBuildState.SubElements"/> and
    /// <see cref="PageBuildState.Texts"/>.
    /// </summary>
    internal void Add(ElementContext element, int firstPart, int firstText)
    {
        List<SceneText> drawn = element.Page.Texts;
        Dictionary<string, TextMetrics>? texts = drawn.Count > firstText ? new Dictionary<string, TextMetrics>(StringComparer.Ordinal) : null;
        for (int i = firstText; i < drawn.Count; i++)
        {
            // The first text of an element or part counts; a chart has many of one ref.
            if (!texts!.ContainsKey(drawn[i].Ref))
            {
                texts.Add(drawn[i].Ref, TextMetricsBuilder.Create(drawn[i]));
            }
        }

        AddElement(element, texts?.GetValueOrDefault(element.Ref));
        List<SubElementMetrics> parts = element.Page.SubElements;
        for (int i = firstPart; i < parts.Count; i++)
        {
            Insert(new ElementMetrics(parts[i].Ref, ElementKind.Part, 0, parts[i].GeometryBounds, parts[i].GeometryBounds, null, false, 0, texts?.GetValueOrDefault(parts[i].Ref.ToString())));
        }
    }

    /// <summary>Adds a group, before its children are drawn.</summary>
    internal void AddGroup(ElementContext element)
    {
        AddElement(element, null);
    }

    private void AddElement(ElementContext element, TextMetrics? text)
    {
        // Content of a damaged file can be without a ref.
        if (ElementRef.TryOf(element.Shape, out ElementRef? reference))
        {
            VisualBounds bounds = element.Page.Animation is { } animation ? animation.Move(element.Bounds) : element.Bounds;
            Insert(new ElementMetrics(reference, GetKind(element.Shape.Kind), 0, bounds.Geometry, bounds.Visual, bounds.Outline, OpacityCheck.IsOpaque(element), 0, text));
        }
    }

    /// <summary>Adds the elements of shared content.</summary>
    internal void AddRange(IReadOnlyList<ElementMetrics> elements)
    {
        _work.CountMetrics(elements.Count);
        _elements.AddRange(elements);
    }

    private void Insert(ElementMetrics element)
    {
        _work.CountMetrics(1);
        _elements.Add(element);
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
