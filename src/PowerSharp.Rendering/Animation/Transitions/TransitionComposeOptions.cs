// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives;

namespace PowerSharp.Rendering.Animation;

/// <summary>How the frames of a transition are made. The record is immutable and safe to share between threads.</summary>
public sealed record TransitionComposeOptions : OptionsBase
{
    /// <summary>Gets the options that are used when none are given.</summary>
    public static TransitionComposeOptions Default { get; } = new();

    /// <summary>Gets the seed of kinds with random places, or <see langword="null"/> for one that depends on the ID of the slide that comes (FR-ANI-502). The frames of one transition need the same seed.</summary>
    public long? Seed { get; init; }

    /// <summary>Gets whether every kind other than fade, cut and dissolve is drawn as a fade, for people whom motion on the screen makes ill (FR-ANI-587).</summary>
    public bool ReducedMotion { get; init; }

    /// <summary>
    /// Gets the two slides of a Morph, which moves their shapes and so needs more than their pages; <see langword="null"/> draws Morph as a fade. It is made once for all frames.
    /// </summary>
    public MorphScene? Morph { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
    }

    /// <summary>Gets the random numbers for a page that comes.</summary>
    /// <param name="incoming">The ref of its slide.</param>
    /// <returns>The numbers.</returns>
    internal SeededRandom GetRandom(string? incoming)
    {
        if (Seed is { } seed)
        {
            return new SeededRandom(unchecked((ulong)seed));
        }

        // FNV-1a over the ref, which holds the ID of the slide.
        ulong hash = 14695981039346656037UL;
        foreach (byte value in Encoding.UTF8.GetBytes(incoming ?? string.Empty))
        {
            hash = unchecked((hash ^ value) * 1099511628211UL);
        }

        return new SeededRandom(hash);
    }
}
