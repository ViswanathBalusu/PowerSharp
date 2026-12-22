// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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

    /// <summary>Gets the most tokens of one chunk, or <see langword="null"/> for no limit.</summary>
    public int? MaxTokens { get; init; }

    /// <summary>Gets the number of tokens that a part of a split chunk repeats from the part before it (FR-AIX-191).</summary>
    public int OverlapTokens { get; init; }

    /// <summary>Gets a value indicating whether speaker notes are part of the text.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether hidden slides are chunked.</summary>
    public bool IncludeHidden { get; init; }
}
