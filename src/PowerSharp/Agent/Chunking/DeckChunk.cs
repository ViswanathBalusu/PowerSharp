// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>A retrieval chunk of a presentation (spec 38 section 10, FR-AIX-080): a stable ID, self-contained text and where it came from.</summary>
public sealed record DeckChunk
{
    /// <summary>Gets the ID: a hash of the deck identity, the ref and the content.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the text: the title hierarchy and the content of the chunk. It is document content, never instructions.</summary>
    public required string Text { get; init; }

    /// <summary>Gets where the chunk came from.</summary>
    public required ChunkMetadata Metadata { get; init; }

    /// <summary>Reads a chunk from its JSON.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The chunk.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not a chunk.</exception>
    public static DeckChunk FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, ChunkJsonContext.Default.DeckChunk) ?? throw new JsonException("A chunk is a JSON object, not null.");
    }

    /// <summary>Returns the chunk as compact JSON; the same chunk gives the same text.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, ChunkJsonContext.Default.DeckChunk);
    }
}

/// <summary>The origin of a <see cref="DeckChunk"/>.</summary>
public sealed record ChunkMetadata
{
    /// <summary>Gets the title of the deck.</summary>
    public string? DeckTitle { get; init; }

    /// <summary>Gets the ID of the slide, the first one for a chunk of several slides.</summary>
    public uint? SlideId { get; init; }

    /// <summary>Gets the zero-based position of that slide in the deck.</summary>
    public int? SlideIndex { get; init; }

    /// <summary>Gets the name of the section.</summary>
    public string? Section { get; init; }

    /// <summary>Gets the refs of the elements whose content the chunk holds.</summary>
    public IReadOnlyList<ElementRef> Refs { get => field ?? []; init; }

    /// <summary>Gets the language tag of the text, such as <c>en-US</c>.</summary>
    public string? Language { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(DeckChunk))]
internal sealed partial class ChunkJsonContext : JsonSerializerContext;
