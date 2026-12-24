// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Json;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// Makes a deck of the files that <see cref="DeckAsCodeExporter"/> writes (spec 40 FR-ENH-021, FR-ENH-023, FR-ENH-406). The files are untrusted: each document has to pass the published schema
/// <c>deck-as-code</c> before anything is made of it, no name leads out of the folder and no link is followed.
/// </summary>
public static class DeckAsCodeImporter
{
    /// <summary>Reads a deck from a folder.</summary>
    /// <param name="folder">The folder. Beside the files of the layout it may only have files and folders whose names start with a period.</param>
    /// <param name="limits">How much is read, or <see langword="null"/> for <see cref="DeckAsCodeLimits.Default"/>.</param>
    /// <returns>The deck.</returns>
    /// <exception cref="ArgumentException"><paramref name="folder"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="System.IO.DirectoryNotFoundException">There is no such folder.</exception>
    /// <exception cref="DeckAsCodeException">A file is missing, too large, a link or not of the layout, or its content is not allowed. The exception names the file and the place.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The files pass the schema, but their markup is no presentation.</exception>
    public static Presentation FromFolder(string folder, DeckAsCodeLimits? limits = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        limits ??= DeckAsCodeLimits.Default;
        limits.Validate();
        return DeckCodeReader.Read(DeckCodeFolder.Read(folder, limits));
    }

    /// <summary>Reads a deck from one JSON document.</summary>
    /// <param name="json">The document.</param>
    /// <param name="findMedia">Returns the content of a media file by its name, for a document that only names them; see <see cref="SingleFileDeck.Media"/>.</param>
    /// <param name="limits">How much is read, or <see langword="null"/> for <see cref="DeckAsCodeLimits.Default"/>.</param>
    /// <returns>The deck.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="DeckAsCodeException">The document is too large or not allowed, or a media file is missing. The exception has the JSON Pointer of the place.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The document passes the schema, but its markup is no presentation.</exception>
    public static Presentation FromSingleFile(string json, Func<string, ReadOnlyMemory<byte>?>? findMedia = null, DeckAsCodeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        limits ??= DeckAsCodeLimits.Default;
        limits.Validate();
        if (json.Length > limits.MaxTotalBytes || Encoding.UTF8.GetByteCount(json) > limits.MaxTotalBytes)
        {
            throw DeckAsCodeException.Create(null, string.Empty, "The document is larger than an import reads.");
        }

        using JsonDocument document = DeckCodeJson.Parse(Encoding.UTF8.GetBytes(json), null);
        return DeckCodeReader.Read(DeckCodeJson.Read(document.RootElement, findMedia, limits));
    }
}
