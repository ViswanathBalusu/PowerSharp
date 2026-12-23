// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;

namespace PowerSharp.Mcp.Server;

/// <summary>The tools that manage the open decks of the principal (FR-AIS-100). They exist only here: in process the host manages its session itself.</summary>
internal static class SessionTools
{
    internal const string InfoProperties = """
        "deck": { "type": "string", "description": "Handle of the deck." },
        "name": { "type": "string", "description": "The name in lists." },
        "version": { "type": "integer", "description": "The version of the deck." },
        "slideCount": { "type": "integer", "description": "The number of slides." },
        "isModified": { "type": "boolean", "description": "Whether there are changes that were not saved." }
        """;

    internal static IEnumerable<AIFunction> Create(ToolsetOptions options, PathSandbox sandbox)
    {
        yield return new OpenPresentationTool(options, sandbox);
        yield return new CreatePresentationTool(options);
        if (!options.ReadOnly)
        {
            yield return new SavePresentationTool(options, sandbox);
        }

        yield return new ClosePresentationTool(options);
        yield return new ListOpenPresentationsTool(options);
    }

    internal static void Write(Utf8JsonWriter writer, OpenDeckInfo deck)
    {
        writer.WriteString("deck", deck.Deck.ToString());
        ToolJson.WriteOptional(writer, "name", deck.Name);
        writer.WriteNumber("version", deck.Version);
        writer.WriteNumber("slideCount", deck.SlideCount);
        writer.WriteBoolean("isModified", deck.IsModified);
    }

    internal static ToolOutcome Describe(PresentationSession session, DeckHandle deck)
    {
        OpenDeckInfo info = session.GetDecks().FirstOrDefault(item => item.Deck == deck) ?? throw new ToolFailureException(ToolError.NoDeck(deck.ToString()));
        return new ToolOutcome(ToolJson.Write(writer => Write(writer, info))) { Deck = deck };
    }
}

/// <summary><c>open_presentation</c>.</summary>
internal sealed class OpenPresentationTool(ToolsetOptions options, PathSandbox sandbox)
    : Tool<OpenArguments>(s_definition, options, SessionToolJsonContext.Default.OpenArguments)
{
    private static readonly ToolDefinition s_definition = new(
        "open_presentation",
        "Open presentation",
        "Opens a presentation file and returns the handle that other tools take as deck. Example: {\"path\":\"reports/q3.pptx\"}",
        ToolSchemas.Input(
            """
            "path": { "type": "string", "minLength": 1, "maxLength": 4096, "description": "Path of the file, relative to the directory of the server or absolute, below an allowed directory." },
            "name": { "type": "string", "maxLength": 200, "description": "A name for lists of open decks; the file name by default." }
            """,
            "\"path\""),
        ToolSchemas.Output(SessionTools.InfoProperties, "\"deck\",\"version\",\"slideCount\",\"isModified\""),
        new ToolAnnotations(ReadOnly: true, Destructive: false, Idempotent: false, OpenWorld: false));

    private protected override async ValueTask<ToolOutcome> RunAsync(OpenArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        string path = await sandbox.ResolveInputAsync(arguments.Path, cancellationToken).ConfigureAwait(false);
        long limit = Session.Options.Limits.MaxInputBytes;
        try
        {
            using var file = new FileStream(
                path,
                new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
            if (!file.CanSeek || file.Length > limit)
            {
                string bytes = PowerSharp.Primitives.Diagnostics.MessageText.Invariant(limit);
                throw new ToolFailureException(ToolError.Of("PSA0505", "The limit is " + bytes + " bytes.") with { Pointer = "/path", Expected = [bytes + " bytes"] });
            }

            // Again, now that the file is open: a link that was put in its place after the first check does not get through.
            _ = await sandbox.ResolveInputAsync(arguments.Path, cancellationToken).ConfigureAwait(false);
            DeckHandle deck = await Session.OpenAsync(file, arguments.Name ?? Path.GetFileName(path), cancellationToken: cancellationToken).ConfigureAwait(false);
            return SessionTools.Describe(Session, deck);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The message of the exception has the full path.
            throw new ToolFailureException(ToolError.Of("PSA0504", "The file cannot be read.") with { Pointer = "/path", Hint = "Another program may be using it. Try again, or use another file." });
        }
    }
}

/// <summary><c>create_presentation</c>.</summary>
internal sealed class CreatePresentationTool(ToolsetOptions options) : Tool<CreateArguments>(s_definition, options, SessionToolJsonContext.Default.CreateArguments)
{
    private static readonly ToolDefinition s_definition = new(
        "create_presentation",
        "Create presentation",
        "Makes an empty presentation without slides and returns its handle. build_from_outline makes one with slides. Example: {\"name\":\"Q3 results\"}",
        ToolSchemas.Input("""
            "name": { "type": "string", "maxLength": 200, "description": "A name for lists of open decks." }
            """),
        ToolSchemas.Output(SessionTools.InfoProperties, "\"deck\",\"version\",\"slideCount\",\"isModified\""),
        new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: false, OpenWorld: false));

    private protected override async ValueTask<ToolOutcome> RunAsync(CreateArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return SessionTools.Describe(Session, await Session.CreateAsync(arguments.Name, cancellationToken: cancellationToken).ConfigureAwait(false));
    }
}

