// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>What one chunk covers.</summary>
public enum ChunkStrategy
{
    /// <summary>One chunk for each slide.</summary>
    Slide,

    /// <summary>One chunk for each section.</summary>
    Section,

    /// <summary>One chunk for each group of shapes.</summary>
    ShapeGroup,
}

/// <summary>The options of <c>DeckChunker</c> (spec 38 section 10).</summary>
public sealed record ChunkOptions
{
    /// <summary>Gets what one chunk covers; a slide unless given.</summary>
    public ChunkStrategy Strategy { get; init; }

    /// <summary>
    /// Gets what identifies the deck in the IDs of the chunks, such as the key of the document in the index, or <see langword="null"/> to use the identifier or the
    /// creation date of the deck. Give one when decks are copies of each other.
    /// </summary>
    public string? DeckId { get; init; }

    /// <summary>
    /// Gets the most tokens of one chunk, or <see langword="null"/> for no limit. Longer text is split between paragraphs, and a paragraph that is too long alone between
    /// words (FR-AIX-191). Only a limit that is too small for a single character is exceeded.
    /// </summary>
    public int? MaxTokens { get; init; }

    /// <summary>
    /// Gets the most tokens that a part of a split chunk repeats from the part before it: whole paragraphs that fit, or else the last words. It is smaller than
    /// <see cref="MaxTokens"/>, and the overlap is left out where the next paragraph needs the room.
    /// </summary>
    public int OverlapTokens { get; init; }

    /// <summary>Gets what counts the tokens; <see cref="HeuristicTokenEstimator.Default"/> by default.</summary>
    public ITokenEstimator? Tokens { get; init; }

    /// <summary>Gets a value indicating whether speaker notes are part of the text.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether hidden slides are chunked.</summary>
    public bool IncludeHidden { get; init; }
}
