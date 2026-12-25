// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Mcp.Apps;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Mcp.Server;

/// <summary>The resources of spec 39 section 7.1: deck views, slide images and schemas (FR-AIS-090), and the deck viewer (FR-AIS-230).</summary>
internal sealed class ResourceHandler(ToolsetOptions options, SessionLimits limits)
{
    private const string Decks = "powersharp://decks/";
    private const string Schemas = "powersharp://schemas/";
    private const string Slides = "/slides/";
    private const string Image = "/image";
    private const string View = "/view";
    private const string Code = "/code";
    private const long MaxExportBytes = 64L * 1024 * 1024;
    private const string DetailQuery = "?detail=";

    /// <summary>Lists the views of the open decks, the deck viewer, then the schemas. The list depends on the principal.</summary>
    internal static McpPage<McpResource> List(PresentationSession session, string? cursor)
    {
        var resources = new List<McpResource>();
        foreach (OpenDeckInfo deck in session.GetDecks())
        {
            resources.Add(ViewLink(deck.Deck) with { Title = deck.Name is { Length: > 0 } name ? MessageText.Sanitize(name) : "Deck view" });
        }

        resources.Add(DeckViewerResource.Resource);
        McpResource schema = Catalog.Templates[2];
        foreach (string name in PresentationResources.SchemaNames)
        {
            resources.Add(schema with { Uri = Schemas + name, Name = name, Title = name, Description = "The JSON Schema " + name + "." });
        }

        return CacheMetadata.Page(resources, cursor, CacheMetadata.Deck);
    }

    internal static McpPage<McpResource> ListTemplates(string? cursor)
    {
        return CacheMetadata.Page(Catalog.Templates, cursor, CacheMetadata.Shared);
    }

    internal static McpResource ViewLink(DeckHandle deck)
    {
        return Catalog.Templates[0] with { Uri = Decks + deck + View, Description = "The slides, shapes and texts of the deck as JSON." };
    }

    internal static McpResource ImageLink(DeckHandle deck, uint slide)
    {
        return Catalog.Templates[1] with { Uri = Decks + deck + Slides + slide.ToString(CultureInfo.InvariantCulture) + Image, Description = "The slide as a PNG image." };
    }

    /// <summary>Gets the link to the deck as code, which has no budget as the result of <c>export_deck_as_code</c> has.</summary>
    internal static McpResource CodeLink(DeckHandle deck)
    {
        return Catalog.Templates[4] with { Uri = Decks + deck + Code, Description = "The whole deck as the JSON document that import_deck_as_code reads." };
    }

    /// <summary>Finds the deck of a resource that changes with a deck.</summary>
    internal static bool TryGetDeck(string uri, out DeckHandle deck)
    {
        return TryParseCode(uri, out deck) || TryParse(uri, out deck, out _, out _);
    }

    internal async ValueTask<McpResourceContent> ReadAsync(PresentationSession session, string uri, CancellationToken cancellationToken)
    {
        if (uri.StartsWith(Schemas, StringComparison.Ordinal))
        {
            return PresentationResources.TryGetSchema(uri[Schemas.Length..], out string? schema)
                ? new McpResourceContent(uri, "application/schema+json", schema, default, CacheMetadata.Shared)
                : throw ErrorMapping.UnknownResource(uri);
        }

        if (uri == DeckViewerResource.Uri)
        {
            return DeckViewerResource.Content;
        }

        // The same answer for a deck that is not open and for the deck of somebody else.
        if (TryParseCode(uri, out DeckHandle whole) && session.Contains(whole))
        {
            ToolOutcome code = await limits.RunAsync(token => PresentationResources.ReadCodeAsync(session, whole, (int)MaxExportBytes, token), cancellationToken).ConfigureAwait(false);
            return code.IsError ? throw ErrorMapping.UnknownResource(uri) : new McpResourceContent(uri, "application/json", code.Json, default, CacheMetadata.Deck);
        }

        if (!TryParse(uri, out DeckHandle deck, out string? slide, out string? detail) || !session.Contains(deck))
        {
            throw ErrorMapping.UnknownResource(uri);
        }

        ToolOutcome outcome = await limits.RunAsync(
            token => PresentationResources.ReadAsync(options with { Session = session }, deck, slide, detail, token), cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            throw ErrorMapping.UnknownResource(uri);
        }

        return outcome.Images.Count == 0
            ? new McpResourceContent(uri, "application/json", outcome.Json, default, CacheMetadata.Deck)
            : new McpResourceContent(uri, outcome.Images[0].MediaType, null, outcome.Images[0].Data, CacheMetadata.Deck);
    }

