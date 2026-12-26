// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>A lint rule that reads the scene of a slide (spec 24 section 12.3, FR-SCN-523).</summary>
internal abstract class SceneRule(string id, ILayoutMeasurement measurement, params LintThreshold[] thresholds) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(id, LintRuleTarget.Slide, thresholds, requiresLayout: true);

    public void Check(LintContext context)
    {
        if (measurement is LayoutMeasurement own)
        {
            Check(context, own.Scenes);
            return;
        }

        // Another service than ours measures without a scene.
        using var temporary = new LayoutMeasurement(null, FontResolutionRules.GetFonts(context, measurement));
        Check(context, temporary.Scenes);
    }

    protected abstract void Check(LintContext context, SceneLintContext scenes);

    /// <summary>Lists the shapes of the slide that are in its scene, from back to front, those in groups included.</summary>
    protected static List<SceneShape> ShapesOf(LintContext context, SceneLintSlide scene)
    {
        var shapes = new List<SceneShape>();
        foreach (Shape shape in context.Slide.Shapes.Descendants())
        {
            if (ElementRef.TryOf(shape, out ElementRef? reference) && scene.Metrics.Find(reference) is { VisualBounds.IsFinite: true, GeometryBounds.IsFinite: true } metrics)
            {
                shapes.Add(new SceneShape(shape, metrics));
            }
        }

        return shapes;
    }

    /// <summary>Gets the IDs of the shapes that an animation of the slide acts on.</summary>
    protected static HashSet<uint> AnimatedShapesOf(Slide slide)
    {
        if (slide.Timing is not { } timing)
        {
            return [];
        }

        return
        [
            .. timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence)
                .SelectMany(static sequence => sequence.Effects)
                .Select(static effect => effect.Target switch
                {
                    ShapeTarget shape => shape.ShapeId,
                    InkTarget ink => ink.ShapeId,
                    _ => (uint?)null,
                })
                .OfType<uint>(),
        ];
    }
}

/// <summary>A shape of a slide and where it is in the scene.</summary>
internal readonly record struct SceneShape(Shape Shape, ElementMetrics Metrics);
