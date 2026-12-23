// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Scene;

/// <summary>Turns a graph of effects into the list of effects that draws it, or comes near it (T10.10.07, FR-FMT-130).</summary>
/// <remarks>
/// Measured: in PowerPoint every effect of a graph draws only its own output, and the shape is seen only where the graph refers to it. A graph
/// draws what a list does when it has one effect that lies below the shape and, above it, a reference to the shape.
/// </remarks>
internal static class EffectDagMapper
{
    /// <summary>Gets the effects as a list.</summary>
    internal static EffectList ToList(EffectProperties effects)
    {
        return ToList(effects, out _);
    }

    /// <summary>Gets the effects as a list.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="isExact">Whether the list draws what the graph does.</param>
    internal static EffectList ToList(EffectProperties effects, out bool isExact)
    {
        isExact = true;
        if (effects is EffectList known)
        {
            return known;
        }

        if (effects is not EffectDag graph)
        {
            return EffectList.Empty;
        }

        EffectList list = EffectList.Empty;
        isExact = graph.IsComplete
            && graph.Root is { Type: EffectContainerType.Sibling, Children: [DagListEffect or DagContainer, DagEffectReference last] }
            && IsShape(last);
        foreach (DagEffect child in graph.Root.Children)
        {
            var effect = child as DagListEffect;
            if (child is DagContainer { Container: { } container })
            {
                effect = GetOnlyEffect(container);
            }

            if (effect is not null)
            {
                list = Add(list, effect.Effect);
            }
        }

        isExact &= list is { IsEmpty: false, Blur: null, FillOverlay: null, InnerShadow: null, SoftEdge: null };

        return list;
    }

    /// <summary>Gets the effect of a container that holds nothing but references to the shape and, after them, one effect.</summary>
    private static DagListEffect? GetOnlyEffect(EffectContainer container)
    {
        IReadOnlyList<DagEffect> children = container.Children;
        for (int i = 0; i < children.Count - 1; i++)
        {
            if (container.Type != EffectContainerType.Tree || children[i] is not DagEffectReference reference || !IsShape(reference))
            {
                return null;
            }
        }

        return children.Count > 0 ? children[^1] as DagListEffect : null;
    }

    private static bool IsShape(DagEffectReference reference)
    {
        return string.Equals(reference.Reference, "fillLine", StringComparison.Ordinal);
    }

    /// <summary>Adds an effect to a list, which has one of every kind; the first one stays.</summary>
    private static EffectList Add(EffectList list, EffectList effect)
    {
        return new EffectList(
            list.Blur ?? effect.Blur,
            list.FillOverlay ?? effect.FillOverlay,
            list.Glow ?? effect.Glow,
            list.InnerShadow ?? effect.InnerShadow,
            list.OuterShadow ?? effect.OuterShadow,
            list.PresetShadow ?? effect.PresetShadow,
            list.Reflection ?? effect.Reflection,
            list.SoftEdge ?? effect.SoftEdge);
    }
}
