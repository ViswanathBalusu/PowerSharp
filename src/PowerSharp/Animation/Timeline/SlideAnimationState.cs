// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Animation;

/// <summary>An effect that runs at a moment. The record is immutable.</summary>
/// <param name="TimeNodeId">The ID of its time node.</param>
/// <param name="ShapeId">The shape that it animates, or <see langword="null"/>.</param>
/// <param name="Class">Its class, or <see langword="null"/> when the file does not say.</param>
/// <param name="PresetId">The number of its preset, or <see langword="null"/>.</param>
/// <param name="Effect">Its ref, or <see langword="null"/> when the node has no ID.</param>
public sealed record RunningEffect(uint TimeNodeId, uint? ShapeId, EffectClass? Class, int? PresetId, ElementRef? Effect);

/// <summary>How everything that effects animate on a slide looks at a moment (spec 20 section 3.9). It is immutable and safe to use from several threads.</summary>
public sealed class SlideAnimationState
{
    internal SlideAnimationState(TimelinePosition position, IReadOnlyDictionary<uint, TargetAnimationState> shapes, IReadOnlyList<RunningEffect> runningEffects)
    {
        Position = position;
        Shapes = shapes;
        RunningEffects = runningEffects;
        bool isStatic = true;
        foreach (TargetAnimationState shape in shapes.Values)
        {
            isStatic &= shape.IsStatic;
        }

        IsStatic = isStatic;
    }

    /// <summary>Gets the moment.</summary>
    public TimelinePosition Position { get; }

    /// <summary>Gets the states by the ID of the shape. A shape that no effect animates is not there and looks as declared.</summary>
    public IReadOnlyDictionary<uint, TargetAnimationState> Shapes { get; }

    /// <summary>Gets the effects that run, in the order of the file.</summary>
    public IReadOnlyList<RunningEffect> RunningEffects { get; }

    /// <summary>Gets whether the slide looks as declared.</summary>
    public bool IsStatic { get; }

    /// <summary>Gets whether two states give the same picture, whatever their moments and running effects are.</summary>
    /// <param name="other">The other state.</param>
    /// <returns>Whether they do.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public bool LooksLike(SlideAnimationState other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Shapes.Count != other.Shapes.Count)
        {
            return false;
        }

        foreach ((uint id, TargetAnimationState shape) in Shapes)
        {
            if (!other.Shapes.TryGetValue(id, out TargetAnimationState? same) || !shape.Equals(same))
            {
                return false;
            }
        }

        return true;
    }
}
