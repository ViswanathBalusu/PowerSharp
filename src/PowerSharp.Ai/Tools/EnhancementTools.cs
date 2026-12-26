// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Binding;
using PowerSharp.Diffing;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai;

/// <summary>What the tools of spec 40 section 12 share (FR-ENH-902 to FR-ENH-904).</summary>
internal static class Enhancements
{
    /// <summary>The most images of a visual diff.</summary>
    internal const int MaxDiffImages = 8;

    internal const string DryRunProperty = """
        "dryRun": { "type": "boolean", "default": false, "description": "Whether to check and report without making or changing a deck." }
        """;

    private const string NewDeckProperties = """
        "deck": { "type": "string", "description": "Handle of the new deck." },
        "created": { "type": "array", "items": { "type": "string" }, "description": "Refs of the slides of the new deck." },
        "report": { "type": "object", "description": "The report of what was done." },
        "isDryRun": { "type": "boolean", "description": "Whether nothing was kept." }
        """;

    private static readonly Lazy<JsonElement> s_newDeckSchema = new(static () => ToolSchemas.Output(NewDeckProperties, "\"created\",\"isDryRun\""));

    internal static ToolAnnotations Makes { get; } = new(ReadOnly: false, Destructive: false, Idempotent: false, OpenWorld: false);

    internal static JsonElement NewDeckSchema => s_newDeckSchema.Value;

    /// <summary>The input schema of a tool that is one operation: the named members as the schema of the operation has them.</summary>
    internal static JsonElement OperationInput(string operation, string extra, string[] required, params string[] members)
    {
        return OperationInput(ToolSchemas.Document("operations/" + operation), extra, required, members);
    }

    /// <summary>The same for an operation that a host added to the ones of the session, which has no published schema.</summary>
    internal static JsonElement OperationInput(JsonObject schema, string extra, string[] required, params string[] members)
    {
        JsonObject all = schema["properties"]!.AsObject();
        JsonObject properties = JsonNode.Parse("{" + extra + "}")!.AsObject();
        foreach (string member in members)
        {
            properties[member] = all[member]!.DeepClone();
        }

        var input = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray([.. required.Select(static name => (JsonNode)JsonValue.Create(name))]),
            ["additionalProperties"] = false,
        };
        if (schema["$defs"] is { } definitions)
        {
            input["$defs"] = definitions.DeepClone();
        }

