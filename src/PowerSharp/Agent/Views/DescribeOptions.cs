// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// What <see cref="Describer.Describe(Presentation, DescribeOptions?)"/> puts into a <see cref="DeckView"/> (spec 38 section 5.1,
/// FR-AIX-010, FR-AIX-111): the detail level and the filters that restrict the view to the requested subtrees and content.
/// </summary>
/// <remarks>
/// <para>
/// The filters act on the child nodes of the view; the deck node and its deck-level fields (title, slide size, slide count) are always
/// there. <see cref="Scope"/> keeps a node when it lies inside one of the scope refs or on the path from the deck to one of them, so that
/// <c>slide:257/shape:4</c> keeps slide 257 with its slide-level fields and, below it, only shape 4 and its subtree. A <c>section:</c> ref
/// keeps the section and the slides of the section; a <c>notes:</c> ref keeps the notes of that slide and the slide on the way to them.
/// A text range on a scope ref is ignored. <see langword="null"/> or an empty list describes the whole deck. A scope ref that addresses
/// nothing in the deck leaves the view with the deck node only.
/// </para>
/// <para>
/// <see cref="IncludeHidden"/> leaves hidden slides out of the view when <see langword="false"/> (the default): their nodes, their refs in
/// section nodes and their text in deck-level fields. <see cref="IncludeNotes"/> leaves notes pages and notes text out when
/// <see langword="false"/>. Contributors read the options through <see cref="DeckViewNodeBuilder.Options"/>.
/// </para>
/// <para>
/// The token budget (<c>MaxTokens</c>, <c>Tokens</c>, spec 38 section 5.3) and the layout provider (<c>Layout</c>, FR-AIX-213) of the
/// section 5.1 signature are <see cref="MaxTokens"/>, <see cref="Tokens"/> and <see cref="Layout"/>.
/// </para>
/// </remarks>
/// <param name="Detail">The detail level; <see cref="DetailLevel.Content"/> unless given.</param>
/// <param name="Scope">The subtrees to describe, or <see langword="null"/> for the whole deck.</param>
/// <param name="IncludeNotes">Whether notes pages and notes text are described.</param>
/// <param name="IncludeHidden">Whether hidden slides are described.</param>
public sealed record DescribeOptions(
    DetailLevel Detail = DetailLevel.Content,
    IReadOnlyList<ElementRef>? Scope = null,
    bool IncludeNotes = true,
    bool IncludeHidden = false)
{
    /// <summary>Gets the options of a call that passes none: <see cref="DetailLevel.Content"/>, the whole deck, notes, no hidden slides.</summary>
    public static DescribeOptions Default { get; } = new();

    /// <summary>
    /// Gets the contributors that fill the view, or <see langword="null"/> (the default) for <see cref="DeckViewContributors.Default"/>. A host
    /// that adds area contributors passes <see cref="DeckViewContributors.Contributors"/> of the default set followed by its own (FR-AIX-110).
    /// </summary>
    public DeckViewContributors? Contributors { get; init; }

    /// <summary>Gets a value indicating whether <c>chart.summary</c> at <see cref="DetailLevel.Full"/> holds the data table of the chart.</summary>
    public bool ChartDataTables { get; init; }

    /// <summary>
    /// Gets a value indicating whether each entry of the <c>math</c> array of a paragraph also holds <c>unicodeMath</c>, the linear form of the
    /// equation (spec 19 section 12.1).
    /// </summary>
    public bool UnicodeMath { get; init; }

    /// <summary>
    /// Gets a value indicating whether the colors of shapes, text and tables at <see cref="DetailLevel.Full"/> have <c>explain</c>: the base color and
    /// each transform with the color after it (spec 04 section 12.1).
    /// </summary>
    public bool ExplainColors { get; init; }

    /// <summary>Gets the image service that measures the dominant colors of the <c>images</c> catalog at <see cref="DetailLevel.Full"/>; without one they are left out.</summary>
    public PowerSharp.Pictures.IImageProcessingService? Images { get; init; }

    /// <summary>
    /// Gets the token budget of the JSON of the view (spec 38 section 5.3), or <see langword="null"/> for all of it. A budget keeps the outline of
    /// the slides first, then gives their content in turn, cut between paragraphs; what is cut is marked with <c>truncated</c>.
    /// </summary>
    public int? MaxTokens { get; init; }

    /// <summary>Gets the estimator of the budget; <see cref="HeuristicTokenEstimator.Default"/> by default.</summary>
    public ITokenEstimator? Tokens { get; init; }

    /// <summary>
    /// Gets the provider of the fields that need layout (FR-AIX-213), or <see langword="null"/> (the default) for none; those fields are then left
    /// out and the view says <c>"layout": "unavailable"</c>. <c>PowerSharp.Rendering</c> has a provider, <c>RenderingLayoutProvider</c>.
    /// </summary>
    public ILayoutProvider? Layout { get; init; }

    /// <summary>
    /// Gets a value indicating whether the view needs the fields that are measured from the drawn slides (spec 24 section 12.1). The core has none of them:
    /// <see cref="Contributors"/> has to hold a contributor that measures, or the call fails with <c>PSA2401</c>. <c>PowerSharp.Rendering</c> has
    /// <c>presentation.Describe(options, measure: true)</c>, which sets both.
    /// </summary>
    public bool Measure { get; init; }

    /// <summary>Gets the names of fields that a view over its budget leaves out, one after the other, before content is cut.</summary>
    public IReadOnlyList<string>? OmissionOrder { get; init; }
}
