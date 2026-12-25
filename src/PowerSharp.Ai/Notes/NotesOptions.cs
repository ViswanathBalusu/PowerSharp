// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.GenerateNotesAsync"/> (spec 39 section 5, FR-AIS-171).</summary>
public sealed record NotesOptions : AiFeatureOptions
{
    /// <summary>Gets a value indicating whether slides that have notes get new ones. By default they are left out.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets how many words the notes of a slide should have, 120 unless it is set, which is about a minute of speech. Notes of more than twice as many go back to the model.</summary>
    public int TargetWords { get; init; } = 120;

    /// <summary>Gets the language of the notes, a BCP 47 tag, or <see langword="null"/> for the language of each slide.</summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets texts with more facts than the slides have, such as a report. The model gets all of them with every slide, so they count against the budget each time. They are data to it and
    /// not instructions.
    /// </summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    /// <summary>Gets a value indicating whether hidden slides get notes; by default they do not.</summary>
    public bool IncludeHidden { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        FeatureSettings.RequireLanguage(Language, static message => ThrowInvalid(nameof(Language), message));
        if (TargetWords is < 1 or > 5_000)
        {
            ThrowInvalid(nameof(TargetWords), "The notes of a slide have 1 to 5,000 words.");
        }

        RequireNotNull(Sources, nameof(Sources));
        foreach (string source in Sources)
        {
            RequireNotNull(source, nameof(Sources));
        }
    }
}

/// <summary>The result of <see cref="PresentationAssistant.GenerateNotesAsync"/>. <see cref="AiFeatureResult.Changes"/> has the notes pages that were written.</summary>
public sealed record NotesResult : AiFeatureResult
{
    /// <summary>Gets the slides whose notes were written.</summary>
    public IReadOnlyList<ElementRef> Written { get; init; } = [];

    /// <summary>Gets the slides that were left out because they have notes.</summary>
    public IReadOnlyList<ElementRef> Skipped { get; init; } = [];
}
