// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>Turns declared effects into the list of effects that draws them, or comes near them (T10.10.07, FR-FMT-130). <see cref="EffectDagLinearizer"/> does it for a graph.</summary>
internal static class EffectDagMapper
{
    /// <summary>Gets the effects as a list.</summary>
    internal static EffectList ToList(EffectProperties effects)
    {
        return Linearize(effects).Effects;
    }

    /// <summary>Gets the effects as a list.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="isExact">Whether the list draws what the graph does.</param>
    internal static EffectList ToList(EffectProperties effects, out bool isExact)
    {
        LinearizedEffects linear = Linearize(effects);
        isExact = linear.IsExact;
        return linear.Effects;
    }

    /// <summary>Gets the effects as a list and tells what the list leaves out of a graph.</summary>
    internal static LinearizedEffects Linearize(EffectProperties effects)
    {
        return effects switch
        {
            EffectList list => new LinearizedEffects(list, IsLinear: true, IsExact: true),
            EffectDag graph => EffectDagLinearizer.Linearize(graph),
            _ => new LinearizedEffects(EffectList.Empty, IsLinear: true, IsExact: true),
        };
    }
}