        return JsonElement.Parse(input.ToJsonString());
    }

    /// <summary>A published schema, or the other form of a result that <paramref name="members"/> are.</summary>
    internal static JsonElement Either(string published, string members, params string[] otherRequired)
    {
        JsonObject schema = JsonNode.Parse(ToolSchemas.Published(published, members).GetRawText())!.AsObject();
        JsonNode? required = schema["required"];
        _ = schema.Remove("required");
        schema["anyOf"] = new JsonArray(
            new JsonObject { ["required"] = required },
            new JsonObject { ["required"] = new JsonArray([.. otherRequired.Select(static name => (JsonNode)JsonValue.Create(name))]) });
        return JsonElement.Parse(schema.ToJsonString());
    }

    internal static string Arguments(JsonElement arguments, string name)
    {
        return arguments.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    }

    internal static bool Flag(JsonElement arguments, string name)
    {
        return arguments.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
    }

    /// <summary>The request of the engine with one operation, made of the arguments that are its members.</summary>
    internal static ReadOnlyMemory<byte> Envelope(string operation, JsonElement arguments, bool dryRun, bool quiet, params string[] leave)
    {
        var op = new JsonObject { ["op"] = operation };
        foreach (JsonProperty member in arguments.EnumerateObject())
        {
            if (member.Name is not ("deck" or "dryRun") && !leave.Contains(member.Name, StringComparer.Ordinal))
            {
                op[member.Name] = JsonNode.Parse(member.Value.GetRawText());
            }
        }

        var envelope = new JsonObject { ["ops"] = new JsonArray(op), ["dryRun"] = dryRun };
        if (quiet)
        {
            // What was removed is not shown again (FR-ENH-901).
            envelope["returnDiff"] = false;
            envelope["lint"] = false;
        }

        return Encoding.UTF8.GetBytes(envelope.ToJsonString());
    }

    /// <summary>Reads the one operation of a request, or ends the call with its first error.</summary>
    internal static T Read<T>(ReadOnlyMemory<byte> envelope, OperationRegistry registry, RequestLimits limits)
        where T : DeckOperation
    {
        RequestReadResult read = RequestReader.Read(envelope, registry, limits);
        if (!read.Succeeded)
        {
            RequestError error = read.Errors[0];
            throw new ToolFailureException(new ToolError(error.Code, error.Message) { Pointer = Pointer(error.JsonPointer), Hint = PsaCodes.DefaultHint(error.Code) });
        }

        return (T)read.Request.Operations[0];
    }

    private static string Pointer(string pointer)
    {
        return pointer.StartsWith("/ops/0", StringComparison.Ordinal) ? pointer["/ops/0".Length..] : pointer;
    }

    /// <summary>Makes the outcome of an operation that makes a deck.</summary>
    internal static ToolOutcome Outcome(ToolsetOptions options, NewDeckResult result, bool dryRun)
    {
        var budget = new ResultBudget(options.MaxResultTokens, options.Tokens);
        if (result.ErrorCode is { } code)
        {
            var failure = new ToolError(code, result.ErrorMessage!) { Pointer = result.JsonPointer ?? string.Empty, Hint = PsaCodes.DefaultHint(code) };
            JsonObject root = ToolJson.Read(ToolJson.Write(failure));
            if (result.Report is { } why)
            {
                root["report"] = JsonNode.Parse(why);
            }

            return new ToolOutcome(Fit(budget, root)) { IsError = true, IsStructured = false, ErrorCode = code };
        }

        var made = new JsonObject
        {
            ["created"] = new JsonArray([.. result.Created.Select(static reference => (JsonNode)JsonValue.Create(reference.ToString()))]),
            ["isDryRun"] = dryRun,
        };
        DeckHandle? handle = null;
        if (!dryRun && result.Deck is { } text && DeckHandle.TryParse(text, out DeckHandle parsed))
        {
            made["deck"] = text;
            handle = parsed;
        }

        if (result.Report is { } report)
        {
            made["report"] = JsonNode.Parse(report);
        }

        return new ToolOutcome(Fit(budget, made)) { Deck = handle };
    }

    private static string Fit(ResultBudget budget, JsonObject root)
    {
        return budget.Fit(
            ToolJson.Write(root),
            TrimmableList.Plain("report.sources"),
            TrimmableList.Plain("report.notes"),
            TrimmableList.Plain("report.lint.findings"),
            TrimmableList.Plain("report.changesFromOurs"),
            TrimmableList.Plain("report.changesFromTheirs"),
            TrimmableList.Plain("report.remapped"),
            TrimmableList.Plain("report.slides"),
            TrimmableList.Plain("report.conflicts"),
            TrimmableList.Plain("created"));
    }

    /// <summary>A result that cannot be cut, because a part of it is of no use.</summary>
    internal static ToolOutcome Whole(ToolsetOptions options, DeckHandle deck, JsonObject result)
    {
        string json = ToolJson.Write(result);
        return new ResultBudget(options.MaxResultTokens, options.Tokens).Fits(json)
            ? new ToolOutcome(json) { Deck = deck }
            : throw new ToolFailureException(ToolError.Of(ToolError.LimitExceeded, "The result does not fit into the size budget of a tool result.") with
            {
                Expected = ["MaxResultTokens = " + MessageText.Invariant(options.MaxResultTokens)],
                Hint = "Ask the host for a larger MaxResultTokens, or export the deck with the library.",
            });
    }

    /// <summary>Ends the call with the error that a tool of the library answered.</summary>
    internal static void ThrowOn(string? code, string? pointer, string? message)
    {
        if (code is not null)
        {
            throw new ToolFailureException(new ToolError(code, message!) { Pointer = pointer ?? string.Empty, Hint = PsaCodes.DefaultHint(code) });
        }
    }
}

