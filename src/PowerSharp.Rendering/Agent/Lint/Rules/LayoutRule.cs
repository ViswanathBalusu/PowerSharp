// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>A lint rule that reads the measured layout of the slide.</summary>
internal abstract class LayoutRule(string id, ILayoutMeasurement measurement, params LintThreshold[] thresholds) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(id, LintRuleTarget.Slide, thresholds, requiresLayout: true);

    public void Check(LintContext context)
    {
        Check(context, measurement.MeasureSlide(context.Slide, context.CancellationToken));
    }

    /// <summary>Lists the shapes of the slide by ref, those in groups included.</summary>
    protected static Dictionary<ElementRef, Shape> ShapesOf(LintContext context)
    {
        var shapes = new Dictionary<ElementRef, Shape>();
        foreach (Shape shape in context.Slide.Shapes.Descendants())
        {
            if (ElementRef.TryOf(shape, out ElementRef? reference))
            {
                shapes.TryAdd(reference, shape);
            }
        }

        return shapes;
    }

    /// <summary>Lists the measured shapes that lie directly on the slide, from back to front.</summary>
    protected static IEnumerable<(Shape Shape, ElementMeasurement Element)> TopLevel(LintContext context, SlideMeasurement slide)
    {
        foreach (Shape shape in context.Slide.Shapes.Shapes)
        {
            if (ElementRef.TryOf(shape, out ElementRef? reference) && slide.TryFind(reference, out ElementMeasurement? element))
            {
                yield return (shape, element);
            }
        }
    }

    // The texts of a chart are measured as texts of its frame, and the rules of spec 17 section 12.4 check them.
    protected static HashSet<ElementRef> ChartsOf(LintContext context)
    {
        return [.. context.Slide.Shapes.Descendants().OfType<ChartFrame>().Select(static frame => ElementRef.TryOf(frame, out ElementRef? reference) ? reference : null).OfType<ElementRef>()];
    }

    protected static double Round(double value)
    {
        return Math.Round(value, 1, MidpointRounding.ToEven);
    }

    protected static bool HasText(ElementMeasurement element)
    {
        return element.Text is { Runs.Count: > 0 };
    }

    protected abstract void Check(LintContext context, SlideMeasurement slide);
}
