// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>What a new effect has other than its preset (FR-ANI-176). A value that is not set is the one of the preset.</summary>
public sealed record EffectOptions
{
    /// <summary>Gets how long the effect takes.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets how long the effect waits after its trigger.</summary>
    public TimeSpan? Delay { get; init; }

    /// <summary>Gets the color of an effect that changes one.</summary>
    public ColorSpec? Color { get; init; }

    /// <summary>Gets the angle of a spin, clockwise.</summary>
    public Angle? Angle { get; init; }

    /// <summary>Gets the size of a growth, where 150% is half as much again, or how transparent the shape becomes.</summary>
    public Ratio? Amount { get; init; }

    /// <summary>Gets the way of a motion, in parts of the size of the slide.</summary>
    public MotionPath? Path { get; init; }

    /// <summary>Gets the name of the font of an effect that changes it.</summary>
    public string? FontName { get; init; }

    /// <summary>Gets how the text comes in: all at once, by word or by letter.</summary>
    public TextIteration? TextIteration { get; init; }

    /// <summary>Gets what happens to what was animated when the effect is over.</summary>
    public AfterAnimation? AfterAnimation { get; init; }

    /// <summary>Gets what the effect does with sound when it starts.</summary>
    public EffectSound? Sound { get; init; }
}
