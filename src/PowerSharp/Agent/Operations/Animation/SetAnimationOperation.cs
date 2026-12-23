// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

#pragma warning disable PSR003 // Percentages, fractions and degrees are written as the agent writes them (spec 20 section 12.3).
namespace PowerSharp.AgentInterface.Operations.Animations;

/// <summary>Adds an animation effect to a shape, a paragraph, a chart part or a SmartArt node (spec 20 section 12.3, FR-ANI-920).</summary>
public sealed record SetAnimationOperation() : DeckOperation("setAnimation")
{
    /// <summary>Gets the ref of the target.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the preset: a name, an alias or <c>{ class, presetId, subtype }</c>.</summary>
    public required EffectValueJson Effect { get; init; }

    /// <summary>Gets the class, which a name of several classes needs.</summary>
    public string? Class { get; init; }

    /// <summary>Gets the option of the preset by name.</summary>
    public string? Subtype { get; init; }

    /// <summary>Gets the direction, which is another word for <see cref="Subtype"/>.</summary>
    public string? Direction { get; init; }

    /// <summary>Gets the trigger; <see langword="null"/> is <c>onClick</c>.</summary>
    public JsonElement? Trigger { get; init; }

    /// <summary>Gets the place in the sequence: an index or <c>end</c>.</summary>
    public JsonElement? Position { get; init; }

    /// <summary>Gets the delay in milliseconds.</summary>
    public long? DelayMs { get; init; }

    /// <summary>Gets the duration in milliseconds.</summary>
    public long? DurationMs { get; init; }

    /// <summary>Gets the repetition: a number, <c>untilNextClick</c> or <c>untilEndOfSlide</c>.</summary>
    public JsonElement? Repeat { get; init; }

    /// <summary>Gets whether the effect plays back after it played.</summary>
    public bool? AutoReverse { get; init; }

    /// <summary>Gets whether the target goes back to how it was.</summary>
    public bool? Rewind { get; init; }

    /// <summary>Gets <c>whole</c>, <c>allParagraphs</c> or <c>byLevel</c>.</summary>
    public string? TextBuild { get; init; }

    /// <summary>Gets the level of <c>byLevel</c>, 1 to 5.</summary>
    public int? Level { get; init; }

    /// <summary>Gets <c>element</c>, <c>word</c> or <c>letter</c>.</summary>
    public string? TextUnit { get; init; }

    /// <summary>Gets the pause between two units as a percentage of the duration.</summary>
    public double? TextIntervalPercent { get; init; }

    /// <summary>Gets the pause between two units in milliseconds.</summary>
    public long? TextIntervalMs { get; init; }

    /// <summary>Gets how a chart builds up.</summary>
    public string? ChartBuild { get; init; }

    /// <summary>Gets how a SmartArt graphic builds up.</summary>
    public string? SmartArtBuild { get; init; }

    /// <summary>Gets whether a text or SmartArt build runs backwards.</summary>
    public bool? Reverse { get; init; }

    /// <summary>Gets what happens after the effect.</summary>
    public AfterAnimationJson? AfterAnimation { get; init; }

    /// <summary>Gets the sound.</summary>
    public AnimationSoundJson? Sound { get; init; }

    /// <summary>Gets the color, for presets that take one.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the amount in percent, for presets that take one.</summary>
    public double? Amount { get; init; }

    /// <summary>Gets the angle, for presets that take one.</summary>
    public double? AngleDegrees { get; init; }

    /// <summary>Gets whether the effects of the same class of the target are removed first.</summary>
    public bool? Replace { get; init; }
}
