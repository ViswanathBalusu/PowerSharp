// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.DeckAsCode;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="ExportDeckAsCodeTool"/> answers: a deck as code, or the error of the request.</summary>
public sealed class ExportDeckAsCodeResult
{
    internal ExportDeckAsCodeResult(SingleFileDeck? deck, SingleFileMedia? media, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Deck = deck;
        Media = media;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the document of the schema <c>deck-as-code</c> and the media beside it, or <see langword="null"/> when there is an error.</summary>
    public SingleFileDeck? Deck { get; }

    /// <summary>Gets where the media are: in the document if it is not too long with them, otherwise in <see cref="SingleFileDeck.Media"/>. <see langword="null"/> when there is an error.</summary>
    public SingleFileMedia? Media { get; }

    /// <summary>Gets <c>PSA3806</c> when the limit is no positive number or the deck is longer even without its media, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request: <c>/maxBytes</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>exportDeckAsCode</c> (spec 40 FR-ENH-024, FR-ENH-903): gives a deck as one JSON document within a size limit. A host resolves deck handles to presentations.
/// </summary>
public static class ExportDeckAsCodeTool
{
    /// <summary>The most bytes of the document when the request has no limit: 4 MiB.</summary>
    public const int DefaultMaxBytes = 4 << 20;

    /// <summary>Exports a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="maxBytes">The most bytes of the document as UTF-8, or <see langword="null"/> for <see cref="DefaultMaxBytes"/>.</param>
    /// <returns>The document, or the error. A document is never cut, because a part of one is no deck.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static ExportDeckAsCodeResult Run(Presentation presentation, int? maxBytes = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        int most = maxBytes ?? DefaultMaxBytes;
        if (most < 1)
        {
            return Error("The limit is not a positive number of bytes.");
        }

        SingleFileDeck named = DeckAsCodeExporter.ToSingleFile(presentation, SingleFileMedia.References);
        long length = Encoding.UTF8.GetByteCount(named.Json);
        if (length > most)
        {
            return Error(string.Create(CultureInfo.InvariantCulture, $"The deck has {length} bytes without its media, and the limit is {most}. Read it in parts with get_deck_view."));
        }

        // Base64 has four characters for three bytes.
        long whole = length + named.Media.Values.Sum(static media => (media.Length + 2L) / 3 * 4);
        if (named.Media.Count == 0 || whole > most)
        {
            return new ExportDeckAsCodeResult(named, named.Media.Count == 0 ? SingleFileMedia.Inline : SingleFileMedia.References, null, null, null);
        }

        SingleFileDeck inline = DeckAsCodeExporter.ToSingleFile(presentation);
        return Encoding.UTF8.GetByteCount(inline.Json) <= most
            ? new ExportDeckAsCodeResult(inline, SingleFileMedia.Inline, null, null, null)
            : new ExportDeckAsCodeResult(named, SingleFileMedia.References, null, null, null);
    }

    private static ExportDeckAsCodeResult Error(string message)
    {
        return new ExportDeckAsCodeResult(null, null, PsaCodes.ValueOutOfRange, "/maxBytes", PsaCodes.Format(PsaCodes.ValueOutOfRange, message));
    }
}
