// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Scene;

/// <content>The parts of charts and diagrams (RR-ANI-009).</content>
internal sealed partial class AnimatedSceneBuilder
{
    /// <summary>Gets the state of a shape of a SmartArt diagram, or <see langword="null"/> when it looks as the frame does.</summary>
    /// <remarks>A target names the shape itself or the node that it shows; both have IDs that occur once. The background of the diagram is a target of its own.</remarks>
    /// <param name="frame">The frame.</param>
    /// <param name="drawn">The shape.</param>
    internal ElementAnimationState? FindPart(ElementContext frame, DrawnShape drawn)
    {
        return GetParts(frame)?.LastOrDefault(part => part.Target is DiagramElementSubTarget target
            && (drawn.IsBackground ? target.Step == DiagramBuildStep.Background : target.Step != DiagramBuildStep.Background && (IsOf(target, drawn.ModelId) || IsOf(target, drawn.Node?.Point?.ModelId))));

        static bool IsOf(DiagramElementSubTarget target, string? modelId)
        {
            return Guid.TryParse(modelId, out Guid id) && id == target.ModelId;
        }
    }

    /// <summary>Draws a chart. Parts that look otherwise than the rest are drawn after it, each as a whole in the layout of the full chart.</summary>
    /// <param name="scene">The chart.</param>
    /// <param name="element">Its frame.</param>
    /// <returns><see langword="false"/> when no effect animates a part of the chart, so that the caller draws it.</returns>
    internal bool TryEmitChart(ChartScene scene, ElementContext element)
    {
        if (GetParts(element) is not { } parts)
        {
            return false;
        }

        var states = ChartPartStates.Of(scene.Input, parts);
        Emit(null, isFrame: IsPlain(states.Frame));
        foreach (ElementAnimationState state in states.All.Where(static state => !IsHidden(state) && !state.IsStatic))
        {
            using AnimatedScope animated = Open(element, state);
            Emit(state, isFrame: ReferenceEquals(state, states.Frame));
        }

        return true;

        void Emit(ElementAnimationState? state, bool isFrame)
        {
            using ColorModeFilter.TextColorScope text = ColorModeFilter.OpenText(_page.Builder, GetText(state?.Colors));
            ChartSceneEmitter.Emit(scene.With(ChartPartFilter.Select(scene.Input, (series, point) => states.Find(series, point) is { } own ? state is null ? IsPlain(own) : ReferenceEquals(own, state) : state is null, state?.Colors), isFrame));
        }

        static bool IsPlain(ElementAnimationState? state)
        {
            return state?.IsStatic != false;
        }
    }

    private IReadOnlyList<ElementAnimationState>? GetParts(ElementContext element)
    {
        return Find(element.Shape) is { Elements: { Count: > 0 } parts } && parts.Any(static part => !part.IsStatic) ? parts : null;
    }
}
