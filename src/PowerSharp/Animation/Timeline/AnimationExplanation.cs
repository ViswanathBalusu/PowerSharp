// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;

namespace PowerSharp.Animation;

/// <summary>Why a target is there or hidden before anything ran (FR-ANI-422).</summary>
public enum InitialVisibilityRule
{
    /// <summary>No effect lets the target appear or go.</summary>
    NotChanged,

    /// <summary>The first effect that changes its visibility lets it appear, so it is hidden until then.</summary>
    HiddenBeforeEntrance,

    /// <summary>The first effect that changes its visibility lets it go, so it is there until then.</summary>
    VisibleBeforeExit,
}

/// <summary>What part of a shape an entry of an <see cref="AnimationExplanation"/> is about.</summary>
public enum AnimatedPart
{
    /// <summary>The shape with everything in it.</summary>
    Shape,

    /// <summary>The shape without its text.</summary>
    Background,

    /// <summary>A range of its text.</summary>
    Text,

    /// <summary>A part of its chart or diagram.</summary>
    Element,
}

/// <summary>What a part looks like before anything ran, and why. The record is immutable.</summary>
/// <param name="Part">The part.</param>
/// <param name="TextStart">The start of the text range, or <see langword="null"/> for another part.</param>
/// <param name="TextLength">The length of the text range, or <see langword="null"/> for another part.</param>
/// <param name="IsVisible">Whether it is there.</param>
/// <param name="Rule">Why.</param>
/// <param name="TimeNodeId">The node that decides it, or <see langword="null"/>.</param>
/// <param name="Effect">The ref of the effect that decides it, or <see langword="null"/>.</param>
public sealed record InitialStateExplanation(AnimatedPart Part, int? TextStart, int? TextLength, bool IsVisible, InitialVisibilityRule Rule, uint? TimeNodeId, ElementRef? Effect);

/// <summary>A value that a behavior changed. The record is immutable.</summary>
/// <param name="Property">The property of the state: <c>visible</c>, <c>offset</c>, <c>scale</c>, <c>rotation</c>, <c>opacity</c>, <c>fillColor</c>, <c>lineColor</c>, <c>textColor</c>, <c>dimColor</c>, <c>filter</c> or the name of another attribute.</param>
/// <param name="Before">The value below, or <see langword="null"/> when there was none.</param>
/// <param name="After">The value on top.</param>
public sealed record AnimatedValueChange(string Property, string? Before, string? After);

/// <summary>A behavior that takes part in how a target looks. The record is immutable.</summary>
/// <param name="CompositionStep">The place in the order in which the behaviors are put on top of each other, from 0.</param>
/// <param name="Part">The part that it changes.</param>
/// <param name="TextStart">The start of the text range, or <see langword="null"/> for another part.</param>
/// <param name="TextLength">The length of the text range, or <see langword="null"/> for another part.</param>
/// <param name="TimeNodeId">The ID of its time node, 0 for a node without one.</param>
/// <param name="Effect">The ref of its effect, or <see langword="null"/>.</param>
/// <param name="BeginStep">The click step in which it started, or in which the repeating effect around it did.</param>
/// <param name="Begin">When that was, since the start of the slide.</param>
/// <param name="End">When it ends, or <see langword="null"/> when it has no end.</param>
/// <param name="IsRunning">Whether it runs; otherwise its fill keeps the value.</param>
/// <param name="Fill">What stays after its end.</param>
/// <param name="Progress">How far it is, 0 to 1.</param>
/// <param name="Changes">The values that it changed.</param>
public sealed record BehaviorExplanation(
    int CompositionStep,
    AnimatedPart Part,
    int? TextStart,
    int? TextLength,
    uint TimeNodeId,
    ElementRef? Effect,
    int BeginStep,
    TimeSpan Begin,
    TimeSpan? End,
    bool IsRunning,
    TimeNodeFill Fill,
    double Progress,
    IReadOnlyList<AnimatedValueChange> Changes);

/// <summary>Why a shape looks as it does at a moment of the show (FR-ANI-428). The record is immutable; <see cref="ToJson"/> writes it in the form of the published schema <c>animation-explanation</c>.</summary>
/// <param name="ShapeId">The ID of the shape.</param>
/// <param name="Step">The click step.</param>
/// <param name="Offset">The time since the start of the step.</param>
/// <param name="IsAnimated">Whether an effect animates the shape. If not, it looks as declared.</param>
/// <param name="IsVisible">Whether the shape is drawn.</param>
/// <param name="InitialStates">What each part looks like before anything ran.</param>
/// <param name="Behaviors">The behaviors that take part, in the order in which they are put on top of each other.</param>
public sealed record AnimationExplanation(uint ShapeId, int Step, TimeSpan Offset, bool IsAnimated, bool IsVisible, IReadOnlyList<InitialStateExplanation> InitialStates, IReadOnlyList<BehaviorExplanation> Behaviors)
{
    /// <summary>Writes the explanation as JSON.</summary>
    /// <returns>The text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, AnimationExplanationJsonContext.Default.AnimationExplanation);
    }
}

/// <summary>The source-generated JSON contract of <see cref="AnimationExplanation"/>: camelCase, enumerations as text, nulls left out.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, MaxDepth = 64)]
[JsonSerializable(typeof(AnimationExplanation))]
internal sealed partial class AnimationExplanationJsonContext : JsonSerializerContext;
