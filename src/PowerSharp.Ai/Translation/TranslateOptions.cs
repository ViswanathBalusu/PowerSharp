// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.TranslateAsync"/> (spec 39 section 5, FR-AIS-040, FR-AIS-180 to FR-AIS-182).</summary>
public sealed record TranslateOptions : AiFeatureOptions
{
    /// <summary>
    /// Gets a value indicating whether the presentation itself is changed. By default the translation is a new presentation and the original stays as it is (FR-AIS-182). A run in place
    /// changes everything or, when it fails, nothing.
    /// </summary>
    public bool InPlace { get; init; }

    /// <summary>Gets a value indicating whether speaker notes are translated; they are unless this is <see langword="false"/>.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether alternative texts are translated; they are unless this is <see langword="false"/>.</summary>
    public bool IncludeAltText { get; init; } = true;

    /// <summary>
    /// Gets what is done with text that does not fit its shape any more (PSL3820). By default it is made smaller, first by autofit and then by its font sizes, down to 12 points;
    /// what still does not fit is in <see cref="TranslationResult.Findings"/>. <see cref="OverflowStep.Split"/> puts the rest on a further slide, and <see cref="OverflowStep.Error"/>
    /// ends the run with an exception.
    /// </summary>
    public OverflowPolicy Overflow { get; init; } = new() { Steps = [OverflowStep.Autofit, OverflowStep.Shrink] };

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        RequireNotNull(Overflow, nameof(Overflow));
        foreach (OverflowStep step in Overflow.Steps)
        {
            if (!Enum.IsDefined(step))
            {
                ThrowInvalid(nameof(Overflow), "A step of the overflow policy is not a member of OverflowStep.");
            }
        }

        if (!(Overflow.MinFontSizePoints >= 1 && Overflow.MinFontSizePoints <= 400) || Overflow.MaxContinuationSlides < 0)
        {
            ThrowInvalid(nameof(Overflow), "The smallest font size of the overflow policy is 1 to 400 points, and the number of continuation slides is not negative.");
        }
    }
}

/// <summary>The result of <see cref="PresentationAssistant.TranslateAsync"/>.</summary>
public sealed record TranslationResult : AiFeatureResult
{
    internal TranslationResult(Presentation presentation, bool isCopy, string language)
    {
        Presentation = presentation;
        IsCopy = isCopy;
        Language = language;
    }

    /// <summary>Gets the translated presentation. When <see cref="IsCopy"/> is <see langword="true"/> it belongs to the caller, who disposes it.</summary>
    public Presentation Presentation { get; internal init; }

    /// <summary>Gets a value indicating whether <see cref="Presentation"/> is a new one, and not the one that was given.</summary>
    public bool IsCopy { get; }

    /// <summary>Gets the language, as it was given.</summary>
    public string Language { get; }

    /// <summary>Gets how many paragraphs and alternative texts the presentation has to translate.</summary>
    public int SegmentCount { get; init; }

    /// <summary>Gets how many of them are translated; fewer than <see cref="SegmentCount"/> only in a partial result.</summary>
    public int TranslatedCount { get; init; }

    /// <summary>Gets the texts that still do not fit into their shapes, as the linter finds them (PSL3820).</summary>
    public IReadOnlyList<LintFinding> Findings { get; init; } = [];

    /// <summary>Gets the elements with text that is not translated, because it is out of reach: charts with data in another workbook, with shapes drawn on them or with data labels of their own.</summary>
    public IReadOnlyList<ElementRef> NotTranslated { get; init; } = [];
}
