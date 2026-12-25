// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Charts;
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
    /// <param name="maxSummaryLength">The most characters of the text about a chart.</param>
    /// <param name="animations">The moment of the animations that the image shows, or <see langword="null"/>.</param>
    /// <param name="only">The only elements to list, or <see langword="null"/> for all of the scope.</param>
    internal static List<MarkMapEntry> Select(Slide slide, SceneMetrics metrics, MarkScope scope, VisionView view, int maxSummaryLength, SlideAnimationState? animations = null, IReadOnlySet<ElementRef>? only = null)
    {
        ILookup<uint, ElementRef>? effects = animations is null ? null : GetEffects(slide, animations);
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
            if (kind is { } marked && element.VisualBounds.IsFinite && only?.Contains(element.Ref) != false)
            {
                PixelBounds bounds = view.ToPixels(element.VisualBounds);
                if (bounds.Intersects(view.Image))
                {
                    entries.Add(new MarkMapEntry(entries.Count + 1, element.Ref, marked, bounds, null)
                    {
                        Effects = shape is null || effects is null ? [] : [.. effects[shape.Id]],
                        Summary = shape is ChartFrame frame ? ChartMarkProvider.Describe(frame.Chart, maxSummaryLength) : null,
                    });
                }
            }
        }

        return entries;
    }

    // The refs are those that views and operations use, by the place of the effect in its sequence.
    private static ILookup<uint, ElementRef> GetEffects(Slide slide, SlideAnimationState animations)
    {
        var refs = new Dictionary<uint, ElementRef>();
        if (slide.Timing is { } timing && animations.RunningEffects.Count > 0)
        {
            foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence))
            {
                for (int i = 0; i < sequence.Effects.Count; i++)
                {
                    _ = refs.TryAdd(sequence.Effects[i].Node.Timing.Id, AnimationRefSteps.Of(sequence, timing, i));
                }
            }
        }

        return animations.RunningEffects
            .Select(effect => (effect.ShapeId, Ref: refs.GetValueOrDefault(effect.TimeNodeId) ?? effect.Effect))
            .Where(static effect => effect.ShapeId is not null && effect.Ref is not null)
            .ToLookup(static effect => effect.ShapeId!.Value, static effect => effect.Ref!);
    }

    /// <summary>Lists the parts of charts that are in an image, in their order, numbered from 1.</summary>
    /// <param name="parts">The parts.</param>
    /// <param name="view">The image.</param>
    /// <param name="maxSummaryLength">The most characters of the text about a chart.</param>
    internal static List<MarkMapEntry> SelectParts(IEnumerable<ChartPart> parts, VisionView view, int maxSummaryLength)
    {
        var entries = new List<MarkMapEntry>();
        Chart? described = null;
        foreach (ChartPart part in parts)
        {
            PixelBounds bounds = view.ToPixels(part.Bounds);
            if (part.Bounds.IsFinite && bounds.Intersects(view.Image))
            {
                string? summary = ReferenceEquals(described, part.Chart) ? null : ChartMarkProvider.Describe(part.Chart, maxSummaryLength);
                described = part.Chart;
                entries.Add(new MarkMapEntry(entries.Count + 1, part.Ref, ShapeKind.Chart, bounds, null) { Summary = summary });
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
            MarkScope.SmartArtNodes or MarkScope.ChartElements => false,
            _ => true,
        };
    }
}
