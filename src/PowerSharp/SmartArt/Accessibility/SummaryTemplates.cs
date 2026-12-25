// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>The sentences of one category. The place holders are <c>{layout}</c> (the title of the layout), <c>{count}</c> (the visible nodes) and <c>{items}</c>
/// (the texts of the top level); without texts, <c>{items}</c> is left out together with the colon or space before it.</summary>
/// <param name="One">The sentence for one node.</param>
/// <param name="Many">The sentence for any other number.</param>
public sealed record SummaryTemplate(string One, string Many);

/// <summary>The sentences of the alternative text of a diagram, by category; replace them for another language (FR-SMA-271). The defaults are English.</summary>
public sealed record SummaryTemplates
{
    /// <summary>Gets the sentences of lists.</summary>
    public SummaryTemplate List { get; init; } = English("item", "items");

    /// <summary>Gets the sentences of processes.</summary>
    public SummaryTemplate Process { get; init; } = English("step", "steps");

    /// <summary>Gets the sentences of cycles.</summary>
    public SummaryTemplate Cycle { get; init; } = English("stage", "stages");

    /// <summary>Gets the sentences of hierarchies.</summary>
    public SummaryTemplate Hierarchy { get; init; } = English("entry", "entries");

    /// <summary>Gets the sentences of relationships.</summary>
    public SummaryTemplate Relationship { get; init; } = English("item", "items");

    /// <summary>Gets the sentences of matrices.</summary>
    public SummaryTemplate Matrix { get; init; } = English("part", "parts");

    /// <summary>Gets the sentences of pyramids.</summary>
    public SummaryTemplate Pyramid { get; init; } = English("level", "levels");

    /// <summary>Gets the sentences of picture diagrams.</summary>
    public SummaryTemplate Picture { get; init; } = English("item", "items");

    /// <summary>Gets the sentences of custom layouts of no category.</summary>
    public SummaryTemplate Other { get; init; } = English("item", "items");

    internal SummaryTemplate For(SmartArtCategory category)
    {
        return category switch
        {
            SmartArtCategory.List => List,
            SmartArtCategory.Process => Process,
            SmartArtCategory.Cycle => Cycle,
            SmartArtCategory.Hierarchy => Hierarchy,
            SmartArtCategory.Relationship => Relationship,
            SmartArtCategory.Matrix => Matrix,
            SmartArtCategory.Pyramid => Pyramid,
            SmartArtCategory.Picture => Picture,
            _ => Other,
        };
    }

    private static SummaryTemplate English(string one, string many)
    {
        return new SummaryTemplate("{layout} diagram with {count} " + one + ": {items}.", "{layout} diagram with {count} " + many + ": {items}.");
    }
}
