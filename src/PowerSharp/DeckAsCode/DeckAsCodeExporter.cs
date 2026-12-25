// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// Writes a deck as text files that people and version control compare (spec 40 section 4.2): the names, texts, places and common formats of the shapes as JSON, and everything else as markup, so that
/// <see cref="DeckAsCodeImporter"/> makes the same deck again.
/// </summary>
/// <remarks>The files are plain text, also when the presentation has a password or was opened with an OpenPGP key.</remarks>
/// <example>
/// <code>DeckAsCodeExporter.ToFolder(presentation, "deck");
/// using Presentation again = DeckAsCodeImporter.FromFolder("deck");</code>
/// </example>
public static class DeckAsCodeExporter
{
    /// <summary>
    /// Writes a deck to a folder: <c>deck.json</c>, <c>slides/NNNN-&lt;slideId&gt;.json</c>, <c>layouts/</c>, <c>masters/</c>, <c>themes/</c> and <c>media/&lt;sha256&gt;.&lt;ext&gt;</c>. The file of a slide
    /// depends only on that slide, so another export changes only the files of what changed.
    /// </summary>
    /// <param name="presentation">The deck, which stays as it is.</param>
    /// <param name="folder">The folder. It is made when it is missing. Files of an earlier export that the deck does not have any more are deleted; other files stay.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="folder"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="DeckAsCodeException">A file or folder of the layout is a link, which could lead out of the folder.</exception>
    /// <exception cref="System.IO.IOException">A file cannot be written.</exception>
    public static void ToFolder(Presentation presentation, string folder)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        DeckCodeFolder.Write(DeckCodeWriter.Write(presentation), folder);
    }

    /// <summary>Writes a deck as one JSON document.</summary>
    /// <param name="presentation">The deck, which stays as it is.</param>
    /// <param name="media">Where the media are.</param>
    /// <returns>The document and, for <see cref="SingleFileMedia.References"/>, the media.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="media"/> is not a defined value.</exception>
    public static SingleFileDeck ToSingleFile(Presentation presentation, SingleFileMedia media = SingleFileMedia.Inline)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (media is not (SingleFileMedia.Inline or SingleFileMedia.References))
        {
            throw new ArgumentOutOfRangeException(nameof(media), media, "The value is not defined.");
        }

        DeckCode code = DeckCodeWriter.Write(presentation);
        bool isInline = media == SingleFileMedia.Inline;
        var document = new DeckAsCodeContract
        {
            SchemaVersion = DeckCode.SchemaVersion,
            Deck = code.Deck,
            Pages = code.Pages,
            Media = code.Media.ToDictionary(
                static file => file.Key,
                file => isInline ? new MediaContract { Data = Convert.ToBase64String(file.Value.Span) } : new MediaContract { Blob = "sha256:" + file.Key[..64], Size = file.Value.Length }),
        };
        return new SingleFileDeck(
            Encoding.UTF8.GetString(CanonicalJsonWriter.Write(document, DeckAsCodeJsonContext.Default.DeckAsCodeContract)),
            isInline ? ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty : new ReadOnlyDictionary<string, ReadOnlyMemory<byte>>(code.Media));
    }
}
