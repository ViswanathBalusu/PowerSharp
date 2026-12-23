// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>Where a behavior is.</summary>
/// <param name="Progress">How far it is, 0 to 1.</param>
/// <param name="Iteration">The number of passes before this one.</param>
/// <param name="Random">Its random numbers.</param>
internal readonly record struct BehaviorMoment(double Progress, int Iteration, SeededRandom Random);

/// <summary>What a behavior does to the values of a target. A program is not changed after it was made.</summary>
internal abstract class BehaviorProgram
{
    /// <summary>Gets whether the value is the same for the whole duration.</summary>
    public virtual bool IsConstant => false;

    /// <summary>Gets whether the program makes the target visible or hides it at its start: <see langword="null"/> when it does neither.</summary>
    public virtual bool? FirstVisibility => null;

    /// <summary>Gets what kind of change a viewer sees.</summary>
    public abstract VisualChange Change { get; }

    /// <summary>Changes the values.</summary>
    /// <param name="values">The values of the slot.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="moment">Where the behavior is.</param>
    public abstract void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment);
}

/// <summary>What kind of change a viewer sees, for <see cref="TimelineOptions.ReducedMotion"/>.</summary>
[Flags]
internal enum VisualChange
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>The target moves, turns or changes its size.</summary>
    Motion = 1,

    /// <summary>A mask moves over the target.</summary>
    Wipe = 2,

    /// <summary>The target fades.</summary>
    Fade = 4,

    /// <summary>The target comes or goes at once.</summary>
    Visibility = 8,

    /// <summary>Colors or the look of the text change.</summary>
    Look = 16,
}

/// <summary>A behavior on numbers.</summary>
/// <param name="attributes">The attributes.</param>
/// <param name="frames">The keyframes. With only an end or only an offset there is one.</param>
/// <param name="kind">What the keyframes are.</param>
/// <param name="isDiscrete">Whether each value holds until the next.</param>
/// <param name="mode">How the value joins the one below.</param>
/// <param name="accumulates">Whether each pass goes on from the end of the one before.</param>
internal sealed class NumberProgram(AttributeInfo[] attributes, NumberFrame[] frames, NumberProgram.FrameKind kind, bool isDiscrete, CompositionMode mode, bool accumulates) : BehaviorProgram
{
    /// <summary>What the keyframes are.</summary>
    internal enum FrameKind
    {
        /// <summary>The values themselves.</summary>
        Values,

        /// <summary>The value at the end; the value below is the start.</summary>
        End,

        /// <summary>What is added at the end.</summary>
        Offset,

        /// <summary>The value at the start, and what is added at the end.</summary>
        StartAndOffset,
    }

    /// <inheritdoc/>
    public override VisualChange Change
    {
        get
        {
            VisualChange change = VisualChange.None;
            foreach (AttributeInfo attribute in attributes)
            {
                change |= attribute.Channel <= AttributeChannel.StyleRotation ? VisualChange.Motion : attribute.Channel == AttributeChannel.Opacity ? VisualChange.Fade : attribute.Name.Name is "xshear" or "yshear" or "style.fontSize" ? VisualChange.Motion : VisualChange.Look;
            }

            return change;
        }
    }

    /// <summary>Gets the number of times per pass that the values turn back to where they came from.</summary>
    public int Turns
    {
        get
        {
            int turns = 0;
            double last = double.NaN;
            double direction = 0;
            foreach (NumberFrame frame in frames)
            {
                double value = frame.Value?.Get(default, default, 0, default) ?? frame.Time;
                double step = value - last;
                if (step * direction < 0)
                {
                    turns++;
                }

                direction = step is 0 or double.NaN ? direction : step;
                last = value;
            }

            return turns;
        }
    }

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        // Two attributes of one behavior see the same place.
        ShapeVariables current = values.Place;
        foreach (AttributeInfo attribute in attributes)
        {
            double below = values.GetNumber(attribute);
            double value = Evaluate(in current, slot, moment.Progress, moment.Random);
            if (kind == FrameKind.End)
            {
                value = double.IsNaN(below) ? value : isDiscrete ? (moment.Progress < 0.5 ? below : value) : below + ((value - below) * moment.Progress);
            }
            else if (kind == FrameKind.Offset)
            {
                value *= isDiscrete ? (moment.Progress < 0.5 ? 0 : 1) : moment.Progress;
            }

            if (accumulates && moment.Iteration > 0 && kind != FrameKind.End)
            {
                value += Evaluate(in current, slot, 1, moment.Random) * moment.Iteration;
            }

            value = AttributeSandwich.Compose(double.IsNaN(below) ? CompositionMode.Replace : mode, below, value);
            values.SetNumber(attribute, double.IsFinite(value) ? value : 0);
        }
    }

    private double Evaluate(in ShapeVariables current, Slot slot, double progress, in SeededRandom random)
    {
        if (kind == FrameKind.StartAndOffset)
        {
            double way = isDiscrete ? (progress < 0.5 ? 0 : 1) : progress;
            return frames[0].Value!.Value.Get(in current, slot.Declared, progress, in random) + (frames[1].Value!.Value.Get(in current, slot.Declared, progress, in random) * way);
        }

        return ValueInterpolator.Evaluate(frames, isDiscrete, in current, slot.Declared, progress, in random);
    }
}