/// <summary>A tool that makes a deck from others: it reads copies, so that no two calls wait for each other, and keeps the new deck in the session.</summary>
internal abstract class NewDeckTool<TArguments>(ToolDefinition definition, ToolsetOptions options, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TArguments> contract)
    : Tool<TArguments>(definition, options, contract)
    where TArguments : class
{
    /// <summary>Copies the decks that are open; the others are not in the dictionary, and the operation names them.</summary>
    private protected async ValueTask<Dictionary<string, Presentation>> CopyAsync(CancellationToken cancellationToken, params string?[] handles)
    {
        var copies = new Dictionary<string, Presentation>(StringComparer.Ordinal);
        foreach (string? text in handles)
        {
            if (text is not null && !copies.ContainsKey(text) && DeckHandle.TryParse(text, out DeckHandle handle) && Session.Contains(handle))
            {
                copies.Add(text, await Session.UseAsync(handle, open => InMemoryCopy.Of(open.Presentation, cancellationToken: cancellationToken), cancellationToken).ConfigureAwait(false));
            }
        }

        return copies;
    }

    /// <summary>Keeps a new deck, or throws it away in a dry run.</summary>
    private protected Func<Presentation, string> Keep(bool dryRun)
    {
        return presentation =>
        {
            if (!dryRun)
            {
                return Session.Add(presentation).ToString();
            }

            presentation.Dispose();
            return string.Empty;
        };
    }

    /// <summary>Asks for the approval of a new deck, when the settings demand it.</summary>
    private protected async ValueTask ApproveAsync(string summary, JsonElement json, bool dryRun, bool destructive, CancellationToken cancellationToken)
    {
        if (!dryRun && Approval is not null && (destructive || Options.ApprovalScope == ApprovalScope.EveryChange))
        {
            _ = await RequireApprovalAsync(new ApprovalRequest { Tool = Name, Summary = summary, Arguments = json }, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary><c>diff_decks</c>: what differs between two open decks (FR-ENH-001).</summary>
internal sealed class DiffDecksToolFunction(ToolsetOptions options) : Tool<DiffArguments>(s_definition.Value, options, ToolJsonContext.Default.DiffArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "diff_decks",
        "Compare decks",
        "Lists what differs between two open decks. includeVisual adds pictures of the changed slides. Example: {\"before\":\"deck-…\",\"after\":\"deck-…\"}",
        ToolSchemas.Input($$"""
            "before": { "type": "string", "description": "Handle of the deck before the changes." },
            "after": { "type": "string", "description": "Handle of the deck after the changes." },
            "includeVisual": { "type": "boolean", "default": false, "description": "Whether pictures of the changed slides come too, at most 8." },
            {{Reports.FormatProperty}}
            """, "\"before\",\"after\""),
        Enhancements.Either(
            "deck-diff",
            """
            "sarif": { "type": "object", "description": "The SARIF 2.1.0 log, when format is sarif. It takes the place of all other members." },
            "pictures": { "type": "integer", "minimum": 0, "description": "The number of pictures that come with the result." },
            "morePictures": { "type": "boolean", "description": "true when more slides changed than have a picture." }
            """,
            "sarif"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DiffArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        using Presentation? before = await CopyAsync(arguments.Before, cancellationToken).ConfigureAwait(false);
        using Presentation? after = await CopyAsync(arguments.After, cancellationToken).ConfigureAwait(false);
        DiffDecksResult result = DiffDecksTool.RunByHandles(
            arguments.Before, arguments.After, handle => handle == arguments.Before ? before : after, Reports.NameOf(arguments.Format));
        _ = DeckHandle.TryParse(arguments.After, out DeckHandle shown);
        ToolOutcome outcome = Reports.Finish(
            Options, shown, result.Report, (result.ErrorCode, result.JsonPointer, result.ErrorMessage), arguments.Format, TrimmableList.Of("changes", "afterRef"), TrimmableList.Plain("slides"));
        if (!arguments.IncludeVisual || arguments.Format == ReportFormat.Sarif)
        {
            return outcome;
        }

        DeckDiff diff = Presentation.Diff(before!, after!);
        var render = new VisionRenderOptions { MaxPixels = RenderSlideTool.PixelsOf(null, Options) };
        VisionImage[] images = [.. diff.RenderVisualDiff(before!, after!, render, cancellationToken).Take(Enhancements.MaxDiffImages + 1)];
        JsonObject root = ToolJson.Read(outcome.Json);
        root["pictures"] = Math.Min(images.Length, Enhancements.MaxDiffImages);
        root["morePictures"] = images.Length > Enhancements.MaxDiffImages;
        return outcome with { Json = ToolJson.Write(root), Images = [.. images.Take(Enhancements.MaxDiffImages).Select(static image => new DataContent(image.Data, image.MediaType))] };
    }

    private async ValueTask<Presentation?> CopyAsync(string text, CancellationToken cancellationToken)
    {
        return DeckHandle.TryParse(text, out DeckHandle handle) && Session.Contains(handle)
            ? await Session.UseAsync(handle, open => InMemoryCopy.Of(open.Presentation, cancellationToken: cancellationToken), cancellationToken).ConfigureAwait(false)
            : null;
    }
}

/// <summary><c>merge_decks</c>: the changes of two decks that come from one (FR-ENH-004, FR-ENH-904).</summary>
internal sealed class MergeDecksToolFunction(ToolsetOptions options) : NewDeckTool<MergeArguments>(s_definition.Value, options, ToolJsonContext.Default.MergeArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "merge_decks",
        "Merge decks",
        "Merges the changes of two decks that both come from a base deck into a new deck. The three decks stay as they are. With policy fail, the default, conflicts make no deck; the report lists them. Example: {\"base\":\"deck-…\",\"ours\":\"deck-…\",\"theirs\":\"deck-…\"}",
        ToolSchemas.Input($$"""
            "base": { "type": "string", "description": "Handle of the deck that both others come from." },
            "ours": { "type": "string", "description": "Handle of the one changed deck." },
            "theirs": { "type": "string", "description": "Handle of the other changed deck." },
            "policy": { "type": "string", "enum": ["fail", "preferOurs", "preferTheirs", "keepBoth"], "default": "fail", "description": "What happens to a change of both decks at one place." },
            {{Enhancements.DryRunProperty}}
            """, "\"base\",\"ours\",\"theirs\""),
        Enhancements.NewDeckSchema,
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: false)));

    private protected override async ValueTask<ToolOutcome> RunAsync(MergeArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        Dictionary<string, Presentation> copies = await CopyAsync(cancellationToken, arguments.Base, arguments.Ours, arguments.Theirs).ConfigureAwait(false);
        try
        {
            await ApproveAsync("Merge two decks into a new one.", json, arguments.DryRun, destructive: true, cancellationToken).ConfigureAwait(false);
            NewDeckResult result = MergeDecksOperation.Run(
                arguments.Base, arguments.Ours, arguments.Theirs, arguments.Policy, copies.GetValueOrDefault, Keep(arguments.DryRun));
            return Enhancements.Outcome(Options, result, arguments.DryRun);
        }
        finally
        {
            foreach (Presentation copy in copies.Values)
            {
                copy.Dispose();
            }
        }
    }
}

/// <summary>A tool that is one operation of the session.</summary>
internal abstract class OperationTool(string operation, ToolDefinition definition, ToolsetOptions options) : BatchTool(definition, options)
{
    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);
        DeckHandle deck = ResolveDeck(arguments.TryGetProperty("deck", out JsonElement text) ? text.GetString() : null);
        ReadOnlyMemory<byte> envelope = Enhancements.Envelope(operation, arguments, Enhancements.Flag(arguments, "dryRun"), quiet: true);
        RequestReadResult read = RequestReader.Read(envelope, Session.Options.Operations, Options.RequestLimits);
        return read.Succeeded
            ? await ApplyAsync(deck, read.Request, arguments, cancellationToken).ConfigureAwait(false)
            : Outcome(
                deck,
                await Session.UseAsync(deck, open => open.Engine.ApplyJson(open.Presentation, envelope, Options.RequestLimits), cancellationToken).ConfigureAwait(false),
                Session.Options.Operations);
    }
}

