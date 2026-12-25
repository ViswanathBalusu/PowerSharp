// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.SummarizeAsync"/> (spec 39 section 5, FR-AIS-050).</summary>
public sealed record SummaryOptions : AiFeatureOptions
{
    /// <summary>Gets how many statements a summary has at most, 5 unless it is set.</summary>
    public int MaxStatements { get; init; } = 5;

    /// <summary>Gets a value indicating whether every section gets a summary of its own, besides the one of the presentation.</summary>
    public bool IncludeSections { get; init; }

    /// <summary>Gets the language of the summary, a BCP 47 tag, or <see langword="null"/> for the language of the presentation.</summary>
    public string? Language { get; init; }

    /// <summary>Gets a value indicating whether the model reads the speaker notes; it does unless this is <see langword="false"/>.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether hidden slides are read; by default they are not.</summary>
    public bool IncludeHidden { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        FeatureSettings.RequireLanguage(Language, static message => ThrowInvalid(nameof(Language), message));
        if (MaxStatements is < 1 or > 50)
        {
            ThrowInvalid(nameof(MaxStatements), "A summary has 1 to 50 statements.");
        }
    }
}

/// <summary>The result of <see cref="PresentationAssistant.SummarizeAsync"/>.</summary>
public sealed record SummaryResult : AiFeatureResult
{
    /// <summary>Gets the summary of the presentation, the most important statement first; empty when it has no text.</summary>
    public IReadOnlyList<CitedStatement> Statements { get; init; } = [];

    /// <summary>Gets the summaries of the sections, when they were asked for.</summary>
    public IReadOnlyList<SectionSummary> Sections { get; init; } = [];
}

/// <summary>The summary of a section.</summary>
/// <param name="Name">The name of the section.</param>
/// <param name="Statements">The summary, the most important statement first.</param>
public sealed record SectionSummary(string Name, IReadOnlyList<CitedStatement> Statements);
