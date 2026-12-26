// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL2401: an element that opaque elements above it hide, together, by 90 percent or more (spec 24 section 12.3). Animated shapes neither hide others nor are reported, because pictures that
/// replace each other in a show lie on one place.
/// </summary>
internal sealed class OccludedElementRule(ILayoutMeasurement measurement) : SceneRule(
    "PSL2401", measurement, new LintThreshold(Covered, 90, 1, 100, "The share of an element, in percent, that has to be hidden."))
{
    private const string Covered = "minCoveredPercent";

    // What flattening the outlines can take away.
    private const double Tolerance = 1e-3;

    protected override void Check(LintContext context, SceneLintContext scenes)
    {
        SceneLintSlide scene = scenes.GetSlide(context.Slide, context.CancellationToken);
        if (scene.Opaque.Count == 0)
        {
            return;
        }

        double least = (context.GetThreshold(Covered) / 100) - Tolerance;
        HashSet<uint> animated = AnimatedShapesOf(context.Slide);
        IReadOnlySet<string> drawn = scenes.GetDrawn(context.Slide, context.CancellationToken);
        List<SceneShape> shapes = [.. ShapesOf(context, scene).Where(shape => drawn.Contains(shape.Metrics.Ref.ToString()) && !IsAnimated(shape.Shape, animated))];
        List<SceneShape> opaque = [.. shapes.Where(static shape => shape.Metrics.IsOpaque)];
        var reported = new HashSet<Shape>();
        foreach (SceneShape shape in shapes)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            // The shapes of a hidden group are hidden with it.
            if (shape.Shape.ParentGroup is { } group && reported.Contains(group))
            {
                _ = reported.Add(shape.Shape);
                continue;
            }

            List<SceneShape> above = [.. opaque.Where(other => other.Metrics.ZIndex > shape.Metrics.ZIndex && !IsIn(other.Shape, shape.Shape))];
            (double share, IReadOnlyList<ElementMetrics> covers) = Occlusion.GetHidden(shape.Metrics, [.. above.Select(static other => other.Metrics)], least);
            if (share < least)
            {
                continue;
            }

            _ = reported.Add(shape.Shape);
            context.Report(
                shape.Metrics.Ref,
                "{percent} percent of it is behind {covers}.",
                [new LintValue("percent", Math.Min(100, Math.Round(share * 100))), new LintValue("covers", string.Join(", ", covers.Select(static cover => cover.Ref.ToString())))],
                Fix(shape, [.. above.Where(other => covers.Contains(other.Metrics))], shapes, least));
        }
    }

    // Brings the shape to the front of its group, and its group to the front when something beside the group hides it too.
    private static List<DeckOperation> Fix(SceneShape shape, List<SceneShape> covers, List<SceneShape> shapes, double least)
    {
        var operations = new List<DeckOperation>();
        for (Shape? moved = shape.Shape; moved is not null; moved = moved.ParentGroup)
        {
            if (!covers.Exists(cover => IsBeside(cover.Shape, moved)))
            {
                continue;
            }

            // Two shapes of one place cannot both be seen, so the other order is no better.
            ElementMetrics[] hiding = [.. shapes.Where(other => other.Metrics.IsOpaque && IsIn(other.Shape, moved)).Select(static other => other.Metrics)];
            if (hiding.Length > 0 && shapes.Exists(other => other.Metrics.ZIndex > shape.Metrics.ZIndex && !IsIn(other.Shape, moved) && Occlusion.GetHidden(other.Metrics, hiding, least).Share >= least))
            {
                return [];
            }

            operations.Add(new SetZOrderOperation { Targets = [ElementRef.Of(moved).ToString()], Action = ZOrderAction.BringToFront });
        }

        return operations;
    }

    private static bool IsAnimated(Shape shape, HashSet<uint> animated)
    {
        for (Shape? part = shape; part is not null && animated.Count > 0; part = part.ParentGroup)
        {
            if (animated.Contains(part.Id))
            {
                return true;
            }
        }

        return false;
    }

    // Whether a shape is another one or in it.
    private static bool IsIn(Shape part, Shape shape)
    {
        for (Shape? around = part; around is not null; around = around.ParentGroup)
        {
            if (ReferenceEquals(around, shape))
            {
                return true;
            }
        }

        return false;
    }

    // Whether a shape is, or is in, another shape of the same parent.
    private static bool IsBeside(Shape shape, Shape other)
    {
        for (Shape? around = shape; around is not null; around = around.ParentGroup)
        {
            if (!ReferenceEquals(around, other) && ReferenceEquals(around.ParentGroup, other.ParentGroup))
            {
                return true;
            }
        }

        return false;
    }
}