/// <summary>
/// <c>add_provenance</c>: the operation <c>addProvenance</c> as a tool of its own (T40.23.05). The operation is in <c>PowerSharp.Provenance</c>, and a host that has signers adds it to the
/// operations of the session; without it there is no such tool.
/// </summary>
internal sealed class AddProvenanceToolFunction : OperationTool
{
    private const string Operation = "addProvenance";

    private AddProvenanceToolFunction(ToolDefinition definition, ToolsetOptions options)
        : base(Operation, definition, options)
    {
    }

    internal static AddProvenanceToolFunction? Create(ToolsetOptions options)
    {
        if (!options.Session!.Options.Operations.TryGetDescriptor(Operation, out OperationDescriptor? descriptor))
        {
            return null;
        }

        var definition = new ToolDefinition(
            "add_provenance",
            "Add provenance",
            "Says how the deck was made and signs it in the name of a credential that the host has under a handle: the files that it is saved and exported to from now on get a signed manifest. State only what the user told you or what you did. Example: {\"credential\":\"press-office\",\"assertions\":[{\"kind\":\"created\",\"digitalSourceType\":\"compositeWithTrainedAlgorithmicMedia\"}]}",
            Enhancements.OperationInput(
                JsonNode.Parse(descriptor.GetSchema().GetRawText())!.AsObject(), ToolSchemas.DeckProperty + "," + Enhancements.DryRunProperty, ["credential", "assertions"],
                "credential", "assertions", "title"),
            ToolSchemas.Published("apply-result"),
            new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: true, OpenWorld: false));
        return new AddProvenanceToolFunction(definition, options);
    }
}

/// <summary><c>sanitize_document</c>: the operation <c>sanitizeDocument</c> as a tool of its own (FR-ENH-902). Its result names places and never values (FR-ENH-901).</summary>
internal sealed class SanitizeToolFunction(ToolsetOptions options) : OperationTool("sanitizeDocument", s_definition.Value, options)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "sanitize_document",
        "Sanitize document",
        "Removes hidden and personal data from a deck, such as notes, comments, hidden slides, personal properties and macros. It cannot be taken back once the deck is saved: run inspect_document first, and set dryRun to see what would go. Example: {\"categories\":[\"speakerNotes\",\"comments\"]}",
        Enhancements.OperationInput(
            "sanitizeDocument", ToolSchemas.DeckProperty + "," + Enhancements.DryRunProperty, ["categories"], "categories", "piiPatterns", "mask"),
        ToolSchemas.Published("apply-result"),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: false)));
}

