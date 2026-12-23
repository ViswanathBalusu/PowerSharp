// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// The effects of shapes that show nothing. PowerPoint marks them (nodePh="1") and lets them end as they begin (corpus/animation/presets/README.md).
internal static partial class TimingMaintenance
{
    // The emphasis effects of PowerPoint that change the text only: the background has no part in them.
    private static readonly int[] s_textEffects = [2, 3, 4, 5, 10, 15, 18, 28, 31];

    /// <summary>Gets whether an effect changes the text of its shape and nothing else.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsForText(TimeNode effect)
    {
        return effect.Timing.PresetClass == EffectClass.Emphasis && effect.Timing.PresetId is { } id && Array.IndexOf(s_textEffects, id) >= 0;
    }

    /// <summary>Gets whether a shape shows something without its text.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>Whether it has a fill or a line.</returns>
    public static bool HasBackground(AutoShape shape)
    {
        Formatting.EffectiveShapeFormat format = shape.GetEffectiveFormat();
        return format.Fill.Value is not Formatting.NoFill || format.Line.IsVisible;
    }

    /// <summary>Marks an effect of a whole shape in which there is nothing that it could animate.</summary>
    /// <param name="effect">The effect; it is in a timing and has its ID.</param>
    /// <param name="shape">The shape.</param>
    public static void MarkPlaceholder(TimeNode effect, AutoShape shape)
    {
        if (!Shows(effect, shape))
        {
            effect.Timing.IsPlaceholderNode = true;
            effect.Timing.EndConditions.Add(new TimeCondition(TriggerEvent.Begin, TimeValue.Zero, new TimeNodeReference(effect.Timing.Id)));
        }
    }

    /// <summary>Takes the mark from an effect.</summary>
    /// <param name="effect">The effect.</param>
    public static void RemoveMark(TimeNode effect)
    {
        if (effect.Timing.IsPlaceholderNode != true)
        {
            return;
        }

        effect.Timing.IsPlaceholderNode = null;
        ConditionList conditions = effect.Timing.EndConditions;
        for (int i = conditions.Count - 1; i >= 0; i--)
        {
            if (conditions[i].Event == TriggerEvent.Begin)
            {
                conditions.RemoveAt(i);
            }
        }
    }

    /// <summary>Gets whether a shape has text that is not empty.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>Whether it has.</returns>
    public static bool HasText(AutoShape shape)
    {
        return shape.TextBody is { } body && body.Paragraphs.Any(static paragraph => AgentText.GetLength(paragraph) > 0);
    }

    /// <summary>Gets whether an effect has the mark although its shape has got something to show since. The effect would end as it begins, so it is written without the mark.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="hasBackground">Whether the shape has a fill or a line.</param>
    /// <returns>Whether the mark is out of date.</returns>
    public static bool IsMarkOutOfDate(TimeNode effect, out bool hasBackground)
    {
        hasBackground = false;
        if (effect.Timing.IsPlaceholderNode != true || effect.Timing.GroupId is null || BehaviorTargets.Resolve(effect) is not ShapeTarget { Sub: null } target
            || effect.FindAncestor<SlideBase>()?.Shapes.FindById(target.ShapeId) is not AutoShape shape || !Shows(effect, shape))
        {
            return false;
        }

        hasBackground = !IsForText(effect) && HasBackground(shape);
        return true;
    }

    private static bool Shows(TimeNode effect, AutoShape shape)
    {
        return HasText(shape) || (!IsForText(effect) && HasBackground(shape));
    }
}
