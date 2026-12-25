// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.ReviewAsync"/> (spec 39 section 5, FR-AIS-050).</summary>
public sealed record ReviewOptions : AiFeatureOptions
{
    /// <summary>Gets how many findings the model gives at most, 10 unless it is set. Those of the linter are not counted.</summary>
    public int MaxFindings { get; init; } = 10;

    /// <summary>Gets a value indicating whether the model gets an image with all slides small, which it does unless this is <see langword="false"/>. Set it so for a model that accepts no images.</summary>
    public bool IncludeImage { get; init; } = true;

    /// <summary>Gets the language of the findings of the model, a BCP 47 tag, or <see langword="null"/> for the language of the presentation.</summary>
    public string? Language { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        FeatureSettings.RequireLanguage(Language, static message => ThrowInvalid(nameof(Language), message));
        if (MaxFindings is < 1 or > 100)
        {
            ThrowInvalid(nameof(MaxFindings), "The model gives 1 to 100 findings.");
        }
    }
}

/// <summary>The result of <see cref="PresentationAssistant.ReviewAsync"/>. The presentation is as it was.</summary>
public sealed record ReviewResult : AiFeatureResult
{
    /// <summary>Gets the findings of the linter and of the model, the most severe first.</summary>
    public IReadOnlyList<ReviewFinding> Findings { get; init; } = [];
}

/// <summary>A finding of a review.</summary>
public sealed record ReviewFinding
{
    internal ReviewFinding(string message)
    {
        Message = message;
    }

    /// <summary>Gets the finding, in words for a person.</summary>
    public string Message { get; }

    /// <summary>Gets the code of the lint rule that found it, or <see langword="null"/> when it is an opinion of the model.</summary>
    public string? RuleId { get; init; }

    /// <summary>Gets how much it matters.</summary>
    public DiagnosticSeverity Severity { get; init; }

    /// <summary>Gets the element it is about, or <see langword="null"/> when the model named none that exists.</summary>
    public ElementRef? Ref { get; init; }

    /// <summary>Gets the slides it is about, all of which exist (FR-AIS-190).</summary>
    public IReadOnlyList<ElementRef> Citations { get; init; } = [];

    /// <summary>Gets a value indicating whether the finding names a slide. Do not rely on an opinion that names none.</summary>
    public bool IsCited => Citations.Count > 0;

    /// <summary>Gets operations that solve the finding. They are a proposal: nothing is applied. Those of the model were tried on a copy.</summary>
    public IReadOnlyList<DeckOperation> SuggestedOperations { get; init; } = [];

    /// <summary>Gets why operations that the model proposed were left out, because they cannot be applied.</summary>
    public IReadOnlyList<string> RejectedOperations { get; init; } = [];
}
