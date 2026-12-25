// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.GenerateAltTextAsync"/> (spec 39 section 5, FR-AIS-030, FR-AIS-170). The model has to accept images.</summary>
public sealed record AltTextOptions : AiFeatureOptions
{
    /// <summary>The longest text that a presentation can hold.</summary>
    private const int LongestText = 4_000;

    /// <summary>Gets the language of the texts, a BCP 47 tag, or <see langword="null"/> for the language of each slide.</summary>
    public string? Language { get; init; }

    /// <summary>Gets how many characters a text may have, 250 unless it is set. A longer one goes back to the model.</summary>
    public int MaxLength { get; init; } = 250;

    /// <summary>Gets how sure the model has to be, from 0 to 1, that an element is only decoration before it is marked as such; 0.9 unless it is set. Below that the element gets a text.</summary>
    public double DecorativeConfidence { get; init; } = 0.9;

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        FeatureSettings.RequireLanguage(Language, static message => ThrowInvalid(nameof(Language), message));
        if (MaxLength is < 1 or > LongestText)
        {
            ThrowInvalid(nameof(MaxLength), "A text has 1 to 4,000 characters.");
        }

        if (!(DecorativeConfidence is >= 0 and <= 1))
        {
            ThrowInvalid(nameof(DecorativeConfidence), "The confidence is from 0 to 1.");
        }
    }
}

/// <summary>The result of <see cref="PresentationAssistant.GenerateAltTextAsync"/>.</summary>
public sealed record AltTextResult : AiFeatureResult
{
    /// <summary>Gets the elements that got an alternative text.</summary>
    public IReadOnlyList<ElementRef> Described { get; init; } = [];

    /// <summary>Gets the elements that were marked as decoration.</summary>
    public IReadOnlyList<ElementRef> MarkedDecorative { get; init; } = [];

    /// <summary>Gets the elements that still need a text; there are some only in a partial result.</summary>
    public IReadOnlyList<ElementRef> NotDescribed { get; init; } = [];
}