    /// <summary>Gets the link to a file that was exported.</summary>
    internal static McpResource ExportLink(string uri, ExportedFile file)
    {
        return Catalog.Templates[3] with { Uri = uri, Description = "The exported file.", MediaType = file.MediaType };
    }

    /// <summary>Reads a file that was exported, through the sandbox, as long as it is the one that was written.</summary>
    /// <param name="sandbox">The allowed directories of the principal.</param>
    /// <param name="file">The file, or <see langword="null"/> when the session has no such link.</param>
    /// <param name="uri">The address.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content.</returns>
    internal static async ValueTask<McpResourceContent> ReadExportAsync(PathSandbox sandbox, ExportedFile? file, string uri, CancellationToken cancellationToken)
    {
        // The answer is one message in memory; a greater file is read from the directory.
        if (file is null || file.Length > MaxExportBytes)
        {
            throw ErrorMapping.UnknownResource(uri);
        }

        try
        {
            FileStream stream = await sandbox.OpenInputAsync(file.Path, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                if (stream.Length != file.Length || File.GetLastWriteTimeUtc(stream.SafeFileHandle) != file.Written)
                {
                    throw ErrorMapping.UnknownResource(uri);
                }

                byte[] content = new byte[file.Length];
                await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
                return new McpResourceContent(uri, file.MediaType, null, content, CacheMetadata.Deck);
            }
        }
        catch (Exception exception) when (exception is ToolFailureException or IOException or UnauthorizedAccessException)
        {
            throw ErrorMapping.UnknownResource(uri);
        }
    }

    private static bool TryParseCode(string uri, out DeckHandle deck)
    {
        deck = default;
        return uri.StartsWith(Decks, StringComparison.Ordinal) && uri.EndsWith(Code, StringComparison.Ordinal) && uri.Length > Decks.Length + Code.Length
            && DeckHandle.TryParse(uri[Decks.Length..^Code.Length], out deck);
    }

    // Exactly the forms of the templates; anything else is unknown.
    private static bool TryParse(string uri, out DeckHandle deck, out string? slide, out string? detail)
    {
        deck = default;
        slide = null;
        detail = null;
        if (!uri.StartsWith(Decks, StringComparison.Ordinal))
        {
            return false;
        }

        string rest = uri[Decks.Length..];
        int slash = rest.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0 || !DeckHandle.TryParse(rest[..slash], out deck))
        {
            return false;
        }

        rest = rest[slash..];
        if (rest.StartsWith(Slides, StringComparison.Ordinal) && rest.EndsWith(Image, StringComparison.Ordinal) && rest.Length > Slides.Length + Image.Length)
        {
            string id = rest[Slides.Length..^Image.Length];
            slide = "slide:" + id;
            return uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) && number.ToString(CultureInfo.InvariantCulture) == id;
        }

        if (!rest.StartsWith(View, StringComparison.Ordinal))
        {
            return false;
        }

        rest = rest[View.Length..];
        detail = rest.StartsWith(DetailQuery, StringComparison.Ordinal) ? rest[DetailQuery.Length..] : null;
        return rest.Length == 0 || IsDetail(detail);
    }

    private static bool IsDetail([NotNullWhen(true)] string? detail)
    {
        return detail is "outline" or "content" or "layout" or "style" or "full";
    }
}