/// <summary><c>bind_template</c>: data into the markers of a deck, in the deck or into a new one (FR-ENH-040, FR-ENH-904).</summary>
internal sealed class BindTemplateToolFunction(ToolsetOptions options) : BatchTool(s_definition.Value, options)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "bind_template",
        "Bind template",
        "Fills the markers of a template, such as {{ name }}, with data. extract_binding_schema says which data it takes. asNewDeck fills a copy and leaves the template as it is. Example: {\"data\":{\"name\":\"Q3\"},\"asNewDeck\":true}",
        Enhancements.OperationInput(
            "bindTemplate",
            ToolSchemas.DeckProperty + "," + Enhancements.DryRunProperty
                + ",\"asNewDeck\":{\"type\":\"boolean\",\"default\":false,\"description\":\"Whether the result is a new deck and the template stays as it is.\"}",
            ["data"],
            "data", "culture", "unresolved", "fit", "schema", "maxGeneratedParagraphs", "maxGeneratedSlides", "maxNestingDepth"),
        Enhancements.Either(
            "apply-result",
            """
            "deck": { "type": "string", "description": "Handle of the new deck, with asNewDeck." },
            "created": { "type": "array", "items": { "type": "string" }, "description": "Refs of the slides of the new deck." },
            "report": { "type": "object", "description": "What was bound." }
            """,
            "created", "isDryRun"),
        Enhancements.Makes));

    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);
        DeckHandle deck = ResolveDeck(arguments.TryGetProperty("deck", out JsonElement text) ? text.GetString() : null);
        bool dryRun = Enhancements.Flag(arguments, "dryRun");
        ReadOnlyMemory<byte> envelope = Enhancements.Envelope("bindTemplate", arguments, dryRun, quiet: false, "asNewDeck");
        if (!Enhancements.Flag(arguments, "asNewDeck"))
        {
            RequestReadResult read = RequestReader.Read(envelope, Session.Options.Operations, Options.RequestLimits);
            return read.Succeeded
                ? await ApplyAsync(deck, read.Request, arguments, cancellationToken).ConfigureAwait(false)
                : Outcome(
                    deck,
                    await Session.UseAsync(deck, open => open.Engine.ApplyJson(open.Presentation, envelope, Options.RequestLimits), cancellationToken).ConfigureAwait(false),
                    Session.Options.Operations);
        }

        BindTemplateOperation operation = Enhancements.Read<BindTemplateOperation>(envelope, Session.Options.Operations, Options.RequestLimits);
        if (!dryRun && Approval is not null && Options.ApprovalScope == ApprovalScope.EveryChange)
        {
            _ = await RequireApprovalAsync(new ApprovalRequest { Tool = Name, Summary = "Make a new deck from a template and data.", Deck = deck, Arguments = arguments }, cancellationToken)
                .ConfigureAwait(false);
        }

        using Presentation copy = await Session.UseAsync(deck, open => InMemoryCopy.Of(open.Presentation, cancellationToken: cancellationToken), cancellationToken).ConfigureAwait(false);
        NewDeckResult result = BindTemplateOperation.RunAsNewDeck(
            deck.ToString(),
            operation,
            _ => copy,
            made => dryRun ? string.Empty : Session.Add(made).ToString(),
            BindOptions.Default with { Layout = Session.Options.Layout },
            dryRun);
        return Enhancements.Outcome(Options, result, dryRun);
    }
}