/// <summary><c>save_presentation</c>. Replacing a file is destructive (decision D-140).</summary>
internal sealed class SavePresentationTool(ToolsetOptions options, PathSandbox sandbox)
    : Tool<SaveArguments>(s_definition, options, SessionToolJsonContext.Default.SaveArguments)
{
    private const string FileExists = "PSA3902";

    private static readonly ToolDefinition s_definition = new(
        "save_presentation",
        "Save presentation",
        "Saves a deck to a file; the extension chooses the format, such as .pptx. An existing file is replaced only with overwrite. Example: {\"path\":\"reports/q3-new.pptx\"}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            "path": { "type": "string", "minLength": 1, "maxLength": 4096, "description": "Path of the file, relative to the directory of the server or absolute, below an allowed directory." },
            "overwrite": { "type": "boolean", "default": false, "description": "Whether a file that exists is replaced." }
            """,
            "\"path\""),
        ToolSchemas.Output(
            """
            "deck": { "type": "string", "description": "Handle of the deck." },
            "path": { "type": "string", "description": "The path as given." },
            "format": { "type": "string", "description": "The format of the file." },
            "bytes": { "type": "integer", "description": "The size of the file." },
            "replaced": { "type": "boolean", "description": "Whether a file was replaced." },
            "version": { "type": "integer", "description": "The version of the deck that was saved." }
            """,
            "\"deck\",\"path\",\"format\",\"bytes\",\"replaced\",\"version\""),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: true, OpenWorld: false));

    private protected override async ValueTask<ToolOutcome> RunAsync(SaveArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle deck = ResolveDeck(arguments.Deck);
        DocumentFormat format = PresentationResources.FormatOfPath(arguments.Path);
        if (format == DocumentFormat.Unknown)
        {
            throw new ToolFailureException(ToolError.Argument("/path", "The extension names no format that decks are saved in.") with { Expected = [".pptx"], Hint = "Use a path that ends in .pptx." });
        }

        (string path, bool exists) = await sandbox.ResolveOutputAsync(arguments.Path, cancellationToken).ConfigureAwait(false);
        if (exists && !arguments.Overwrite)
        {
            throw Exists();
        }

        long version = await Session.ReadAsync(deck, static presentation => presentation.Version, cancellationToken).ConfigureAwait(false);
        if (exists || Options.ApprovalScope == ApprovalScope.EveryChange)
        {
            await RequireApprovalAsync(
                new ApprovalRequest { Tool = Name, Summary = (exists ? "Replace the file " : "Write the file ") + ErrorMapping.Shown(arguments.Path) + ".", Deck = deck, DeckVersion = version, Arguments = json },
                cancellationToken).ConfigureAwait(false);
        }

        // Written next to the target and moved, so that a failure or a cancellation never leaves half a file. A move replaces a link instead of following it.
        string temporary = Path.Join(Path.GetDirectoryName(path), "." + RandomNumberGenerator.GetHexString(24, lowercase: true) + ".tmp");
        try
        {
            long bytes;
            var file = new FileStream(temporary, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.Asynchronous });
            await using (file.ConfigureAwait(false))
            {
                await Session.SaveAsync(deck, file, format, origin: Options.Origin, cancellationToken: cancellationToken).ConfigureAwait(false);
                bytes = file.Length;
            }

            File.Move(temporary, path, arguments.Overwrite);
            return new ToolOutcome(ToolJson.Write(writer =>
            {
                writer.WriteString("deck", deck.ToString());
                writer.WriteString("path", arguments.Path);
                writer.WriteString("format", JsonNamingPolicy.CamelCase.ConvertName(format.ToString()));
                writer.WriteNumber("bytes", bytes);
                writer.WriteBoolean("replaced", exists);
                writer.WriteNumber("version", version);
            }))
            { Deck = deck };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw !arguments.Overwrite && File.Exists(path)
                ? Exists()
                : new ToolFailureException(ToolError.Of("PSA0503", "The file cannot be written.") with { Pointer = "/path", Hint = "Another program may be using it. Save under another name." });
        }
        finally
        {
            Delete(temporary);
        }
    }

    private static ToolFailureException Exists()
    {
        return new ToolFailureException(ToolError.Of(FileExists) with { Pointer = "/path" });
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What the call answers does not depend on a file that is left over.
        }
    }
}

/// <summary><c>close_presentation</c>.</summary>
internal sealed class ClosePresentationTool(ToolsetOptions options) : Tool<CloseArguments>(s_definition, options, SessionToolJsonContext.Default.CloseArguments)
{
    private static readonly ToolDefinition s_definition = new(
        "close_presentation",
        "Close presentation",
        "Closes a deck and forgets changes that were not saved. Save it first when they matter. Example: {\"deck\":\"deck-0123456789abcdef0123456789abcdef\"}",
        ToolSchemas.Input(
            """
            "deck": { "type": "string", "description": "Handle of the deck." }
            """,
            "\"deck\""),
        ToolSchemas.Output(
            """
            "deck": { "type": "string", "description": "The handle, which is no longer valid." },
            "discardedChanges": { "type": "boolean", "description": "Whether changes were lost." }
            """,
            "\"deck\",\"discardedChanges\""),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: true, OpenWorld: false));

    private protected override async ValueTask<ToolOutcome> RunAsync(CloseArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle deck = ResolveDeck(arguments.Deck);
        OpenDeckInfo? info = Session.GetDecks().FirstOrDefault(item => item.Deck == deck);
        bool isModified = info is { IsModified: true };
        if (isModified)
        {
            await RequireApprovalAsync(
                new ApprovalRequest { Tool = Name, Summary = "Close the deck and lose its unsaved changes.", Deck = deck, DeckVersion = info!.Version, Arguments = json },
                cancellationToken).ConfigureAwait(false);
        }

        return await Session.CloseAsync(deck, Options.Origin, cancellationToken).ConfigureAwait(false)
            ? new ToolOutcome(ToolJson.Write(writer =>
            {
                writer.WriteString("deck", deck.ToString());
                writer.WriteBoolean("discardedChanges", isModified);
            }))
            : throw new ToolFailureException(ToolError.NoDeck(arguments.Deck));
    }
}

/// <summary><c>list_open_presentations</c>.</summary>
internal sealed class ListOpenPresentationsTool(ToolsetOptions options) : Tool<NoArguments>(s_definition, options, SessionToolJsonContext.Default.NoArguments)
{
    private static readonly ToolDefinition s_definition = new(
        "list_open_presentations",
        "List open presentations",
        "Lists the open decks with their handles. Example: {}",
        ToolSchemas.Input(string.Empty),
        ToolSchemas.Output(
            "\"decks\": { \"type\": \"array\", \"items\": { \"type\": \"object\", \"properties\": {" + SessionTools.InfoProperties + "}, \"required\": [\"deck\",\"version\",\"slideCount\",\"isModified\"] } }",
            "\"decks\""),
        ToolAnnotations.Reads);

    private protected override ValueTask<ToolOutcome> RunAsync(NoArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new ToolOutcome(ToolJson.Write(writer =>
        {
            writer.WriteStartArray("decks");
            foreach (OpenDeckInfo deck in Session.GetDecks())
            {
                writer.WriteStartObject();
                SessionTools.Write(writer, deck);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        })));
    }
}