/// <summary>A behavior on texts and switches, which change in steps.</summary>
/// <param name="attributes">The attributes.</param>
/// <param name="frames">The keyframes; there is at least one.</param>
internal sealed class TextProgram(AttributeInfo[] attributes, (double Time, string Text)[] frames) : BehaviorProgram
{
    /// <inheritdoc/>
    public override bool IsConstant => frames.Length == 1;

    /// <inheritdoc/>
    public override VisualChange Change => HasVisibility ? VisualChange.Visibility : VisualChange.Look;

    /// <inheritdoc/>
    public override bool? FirstVisibility => HasVisibility ? !string.Equals(frames[0].Text, "hidden", StringComparison.OrdinalIgnoreCase) : null;

    /// <summary>Gets the number of times per pass that the text goes back to one that it had.</summary>
    public int Turns
    {
        get
        {
            int turns = 0;
            for (int i = 2; i < frames.Length; i++)
            {
                turns += frames[i].Text == frames[i - 2].Text && frames[i].Text != frames[i - 1].Text ? 1 : 0;
            }

            return turns;
        }
    }

    private bool HasVisibility => Array.Exists(attributes, static attribute => attribute.Channel == AttributeChannel.Visibility);

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        int index = ValueInterpolator.Locate(frames.AsSpan(), static frame => frame.Time, moment.Progress, out double part);
        foreach (AttributeInfo attribute in attributes)
        {
            values.SetText(attribute, frames[part == 1 ? index + 1 : index].Text);
        }
    }
}

/// <summary>A behavior on colors.</summary>
/// <param name="attributes">The attributes.</param>
/// <param name="frames">The keyframes; a missing color is the one below.</param>
/// <param name="by">What is added at the end instead of a last keyframe, or <see langword="null"/>.</param>
/// <param name="isDiscrete">Whether each color holds until the next.</param>
/// <param name="space">The space in which the way is straight.</param>
/// <param name="direction">The way around the circle of hues.</param>
internal sealed class ColorProgram(AttributeInfo[] attributes, (double Time, ColorF? Color)[] frames, ColorOffset? by, bool isDiscrete, ColorAnimationSpace space, ColorAnimationDirection direction) : BehaviorProgram
{
    /// <inheritdoc/>
    public override bool IsConstant => frames.Length == 1 && by is null;

    /// <inheritdoc/>
    public override VisualChange Change => VisualChange.Look;

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        int index = ValueInterpolator.Locate(frames.AsSpan(), static frame => frame.Time, moment.Progress, out double part);
        foreach (AttributeInfo attribute in attributes)
        {
            ColorF? below = values.GetColor(attribute, slot);
            ColorF? from = frames[index].Color ?? below;
            if (by is not null)
            {
                if (from is { } start)
                {
                    values.SetColor(attribute, ColorInterpolator.Add(start, by, isDiscrete && moment.Progress < 1 ? 0 : moment.Progress));
                }

                continue;
            }

            ColorF? to = index + 1 < frames.Length ? frames[index + 1].Color ?? below : from;
            if ((from ?? to) is not { } first)
            {
                continue;
            }

            values.SetColor(attribute, isDiscrete ? (part == 1 ? to ?? first : first) : ColorInterpolator.Between(first, to ?? first, part, space, direction));
        }
    }
}
