// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The effects, as one unit (FR-FMT-203): a declared empty list stops the chain.</summary>
internal static class EffectResolution
{
    private static readonly ResolutionChain<FormatQuery, EffectProperties> s_effects = FormatResolver.ReferenceChain<EffectProperties>(
        "Effects",
        Declared,
        static query => query.StyleEffect?.Effects,
        EffectList.Empty);

    internal static EffectiveValue<EffectProperties> Resolve(FormatQuery query)
    {
        return s_effects.Resolve(query);
    }

    internal static EffectiveExplanation Explain(FormatQuery query)
    {
        return s_effects.Explain(query);
    }

    private static EffectProperties? Declared(ModelNode format)
    {
        return format switch
        {
            ShapeFormat shape => shape.Effects,
            GroupFormat group => group.Effects,
            _ => null,
        };
    }
}
