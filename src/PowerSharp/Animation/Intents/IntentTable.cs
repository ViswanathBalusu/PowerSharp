// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Animation;

/// <summary>What a user means by an animation, without naming presets (spec 20 section 12.3, FR-ANI-940).</summary>
public enum AnimationIntent
{
    /// <summary>The first-level paragraphs of the body appear on one click each.</summary>
    RevealBulletsOneByOne,

    /// <summary>A chart builds up series by series.</summary>
    BuildChartBySeries,

    /// <summary>A chart builds up category by category.</summary>
    BuildChartByCategory,

    /// <summary>A shape pulses on a click.</summary>
    EmphasizeShape,

    /// <summary>The title floats in as the slide starts.</summary>
    IntroduceTitle,

    /// <summary>Every visible shape fades in, one after another.</summary>
    FadeEverythingIn,

    /// <summary>The nodes of a SmartArt graphic fade in on one click each.</summary>
    SequenceSmartArtNodes,

    /// <summary>Each paragraph fades in on a click and is dimmed after it.</summary>
    FocusThenDim,
}

/// <summary>What one intent expands into; <see cref="AnimationIntents.TableVersion"/> goes up with every change (FR-ANI-941).</summary>
internal sealed record IntentRow(string Name, EffectClass Class, string Preset, long DurationMs);

internal static class IntentTable
{
    public static IntentRow Of(AnimationIntent intent)
    {
        return intent switch
        {
            AnimationIntent.RevealBulletsOneByOne => new("revealBulletsOneByOne", EffectClass.Entrance, "fade", 500),
            AnimationIntent.BuildChartBySeries => new("buildChartBySeries", EffectClass.Entrance, "wipe", 500),
            AnimationIntent.BuildChartByCategory => new("buildChartByCategory", EffectClass.Entrance, "wipe", 500),
            AnimationIntent.EmphasizeShape => new("emphasizeShape", EffectClass.Emphasis, "pulse", 500),
            AnimationIntent.IntroduceTitle => new("introduceTitle", EffectClass.Entrance, "ascend", 600),
            AnimationIntent.FadeEverythingIn => new("fadeEverythingIn", EffectClass.Entrance, "fade", 500),
            AnimationIntent.SequenceSmartArtNodes => new("sequenceSmartArtNodes", EffectClass.Entrance, "fade", 500),
            _ => new("focusThenDim", EffectClass.Entrance, "fade", 500),
        };
    }
}