/// <summary><c>extract_binding_schema</c>: the data that a template takes (FR-ENH-903).</summary>
internal sealed class BindingSchemaToolFunction(ToolsetOptions options) : Tool<DeckArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "extract_binding_schema",
        "Extract binding schema",
        "Says which data a template takes, as a JSON Schema in the member schema. Fill the template with bind_template. Example: {}",
        ToolSchemas.Input(ToolSchemas.DeckProperty),
        ToolSchemas.Output("\"schema\": { \"type\": \"object\", \"description\": \"The JSON Schema of the data.\" }", "\"schema\""),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                ExtractBindingSchemaResult result = ExtractBindingSchemaTool.Run(handle.ToString(), _ => open.Presentation);
                Enhancements.ThrowOn(result.ErrorCode, result.JsonPointer, result.ErrorMessage);
                return Enhancements.Whole(Options, handle, new JsonObject { ["schema"] = JsonNode.Parse(result.Schema!) });
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>import_markdown</c>: a new deck from Markdown (FR-ENH-060, FR-ENH-902).</summary>
internal sealed class ImportMarkdownToolFunction(ToolsetOptions options) : NewDeckTool<MarkdownArguments>(s_definition.Value, options, ToolJsonContext.Default.MarkdownArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "import_markdown",
        "Import Markdown",
        "Makes a new deck from Markdown. Headings and thematic breaks start slides; lists, tables and code become slide content. It opens no file and no address that the text names. Example: {\"markdown\":\"# Plan\\n\\n- Grow\"}",
        ToolSchemas.Input($$"""
            "markdown": { "type": "string", "description": "The document." },
            "template": { "type": "string", "description": "Handle of the open deck whose masters and layouts the new deck uses; the built-in ones when absent." },
            "splitOn": { "type": "string", "enum": ["auto", "thematicBreak", "heading1", "heading2"], "default": "auto", "description": "Where slides start." },
            {{Enhancements.DryRunProperty}}
            """, "\"markdown\""),
        Enhancements.NewDeckSchema,
        Enhancements.Makes));

    private protected override async ValueTask<ToolOutcome> RunAsync(MarkdownArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        Dictionary<string, Presentation> copies = await CopyAsync(cancellationToken, arguments.Template).ConfigureAwait(false);
        try
        {
            await ApproveAsync("Make a new deck from Markdown.", json, arguments.DryRun, destructive: false, cancellationToken).ConfigureAwait(false);
            NewDeckResult result = await Options.MarkdownImporter!(
                arguments.Markdown, arguments.Template, arguments.SplitOn, copies.GetValueOrDefault, Keep(arguments.DryRun), cancellationToken).ConfigureAwait(false);
            return Enhancements.Outcome(Options, result, arguments.DryRun);
        }
        finally
        {
            foreach (Presentation copy in copies.Values)
            {
                copy.Dispose();
            }
        }
    }
}

/// <summary><c>pseudo_localize</c>: a copy of a deck with longer text, to find what overflows after translation (FR-ENH-144).</summary>
internal sealed class PseudoLocalizeToolFunction(ToolsetOptions options) : PowerSharpToolFunction(s_definition.Value, options)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "pseudo_localize",
        "Pseudo-localize",
        "Makes a new deck whose text is longer and marked, to find what will not fit after translation. Lint it with PSL4010 or look at it. The deck stays as it is. Example: {\"factor\":1.4}",
        Enhancements.OperationInput("pseudoLocalize", ToolSchemas.DeckProperty + "," + Enhancements.DryRunProperty, [], "factor", "targets"),
        Enhancements.NewDeckSchema,
        Enhancements.Makes));

    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);
        DeckHandle deck = ResolveDeck(arguments.TryGetProperty("deck", out JsonElement text) ? text.GetString() : null);
        bool dryRun = Enhancements.Flag(arguments, "dryRun");
        PseudoLocalizeOperation operation = Enhancements.Read<PseudoLocalizeOperation>(
            Enhancements.Envelope("pseudoLocalize", arguments, dryRun, quiet: true), Session.Options.Operations, Options.RequestLimits);
        if (!dryRun && Approval is not null && Options.ApprovalScope == ApprovalScope.EveryChange)
        {
            _ = await RequireApprovalAsync(new ApprovalRequest { Tool = Name, Summary = "Make a pseudo-localized copy of the deck.", Deck = deck, Arguments = arguments }, cancellationToken)
                .ConfigureAwait(false);
        }

        using Presentation copy = await Session.UseAsync(deck, open => InMemoryCopy.Of(open.Presentation, cancellationToken: cancellationToken), cancellationToken).ConfigureAwait(false);
        NewDeckResult result = operation.Run(copy, made => dryRun ? string.Empty : Session.Add(made).ToString(), dryRun);
        return Enhancements.Outcome(Options, result, dryRun);
    }
}

