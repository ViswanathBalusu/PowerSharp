// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>The passes of an effect over the parts of a text.</summary>
internal sealed class IterationPlan
{
    private readonly double _fraction;
    private readonly double _interval;
    private readonly bool _isBackwards;

    /// <summary>Initializes a plan.</summary>
    /// <param name="iteration">How the effect goes through the text.</param>
    /// <param name="ranges">The parts, as ranges of the text body.</param>
    public IterationPlan(TextIteration iteration, IReadOnlyList<(int Start, int Length)> ranges)
    {
        Ranges = ranges;
        _isBackwards = iteration.Backwards;
        _fraction = (iteration.IntervalFraction?.Units ?? 0) / (double)Primitives.Ratio.UnitsPerWhole;
        _interval = iteration.IntervalTime is { } time ? time.Milliseconds ?? double.PositiveInfinity : 0;
    }

    /// <summary>Gets the parts in the order of the text.</summary>
    public IReadOnlyList<(int Start, int Length)> Ranges { get; }

    /// <summary>Gets or sets the slots of each part.</summary>
    public TargetSlots[] Parts { get; set; } = [];

    /// <summary>Gets when a part starts.</summary>
    /// <param name="part">The part, in the order of the text.</param>
    /// <param name="single">The duration of the effect on one part.</param>
    /// <returns>The time since the start of the effect.</returns>
    public double BeginOf(int part, double single)
    {
        int order = _isBackwards ? Ranges.Count - 1 - part : part;
        return order == 0 ? 0 : order * IntervalOf(single);
    }

    /// <summary>Gets how much longer the effect takes than on one part.</summary>
    /// <param name="single">The duration of the effect on one part.</param>
    /// <returns>The time.</returns>
    public double Extent(double single)
    {
        return Ranges.Count <= 1 ? 0 : (Ranges.Count - 1) * IntervalOf(single);
    }

    private double IntervalOf(double single)
    {
        return _fraction == 0 ? _interval : _fraction * single;
    }
}

/// <summary>Finds the parts of a text that an effect goes through (FR-ANI-411, FR-ANI-460, FR-ANI-461).</summary>
internal static class IterationExpander
{
    /// <summary>The most parts of all effects of a slide together (FR-ANI-802).</summary>
    public const int MaxInstances = 100_000;

    /// <summary>Makes the plan of an effect.</summary>
    /// <param name="effect">The node that iterates.</param>
    /// <param name="page">The page.</param>
    /// <param name="instances">The number of parts of the effects before; the parts of this one are added.</param>
    /// <param name="isTooMuch">Whether the effect runs as a whole because there are too many parts.</param>
    /// <returns>The plan, or <see langword="null"/> when the effect runs as a whole.</returns>
    public static IterationPlan? Expand(TimeNode effect, SlideBase page, ref int instances, out bool isTooMuch)
    {
        isTooMuch = false;
        if (effect.Timing.Iterate is not { } iterate
            || BehaviorTargets.Resolve(effect) is not ShapeTarget { Sub: null or ParagraphRangeSubTarget } target
            || (iterate.Unit == IterationUnit.Element && target.Sub is null)
            || page.Shapes.FindById(target.ShapeId) is not ITextBodyOwner { TextBody: { } body })
        {
            return null;
        }

        (long first, long last) = target.Sub is ParagraphRangeSubTarget range ? (range.Start, Math.Min(range.End, body.Paragraphs.Count - 1L)) : (0, body.Paragraphs.Count - 1L);
        List<(int Start, int Length)> parts = [];
        for (long i = first; i <= last; i++)
        {
            string text = AgentText.GetText(body.Paragraphs[(int)i]);
            int start = AgentText.GetParagraphStart(body, (int)i);
            if (iterate.Unit == IterationUnit.Element)
            {
                parts.Add((start, text.Length));
            }
            else
            {
                TextUnits.AddTo(parts, text, start, iterate.Unit);
            }

            if (instances + parts.Count > MaxInstances)
            {
                isTooMuch = true;
                return null;
            }
        }

        if (parts.Count == 0)
        {
            return null;
        }

        instances += parts.Count;
        return new IterationPlan(iterate, parts);
    }
}
