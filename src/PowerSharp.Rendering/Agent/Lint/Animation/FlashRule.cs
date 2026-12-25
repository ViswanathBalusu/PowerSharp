// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL2006 (spec 20 section 12.4, FR-ANI-951, WCAG 2.2 section 2.3.1): a large target flashes more than three times within a second. The
/// flashes are counted on the states that the timeline engine evaluates, not on the names of the presets.
/// </summary>
/// <remarks>
/// The brightness of a shape is taken as its animated color, or dark when nothing colors it, mixed with a white background by its opacity.
/// A flash is a pair of opposite changes of at least 10 percent. Each click step is sampled 60 times a second, up to <see cref="MaxSeconds"/>.
/// </remarks>
internal sealed class FlashRule : ILintRule
{
    private const int SamplesPerSecond = 60;
    private const double MaxSeconds = 10;

    public LintRuleDescriptor Descriptor { get; } = new("PSL2006", LintRuleTarget.Slide,
    [
        new LintThreshold("maxFlashes", 3, 0, 30, "The most flashes within one second that are not reported."),
        new LintThreshold("minAreaPercent", 25, 0, 100, "The share of the slide, in percent, above which a target is looked at."),
    ]);

    public void Check(LintContext context)
    {
        Slide slide = context.Slide;
        if (slide.Timing is null)
        {
            return;
        }

        SlideSize size = context.Presentation.SlideSize;
        double slideArea = (double)size.Width.Emu * size.Height.Emu;
        var large = new HashSet<uint>();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            Rect2D bounds = shape.GetSlideBounds();
            if (100.0 * bounds.Width.Emu * bounds.Height.Emu / slideArea > context.GetThreshold("minAreaPercent"))
            {
                _ = large.Add(shape.Id);
            }
        }

        if (large.Count == 0)
        {
            return;
        }

        var timeline = SlideTimeline.Compile(slide);
        int limit = (int)context.GetThreshold("maxFlashes");
        var flashing = new SortedSet<uint>();
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            double seconds = Math.Min(timeline.GetStepDuration(step).Time?.TotalSeconds ?? MaxSeconds, MaxSeconds);
            var last = new Dictionary<uint, (double Extreme, int Direction, Queue<int> Changes)>();
            for (int sample = 0; sample <= (int)Math.Ceiling(seconds * SamplesPerSecond); sample++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                SlideAnimationState state = timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromSeconds((double)sample / SamplesPerSecond)));
                foreach (uint id in large)
                {
                    double now = Brightness(state.Shapes.GetValueOrDefault(id));
                    if (!last.TryGetValue(id, out (double Extreme, int Direction, Queue<int> Changes) seen))
                    {
                        last[id] = (now, 0, new Queue<int>());
                        continue;
                    }

                    int direction = Math.Sign(now - seen.Extreme);
                    if (Math.Abs(now - seen.Extreme) >= 0.1 && direction != seen.Direction)
                    {
                        seen.Changes.Enqueue(sample);
                        last[id] = (now, direction, seen.Changes);
                    }
                    else if (direction == seen.Direction)
                    {
                        last[id] = (now, direction, seen.Changes);
                    }

                    while (seen.Changes.Count > 0 && sample - seen.Changes.Peek() > SamplesPerSecond)
                    {
                        _ = seen.Changes.Dequeue();
                    }

                    if (seen.Changes.Count / 2 > limit)
                    {
                        _ = flashing.Add(id);
                    }
                }
            }
        }

        foreach (uint id in flashing)
        {
            Shape shape = slide.Shapes.FindById(id)!;

            // Every effect of the shape, from the last one, so that the refs of the others stay true while the operations apply in order.
            SlideTiming timing = slide.Timing;
            var operations = new List<DeckOperation>();
            foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence))
            {
                IReadOnlyList<AnimationEffect> effects = sequence.Effects;
                for (int i = effects.Count - 1; i >= 0; i--)
                {
                    if (effects[i].Target is ShapeTarget { ShapeId: var target } && target == id)
                    {
                        operations.Add(new RemoveAnimationOperation { Target = AnimationRefSteps.Of(sequence, timing, i).ToString() });
                    }
                }
            }

            context.Report(ElementRef.Of(shape), "The shape flashes more than {maxFlashes} times within a second.", null, operations);
        }
    }

    private static double Brightness(TargetAnimationState? state)
    {
        if (state is null)
        {
            return 0;
        }

        double opacity = state.IsVisible ? Math.Clamp(state.Opacity, 0, 1) : 0;
        Rgba32? color = state.Colors?.Fill ?? state.Colors?.Text;
        double own = color is { } rgb ? (0.2126 * Linear(rgb.R)) + (0.7152 * Linear(rgb.G)) + (0.0722 * Linear(rgb.B)) : 0;
        return (opacity * own) + (1 - opacity);
    }

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : DeterministicMath.Pow((value + 0.055) / 1.055, 2.4);
    }
}