/// <summary><c>preview_reflow</c>: pictures of the slides at another size, without changing the deck (FR-ENH-903).</summary>
internal sealed class PreviewReflowToolFunction(ToolsetOptions options) : PowerSharpToolFunction(s_definition.Value, options)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "preview_reflow",
        "Preview slide size",
        "Shows the slides as resizeSlides would make them, without changing the deck: one picture for each slide, with what moved marked. Example: {\"size\":\"screen4x3\",\"mode\":\"reflow\",\"slides\":[\"slide:256\"]}",
        Enhancements.OperationInput(
            "resizeSlides",
            ToolSchemas.DeckProperty
                + ",\"slides\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":" + MaxSlides.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\"items\":{\"type\":\"string\"},\"description\":\"Refs of the slides to show; all of them when absent, which a large deck does not allow.\"}",
            ["size", "mode"],
            "size", "mode"),
        ToolSchemas.Published("reflow-preview"),
        ToolAnnotations.Reads));

    private const int MaxSlides = 8;

    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);
        DeckHandle deck = ResolveDeck(arguments.TryGetProperty("deck", out JsonElement text) ? text.GetString() : null);
        ResizeSlidesOperation operation = Enhancements.Read<ResizeSlidesOperation>(
            Enhancements.Envelope("resizeSlides", arguments, dryRun: true, quiet: true, "slides"), Session.Options.Operations, Options.RequestLimits);
        string[]? slides = arguments.TryGetProperty("slides", out JsonElement wanted) ? [.. wanted.EnumerateArray().Select(static item => item.GetString()!)] : null;
        return await Session.UseAsync(
            deck,
            open =>
            {
                if (slides is null && open.Presentation.Slides.Count > MaxSlides)
                {
                    throw new ToolFailureException(ToolError.Argument("/slides", "The deck has more slides than one call shows; name up to " + MessageText.Invariant(MaxSlides) + " of them."));
                }

                PreviewReflowResult result = PreviewReflowTool.Run(
                    open.Presentation, operation.Size, operation.Mode, slides, new VisionRenderOptions { MaxPixels = RenderSlideTool.PixelsOf(null, Options) }, cancellationToken);
                Enhancements.ThrowOn(result.ErrorCode, result.JsonPointer, result.ErrorMessage);
                string report = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(result.Report!, TrimmableList.Of("slides", "ref"), TrimmableList.Plain("warnings"));
                return new ToolOutcome(report) { Images = [.. result.Images.Select(static image => new DataContent(image.Data, image.MediaType))], Deck = deck };
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>export_deck_as_code</c>: the deck as one JSON document (FR-ENH-024).</summary>
internal sealed class ExportDeckAsCodeToolFunction(ToolsetOptions options) : Tool<DeckArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckArguments)
{
    internal const string ToolName = "export_deck_as_code";

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        ToolName,
        "Export deck as code",
        "Returns the whole deck as one JSON document that import_deck_as_code reads back. Pictures that do not fit are named and not included. For reading slides, describe_presentation is smaller. Example: {}",
        ToolSchemas.Input(ToolSchemas.DeckProperty),
        ToolSchemas.Published("deck-as-code"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                // About three characters of JSON are a token.
                ExportDeckAsCodeResult result = ExportDeckAsCodeTool.Run(open.Presentation, (int)Math.Min(Options.MaxResultTokens * 3L, int.MaxValue));
                try
                {
                    Enhancements.ThrowOn(result.ErrorCode, result.ErrorCode is null ? null : string.Empty, result.ErrorMessage);
                    return Enhancements.Whole(Options, handle, ToolJson.Read(result.Deck!.Json));
                }
                catch (ToolFailureException failure)
                {
                    // With the deck, so that a server can link to the resource that has the document.
                    return ToolOutcome.Failure(failure.Error) with { Deck = handle };
                }
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>import_deck_as_code</c>: a new deck from the document of <c>export_deck_as_code</c> (FR-ENH-903, FR-ENH-904).</summary>
internal sealed class ImportDeckAsCodeToolFunction(ToolsetOptions options) : NewDeckTool<DeckAsCodeArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckAsCodeArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "import_deck_as_code",
        "Import deck as code",
        "Makes a new deck from a deck-as-code document, as export_deck_as_code returns it. get_schema with deck-as-code has its members. Give as document what export_deck_as_code returned. Example: {\"document\":{},\"dryRun\":true}",
        ToolSchemas.Input($$"""
            "document": { "type": "object", "description": "The document; its schema is deck-as-code." },
            {{Enhancements.DryRunProperty}}
            """, "\"document\""),
        Enhancements.NewDeckSchema,
        Enhancements.Makes));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckAsCodeArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        await ApproveAsync("Make a new deck from a deck-as-code document.", json, arguments.DryRun, destructive: false, cancellationToken).ConfigureAwait(false);
        NewDeckResult result = ImportDeckAsCodeOperation.Run(arguments.Document.GetRawText(), Keep(arguments.DryRun), dryRun: arguments.DryRun);
        return Enhancements.Outcome(Options, result, arguments.DryRun);
    }
}

