// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Animation.Formulas;

namespace PowerSharp.Animation;

/// <summary>The random numbers of the engine. They depend on the IDs of the slide and the node and on the pass only, so that every run and every platform gives the same (FR-ANI-421).</summary>
internal static class AnimationRandom
{
    // Appear, which shows nothing, and Random Effects itself.
    private const int Appear = 1;
    private const int RandomEffects = 24;

    // Keeps the passes of the text parts apart from those of the behavior itself.
    private const int PartStep = 7919;

    /// <summary>Gets the random numbers of a behavior.</summary>
    /// <param name="slideId">The ID of the slide.</param>
    /// <param name="nodeId">The ID of the node.</param>
    /// <param name="iteration">The number of passes of the behavior and of the containers around it.</param>
    /// <param name="part">The part of the iterated text, or -1.</param>
    /// <returns>The numbers.</returns>
    public static SeededRandom Of(uint slideId, uint nodeId, int iteration, int part)
    {
        return SeededRandom.FromIds(slideId, nodeId, unchecked(iteration + ((part + 1) * PartStep)));
    }

    /// <summary>Picks the effect that Random Effects shows: one of the entrances or exits of the catalog with its usual option (FR-ANI-286).</summary>
    /// <param name="slideId">The ID of the slide.</param>
    /// <param name="nodeId">The ID of the node of the effect.</param>
    /// <param name="effectClass">Entrance or exit.</param>
    /// <param name="target">What the effect animates.</param>
    /// <returns>An effect that is not part of a timing.</returns>
    public static ParallelTimeNode PickEffect(uint slideId, uint nodeId, EffectClass effectClass, AnimationTarget target)
    {
        EffectPreset[] presets = [.. EffectPresets.All.Where(preset => preset.Key.Class == effectClass && preset.Key.PresetId is not (Appear or RandomEffects) && preset.Template is not null).OrderBy(static preset => preset.Key.PresetId)];
        EffectPreset picked = presets[(int)(SeededRandom.FromIds(slideId, nodeId, 0).DoubleAt(0) * presets.Length)];
        return picked.Template!.Expand(picked, picked.Key.Subtype, target);
    }
}
