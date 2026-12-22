// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Vision;

/// <summary>Chooses the elements that a mark map lists (FR-AIX-172).</summary>
internal static class MarkSelector
{
    /// <summary>Lists the elements of a scope that are in an image, back to front, numbered from 1.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="metrics">Where its elements are.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="view">The image.</param>
    internal static List<MarkMapEntry> Select(Slide slide, SceneMetrics metrics, MarkScope scope, VisionView view)
    {
        var shapes = new Dictionary<ElementRef, Shape>();
        foreach (Shape shape in scope == MarkScope.TopLevelShapes ? slide.Shapes.Shapes : slide.Shapes.Descendants())
        {
            if (IsInScope(shape, scope) && ElementRef.TryOf(shape, out ElementRef? reference))
            {
                _ = shapes.TryAdd(reference, shape);
            }
        }

        HashSet<ElementRef> nodes = scope == MarkScope.SmartArtNodes ? SmartArtMarks.GetNodes(slide) : [];
        var entries = new List<MarkMapEntry>(shapes.Count);
        foreach (ElementMetrics element in metrics.Elements)
        {
            ShapeKind? kind = shapes.TryGetValue(element.Ref, out Shape? shape) ? shape.Kind : nodes.Contains(element.Ref) ? ShapeKind.SmartArt : null;
            if (kind is { } marked && element.VisualBounds.IsFinite)
            {
                PixelBounds bounds = view.ToPixels(element.VisualBounds);
                if (bounds.Intersects(view.Image))
                {
                    entries.Add(new MarkMapEntry(entries.Count + 1, element.Ref, marked, bounds, null));
                }
            }
        }

        return entries;
    }

    private static bool IsInScope(Shape shape, MarkScope scope)
    {
        return scope switch
        {
            MarkScope.TextShapes => shape is ITextBodyOwner { TextBody: { } body } && PlaceholderFilter.HasContent(body),
            MarkScope.PicturesAndFrames => shape.Kind is ShapeKind.Picture or ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed
                or ShapeKind.Table or ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.LegacyDiagram or ShapeKind.OleObject
                or ShapeKind.SlideZoom or ShapeKind.SectionZoom or ShapeKind.SummaryZoom or ShapeKind.Model3D or ShapeKind.UnknownGraphicFrame,
            MarkScope.SmartArtNodes => false,
            _ => true,
        };
    }
}
