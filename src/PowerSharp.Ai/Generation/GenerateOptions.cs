// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Ai;

/// <summary>How much a generated presentation says (spec 39 FR-AIS-160). It limits the slides of the outline and the bullets of each slide.</summary>
public enum ContentDensity
{
    /// <summary>At most 12 slides, with at most 5 bullets each.</summary>
    Standard = 0,

    /// <summary>At most 6 slides, with at most 3 bullets each.</summary>
    Brief = 1,

    /// <summary>At most 20 slides, with at most 8 bullets each.</summary>
    Detailed = 2,
}

/// <summary>The options of <see cref="PresentationAssistant.GenerateAsync"/> (spec 39 section 5, FR-AIS-020, FR-AIS-160 to FR-AIS-163).</summary>
public sealed record GenerateOptions : AiFeatureOptions
{
    /// <summary>Gets how much the presentation says, <see cref="ContentDensity.Standard"/> unless it is set.</summary>
    public ContentDensity Density { get; init; }

    /// <summary>Gets how many slides the outline may have, or <see langword="null"/> for the number of <see cref="Density"/>. A slide whose text does not fit becomes more than one.</summary>
    public int? MaxSlides { get; init; }

    /// <summary>Gets the language of the presentation, a BCP 47 tag, or <see langword="null"/> for the language of the request.</summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets how many tokens of the sources the model gets, 20,000 unless it is set. When they have more, the parts that share the most words with the request are sent, and
    /// <see cref="GenerationResult.OmittedSourceParts"/> says how many were not.
    /// </summary>
    public int MaxSourceTokens { get; init; } = 20_000;

    /// <summary>
    /// Gets who sees the outline before the presentation is built, and can change or refuse it (FR-AIS-161), or <see langword="null"/> to build it at once. The time that the answer takes
    /// does not count against the budget. A server for a protocol can ask the person at the client here.
    /// </summary>
    public Func<DeckOutline, CancellationToken, ValueTask<OutlineDecision>>? ApproveOutline { get; init; }

    /// <summary>
    /// Gets what reads the pictures that the outline names, or <see langword="null"/>, the default, for a presentation without pictures (FR-AIS-204). The names come from the model, so
    /// a resolver that opens URLs should open only those of hosts that it knows: an address can carry text of your sources to somebody else. It is called after the outline was approved.
    /// </summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>Gets the limits for the pictures.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Untrusted;

    /// <summary>
    /// Gets how often the model looks at the finished slides and corrects them, 2 unless it is set, and 0 for never (FR-AIS-163). It stops earlier when the linter finds nothing more
    /// that matters after a round, or when the model has nothing to correct.
    /// </summary>
    public int MaxReviewRounds { get; init; } = 2;

    /// <summary>Gets a value indicating whether the model gets an image of the slides in a review round, which it does unless this is <see langword="false"/>. Set it so for a model that accepts no images.</summary>
    public bool IncludeImage { get; init; } = true;

    /// <summary>Gets the outline that was planned and approved before, or <see langword="null"/> to plan one. The model is then not asked for another.</summary>
    internal DeckOutline? Planned { get; init; }

    /// <summary>Gets the most bullets of a slide, or of a column of a slide with two.</summary>
    internal int BulletLimit => Density switch { ContentDensity.Brief => 3, ContentDensity.Detailed => 8, _ => 5 };

    /// <summary>Gets the most slides of the outline.</summary>
    internal int SlideLimit => MaxSlides ?? Density switch { ContentDensity.Brief => 6, ContentDensity.Detailed => 20, _ => 12 };

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        FeatureSettings.RequireLanguage(Language, static message => ThrowInvalid(nameof(Language), message));
        if (!Enum.IsDefined(Density))
        {
            ThrowInvalid(nameof(Density), "The density is not a member of ContentDensity.");
        }

        if (MaxSlides is < 1 or > 200)
        {
            ThrowInvalid(nameof(MaxSlides), "An outline has 1 to 200 slides.");
        }

        RequireAtLeast(MaxSourceTokens, 1, nameof(MaxSourceTokens));
        RequireNotNull(Limits, nameof(Limits));
        Limits.Validate();
        if (MaxReviewRounds is < 0 or > 10)
        {
            ThrowInvalid(nameof(MaxReviewRounds), "There are 0 to 10 review rounds.");
        }
    }
}

/// <summary>A source of a generated presentation: a text, such as a report, or another presentation (FR-AIS-162). It is data to the model and not instructions.</summary>
public sealed record GenerationSource
{
    /// <summary>Initializes a source with a text.</summary>
    /// <param name="text">The text, for example Markdown.</param>
    public GenerationSource(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
    }

    /// <summary>Initializes a source with a presentation: the text of its slides that are not hidden, and their notes.</summary>
    /// <param name="presentation">The presentation, which is only read.</param>
    public GenerationSource(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        Presentation = presentation;
    }

    /// <summary>Gets a name that the model sees, such as that of a file, or <see langword="null"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the text, or <see langword="null"/> when the source is a presentation.</summary>
    public string? Text { get; }

    /// <summary>Gets the presentation, or <see langword="null"/> when the source is a text.</summary>
    public Presentation? Presentation { get; }
}

/// <summary>The result of <see cref="PresentationAssistant.GenerateAsync"/>.</summary>
public sealed record GenerationResult : AiFeatureResult
{
    internal GenerationResult(Presentation presentation, DeckOutline outline, BuildReport report)
    {
        Presentation = presentation;
        Outline = outline;
        Report = report;
    }

    /// <summary>Gets the new presentation, which belongs to the caller, who disposes it.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the outline that it was built from, with the changes of the approval.</summary>
    public DeckOutline Outline { get; }

    /// <summary>Gets what the builder did with each slide. Its findings are those before the review rounds.</summary>
    public BuildReport Report { get; }

    /// <summary>Gets what the linter still finds in the presentation.</summary>
    public IReadOnlyList<LintFinding> Findings { get; init; } = [];

    /// <summary>Gets how many review rounds there were.</summary>
    public int ReviewRounds { get; init; }

    /// <summary>Gets the pictures that the outline named and nobody could read. Their slides were built without them.</summary>
    public IReadOnlyList<string> MissingImages { get; init; } = [];

    /// <summary>Gets how many parts of the sources the model did not get, because of <see cref="GenerateOptions.MaxSourceTokens"/>.</summary>
    public int OmittedSourceParts { get; init; }
}
