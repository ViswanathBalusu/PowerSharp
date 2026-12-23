// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>How runs are joined (spec 11 sections 4.12 and 6.7, FR-TXT-270, FR-TXT-271, FR-TXT-275, IR-TXT-006).</summary>
public sealed record RunNormalizationOptions : OptionsBase
{
    private static readonly string[] s_proofingMarks =
    [
        nameof(RunProperties.Dirty), nameof(RunProperties.SpellingError), nameof(RunProperties.SmartTagClean), nameof(RunProperties.SmartTagId),
    ];

    /// <summary>Gets the default options: runs with equal declared values join, and the proofing and smart-tag marks do not count.</summary>
    public static RunNormalizationOptions Default { get; } = new();

    /// <summary>
    /// Gets the names of the members of <see cref="RunProperties"/> that do not count when two runs are compared; the merged run keeps the values
    /// of the first run. By default <c>Dirty</c>, <c>SpellingError</c>, <c>SmartTagClean</c> and <c>SmartTagId</c>. Ignoring a member that shows,
    /// such as <c>Bold</c>, gives the text of the second run the look of the first. Preserved content always counts.
    /// </summary>
    public IReadOnlyList<string> IgnoredProperties { get; init; } = s_proofingMarks;

    /// <summary>
    /// Gets a value indicating whether runs whose declared values differ are joined too when their effective values are the same, keeping the
    /// declarations of the first run (FR-TXT-275). Bookmarks and preserved content still have to be equal.
    /// </summary>
    public bool MergeEquivalentEffective { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (IgnoredProperties is null)
        {
            ThrowInvalid(nameof(IgnoredProperties), "The list must not be null.");
        }

        try
        {
            _ = RunPropertiesComparer.Ignoring(IgnoredProperties);
        }
        catch (ArgumentException)
        {
            ThrowInvalid(nameof(IgnoredProperties), "Each name must be a property of RunProperties.");
        }
    }
}

/// <summary>What joining runs did (FR-TXT-272).</summary>
/// <param name="Merged">The number of runs that were appended to the run before them.</param>
/// <param name="Removed">The number of runs without text that were removed.</param>
public sealed record RunNormalizationResult(int Merged, int Removed);