/// <summary><c>export_xliff</c>: the text of a deck for translators (FR-ENH-140).</summary>
internal sealed class ExportXliffToolFunction(ToolsetOptions options) : Tool<XliffArguments>(s_definition.Value, options, ToolJsonContext.Default.XliffArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "export_xliff",
        "Export XLIFF",
        "Returns the text of a deck as an XLIFF 2.1 document for translators. Bring the translation back with the operation importXliff. Example: {\"language\":\"de-DE\"}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "The BCP 47 tag of the language to translate into." },
            "granularity": { "type": "string", "enum": ["paragraph", "shape"], "default": "paragraph", "description": "What one unit of the document holds." }
            """),
        ToolSchemas.Output("\"xliff\": { \"type\": \"string\", \"description\": \"The XLIFF document.\" }", "\"xliff\""),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(XliffArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                ExportXliffResult result = ExportXliffTool.Run(open.Presentation, arguments.Language, arguments.Granularity);
                Enhancements.ThrowOn(result.ErrorCode, result.JsonPointer, result.ErrorMessage);
                return Enhancements.Whole(Options, handle, new JsonObject { ["xliff"] = result.Xliff });
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>export_operation_log</c>: what was done to a deck (FR-ENH-260).</summary>
internal sealed class ExportOperationLogToolFunction(ToolsetOptions options) : Tool<OperationLogArguments>(s_definition.Value, options, ToolJsonContext.Default.OperationLogArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "export_operation_log",
        "Export operation log",
        "Returns the batches that changed a deck, one JSON object on each line, when the host keeps a log. from and to are deck versions. Example: {}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "from": { "type": "integer", "minimum": 0, "description": "Only batches that began at this version or later." },
            "to": { "type": "integer", "minimum": 0, "description": "Only batches that ended at this version or earlier." }
            """),
        ToolSchemas.Output(
            """
            "log": { "type": "string", "description": "The entries as JSON Lines; their schema is operation-log-entry." },
            "entries": { "type": "integer", "minimum": 0 }
            """,
            "\"log\",\"entries\""),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(OperationLogArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                ExportOperationLogResult result = ExportOperationLogTool.Run(open.Presentation, arguments.From, arguments.To);
                Enhancements.ThrowOn(result.ErrorCode, result.JsonPointer, result.ErrorMessage);
                return Enhancements.Whole(Options, handle, new JsonObject { ["log"] = result.Log, ["entries"] = result.EntryCount });
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>estimate_rehearsal</c>: how long a talk takes (FR-ENH-280).</summary>
internal sealed class EstimateRehearsalToolFunction(ToolsetOptions options) : Tool<RehearsalArguments>(s_definition.Value, options, ToolJsonContext.Default.RehearsalArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "estimate_rehearsal",
        "Estimate talk time",
        "Estimates how long it takes to present a deck, from its notes, transitions, animations and media, slide by slide. Example: {\"wordsPerMinute\":130}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "wordsPerMinute": { "type": "number", "minimum": 1, "maximum": 1000, "description": "How fast the speaker talks." }
            """),
        ToolSchemas.Published("rehearsal-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(RehearsalArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                EstimateRehearsalResult result = EstimateRehearsalTool.Run(open.Presentation, arguments.WordsPerMinute);
                Enhancements.ThrowOn(result.ErrorCode, result.JsonPointer, result.ErrorMessage);
                string report = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(result.Report!, TrimmableList.Plain("findings"), TrimmableList.Of("slides", "ref"));
                return new ToolOutcome(report) { Deck = handle };
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>read_provenance</c>: where the content of a deck comes from (FR-ENH-160), from the service of the host.</summary>
internal sealed class ReadProvenanceToolFunction(ToolsetOptions options) : Tool<DeckArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "read_provenance",
        "Read provenance",
        "Says which images of a deck carry signed provenance or say how they were made, and what AI made or changed by the records of the deck. Names in it come from the files. Example: {}",
        ToolSchemas.Input(ToolSchemas.DeckProperty),
        ToolSchemas.Output(
            """
            "deck": { "type": "object" },
            "imageCount": { "type": "integer", "minimum": 0 },
            "images": { "type": "array", "items": { "type": "object" } },
            "aiRecords": { "type": "array", "items": { "type": "object" } }
            """,
            "\"deck\",\"imageCount\",\"images\",\"aiRecords\""),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle handle = ResolveDeck(arguments.Deck);
        return await Session.UseAsync(
            handle,
            open =>
            {
                string report = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(
                    Options.ProvenanceReader!(open.Presentation), TrimmableList.Plain("aiRecords"), TrimmableList.Plain("images"));
                return new ToolOutcome(report) { Deck = handle };
            },
            cancellationToken).ConfigureAwait(false);
    }
}
