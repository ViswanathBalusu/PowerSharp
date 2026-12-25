// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.DeckAsCode;

/// <summary>Reads the JSON of a deck as code: every document passes the published schema before anything is made of it (spec 40 FR-ENH-023, FR-ENH-406).</summary>
internal static class DeckCodeJson
{
    private static readonly JsonDocumentOptions s_strict = new() { AllowDuplicateProperties = false, MaxDepth = 256 };

    private static readonly JsonSchemaLimits s_limits = new() { MaxSteps = 1_000_000_000 };

    /// <summary>Reads one document. The caller disposes it. A byte order mark, which some editors write, is no part of it.</summary>
    public static JsonDocument Parse(ReadOnlyMemory<byte> utf8, string? file)
    {
        if (utf8.Span.StartsWith("\uFEFF"u8))
        {
            utf8 = utf8[3..];
        }

        try
        {
            return JsonDocument.Parse(utf8, s_strict);
        }
        catch (JsonException exception)
        {
            throw DeckAsCodeException.Create(file, string.Empty, "It is no valid JSON: " + exception.Message, exception);
        }
    }

    /// <summary>Checks the files of a folder and reads them.</summary>
    /// <param name="deck">The document of <c>deck.json</c>.</param>
    /// <param name="pages">The documents of the pages by their paths.</param>
    public static (DeckDocumentContract Deck, SortedDictionary<string, PageDocumentContract> Pages) Read(JsonElement deck, IReadOnlyDictionary<string, JsonElement> pages)
    {
        // The schema is that of the single file, so each file is checked as a member of one.
        Check(Wrap(deck, null, null), Split);
        var read = new SortedDictionary<string, PageDocumentContract>(StringComparer.Ordinal);
        foreach ((string path, JsonElement page) in pages)
        {
            Check(Wrap(null, page, path), Split);
            read.Add(path, As(page, DeckAsCodeJsonContext.Default.PageDocumentContract, path));
        }

        return (As(deck, DeckAsCodeJsonContext.Default.DeckDocumentContract, DeckCode.DeckFile), read);
    }

    /// <summary>Checks a single-file deck and reads it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="findMedia">Returns the content of a media file that the document only names, or <see langword="null"/>.</param>
    /// <param name="limits">The limits.</param>
    public static DeckCode Read(JsonElement document, Func<string, ReadOnlyMemory<byte>?>? findMedia, DeckAsCodeLimits limits)
    {
        Check(document, static pointer => (null, pointer));
        DeckAsCodeContract deck = As(document, DeckAsCodeJsonContext.Default.DeckAsCodeContract, null);
        if (deck.Pages.Count + (deck.Media?.Count ?? 0) >= limits.MaxFiles)
        {
            throw DeckAsCodeException.Create(null, "/pages", "It has more files than an import reads.");
        }

        var media = new SortedDictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        long total = 0;
        foreach ((string name, MediaContract file) in deck.Media ?? new Dictionary<string, MediaContract>())
        {
            string pointer = "/media/" + name;
            if (!DeckCode.IsMediaName(name))
            {
                throw DeckAsCodeException.Create(null, pointer, "It is not the name of a media file.");
            }

            ReadOnlyMemory<byte> content;
            if (file.Data is { } data)
            {
                if (!Base64.IsValid(data))
                {
                    throw DeckAsCodeException.Create(null, pointer + "/data", "It is no base64.");
                }

                content = Convert.FromBase64String(data);
            }
            else
            {
                content = findMedia?.Invoke(name) ?? throw DeckAsCodeException.Create(null, pointer, "The content is not in the document, and nothing else has it.");
            }

            total += content.Length;
            if (total > limits.MaxTotalBytes)
            {
                throw DeckAsCodeException.Create(null, pointer, "The media are larger than an import reads.");
            }

            CheckHash(name, content, null, pointer);
            media.Add(name, content);
        }

        if (deck.Pages.Keys.FirstOrDefault(static path => !DeckCode.IsPagePath(path)) is { } wrong)
        {
            throw DeckAsCodeException.Create(null, "/pages/" + wrong.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal), "It is not the path of a page file.");
        }

        return new DeckCode { Deck = deck.Deck, Pages = new SortedDictionary<string, PageDocumentContract>(deck.Pages, StringComparer.Ordinal), Media = media };
    }

    /// <summary>The name of a media file is the hash of its content, so a changed or damaged file is found.</summary>
    public static void CheckHash(string name, ReadOnlyMemory<byte> content, string? file, string pointer)
    {
        if (!name.StartsWith(Convert.ToHexStringLower(SHA256.HashData(content.Span)), StringComparison.Ordinal))
        {
            throw DeckAsCodeException.Create(file, pointer, "The content does not have the SHA-256 that is its name.");
        }
    }

    private static T As<T>(JsonElement element, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type, string? file)
        where T : class
    {
        try
        {
            return element.Deserialize(type) ?? throw DeckAsCodeException.Create(file, string.Empty, "It is empty.");
        }
        catch (JsonException exception)
        {
            throw DeckAsCodeException.Create(file, string.Empty, exception.Message, exception);
        }
    }

    private static void Check(JsonElement document, Func<string, (string? File, string Pointer)> placeOf)
    {
        JsonSchemaValidationResult result;
        try
        {
            result = DeckAsCodeSchema.Validator(s_limits).Validate(document);
        }
        catch (InvalidOperationException exception)
        {
            // An escape for one half of a character is valid JSON, but no text.
            throw DeckAsCodeException.Create(null, string.Empty, "It has a text that is no valid Unicode: " + exception.Message, exception);
        }

        if (result.IsValid)
        {
            return;
        }

        JsonSchemaViolation first = result.Violations[0];
        (string? file, string pointer) = placeOf(first.InstancePointer);
        throw DeckAsCodeException.Create(file, pointer, first.Message);
    }

    // "/pages/slides~10001-256.json/shapes/0" is "/shapes/0" of the file "slides/0001-256.json".
    private static (string? File, string Pointer) Split(string pointer)
    {
        const string Deck = "/deck";
        const string Pages = "/pages/";
        if (pointer.StartsWith(Deck, StringComparison.Ordinal))
        {
            return (DeckCode.DeckFile, pointer[Deck.Length..]);
        }

        if (!pointer.StartsWith(Pages, StringComparison.Ordinal))
        {
            return (null, pointer);
        }

        int end = pointer.IndexOf('/', Pages.Length);
        string file = end < 0 ? pointer[Pages.Length..] : pointer[Pages.Length..end];
        return (file.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal), end < 0 ? string.Empty : pointer[end..]);
    }

    private static JsonElement Wrap(JsonElement? deck, JsonElement? page, string? path)
    {
        var text = new StringBuilder("{\"schemaVersion\":1,\"deck\":");
        _ = text.Append(deck is { } own ? own.GetRawText() : """{"schemaVersion":1,"contentType":"application/xml","markup":"<p/>"}""").Append(",\"pages\":{");
        if (page is { } element)
        {
            _ = text.Append('"').Append(path).Append("\":").Append(element.GetRawText());
        }

        return JsonElement.Parse(text.Append("}}").ToString(), s_strict);
    }
}
