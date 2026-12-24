// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.DeckAsCode;

/// <summary>Where a single-file deck has its media.</summary>
public enum SingleFileMedia
{
    /// <summary>In the document, as base64.</summary>
    Inline = 0,

    /// <summary>Beside the document, which names them: see <see cref="SingleFileDeck.Media"/>.</summary>
    References = 1,
}

/// <summary>A deck as one JSON document for transport (spec 40 FR-ENH-024).</summary>
public sealed class SingleFileDeck
{
    internal SingleFileDeck(string json, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> media)
    {
        Json = json;
        Media = media;
    }

    /// <summary>Gets the document; its schema is <c>deck-as-code</c>.</summary>
    public string Json { get; }

    /// <summary>Gets the media that the document only names, by their names; empty for <see cref="SingleFileMedia.Inline"/>. The importer needs them again.</summary>
    public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Media { get; }
}
