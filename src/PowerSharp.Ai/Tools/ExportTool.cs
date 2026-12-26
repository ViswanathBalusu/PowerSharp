// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai.Export;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>
/// The tool <c>export_presentation</c>: hands an export request to <see cref="ToolsetOptions.Exporter"/> (spec 39 sections 4 and 4.1, FR-AIS-106, FR-AIS-211). The file goes only to a
/// place that the host gives, and the answer has its address and not its content.
/// </summary>
internal sealed class ExportTool(ToolsetOptions options) : PowerSharpToolFunction(s_definition.Value, options)
{
    /// <summary>The name of the tool.</summary>
    internal const string ToolName = "export_presentation";

    private static readonly TrimmableList[] s_lists = [TrimmableList.Of("diagnostics", "ref"), TrimmableList.Of("preflight", "ref"), TrimmableList.Plain("adjustments")];

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        ToolName,
        "Export presentation",
        "Exports a deck to a file: PDF, XPS, images, HTML or Markdown. The deck does not change. Passwords are given only as names of secrets of the host. "
        + "Several image files go into one target that ends in .zip. Set dryRun to check first. Example: {\"format\":\"pdf\",\"output\":{\"target\":\"q3-review.pdf\"}}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            "format": { "type": "string", "enum": ["pdf", "xps", "svg", "emf", "png", "jpeg", "tiff", "gif", "html", "html5", "markdown", "xaml", "frames"], "description": "The format of the file." },
            "output": {
              "type": "object",
              "description": "Where the file goes. Needed unless dryRun is set.",
              "properties": {
                "target": { "type": "string", "minLength": 1, "maxLength": 4096, "description": "Name of the file, at a place that the host allows." },
                "overwrite": { "type": "boolean", "default": false, "description": "Whether a file that exists is replaced." }
              },
              "required": ["target"],
              "additionalProperties": false
            },
            "slides": {
              "description": "The slides, in order: refs such as [\"slide:256\"], or positions such as \"1-3,5\". All when left out.",
              "anyOf": [{ "type": "array", "items": { "type": "string" } }, { "type": "string" }]
            },
            "includeHidden": { "type": "boolean", "default": false, "description": "Whether hidden slides are exported too." },
            "layout": {
              "type": "object",
              "description": "What is on a page: slides, slides with notes, or a handout. notes and handout exist for pdf and xps, notes also for html and html5.",
              "properties": {
                "kind": { "type": "string", "enum": ["slides", "notes", "handout"], "default": "slides" },
                "handout": { "type": "object", "description": "slidesPerPage, order, frameSlides and slideNumbers.", "additionalProperties": true },
                "notes": { "type": "object", "properties": { "position": { "type": "string", "enum": ["none", "full", "truncated"] } }, "additionalProperties": false },
                "comments": { "type": "object", "properties": { "position": { "type": "string", "enum": ["none", "bottom", "right"] }, "includeNoAuthor": { "type": "boolean" } }, "additionalProperties": false }
              },
              "additionalProperties": false
            },
            "slideFrame": { "type": "boolean", "default": false, "description": "Whether a thin frame is drawn around slides (pdf and xps)." },
            {{RenderSlideTool.ChartsProperty}},
            "pdf": { "type": "object", "description": "Options of a PDF file, such as {\"compliance\":\"pdfua-1\"}. get_schema with pdf-export-request has all members.", "additionalProperties": true },
            "xps": { "type": "object", "description": "Options of an XPS file, such as {\"variant\":\"oxps\"}. get_schema with xps-export-request has all members.", "additionalProperties": true },
            "svg": { "type": "object", "description": "Options of SVG files, such as {\"preset\":\"wysiwyg\"}. get_schema with svg-export-request has all members.", "additionalProperties": true },
            "emf": { "type": "object", "description": "Options of EMF files. get_schema with emf-export-request has all members.", "additionalProperties": true },
            "png": { "type": "object", "description": "Options of PNG images, such as {\"dpi\":150}.", "additionalProperties": true },
            "jpeg": { "type": "object", "description": "Options of JPEG images, such as {\"dpi\":150,\"jpegQuality\":85}.", "additionalProperties": true },
            "tiff": { "type": "object", "description": "Options of a TIFF file; its member raster has those of the images, such as {\"dpi\":200}.", "additionalProperties": true },
            "gif": { "type": "object", "description": "Options of an animated GIF, such as {\"loopCount\":1}. get_schema with gif-export-request has all members.", "additionalProperties": true },
            "html": { "type": "object", "description": "Options of an HTML page, such as {\"layout\":\"slideShow\"}. get_schema with html-export-request has all members.", "additionalProperties": true },
            "html5": { "type": "object", "description": "Options of an HTML page with animations, such as {\"animateShapes\":false}. get_schema with html5-export-request has all members.", "additionalProperties": true },
            "markdown": { "type": "object", "description": "Options of a Markdown file, such as {\"profile\":\"llmFriendly\"}. get_schema with markdown-export-request has all members.", "additionalProperties": true },
            "xaml": { "type": "object", "description": "Options of XAML pages. get_schema with xaml-export-request has all members.", "additionalProperties": true },
            "frames": { "type": "object", "description": "Options of the frames of a show, such as {\"framesPerSecond\":10}. get_schema with frames-export-request has all members.", "additionalProperties": true },
            "ifMatchVersion": { "type": "integer", "minimum": 0, "description": "Export only when the deck still has this version, as a read returned it." },
            "dryRun": { "type": "boolean", "default": false, "description": "Whether to check the request and count the pages without writing." }
            """,
            "\"format\""),
        ToolSchemas.Output(
            """
            "format": { "type": "string", "description": "The format of the file." },
            "written": { "type": "boolean", "description": "Whether a file was written; false for a dry run." },
            "pageCount": { "type": "integer", "minimum": 0, "description": "The number of pages or images." },
            "bytesWritten": { "type": "integer", "minimum": 0, "description": "The size of the file." },
            "output": {
              "type": "object",
              "description": "The file.",
              "properties": {
                "target": { "type": "string", "description": "The target as given." },
                "mediaType": { "type": "string" },
                "sha256": { "type": "string", "description": "The digest of the file." },
                "link": { "type": "string", "description": "The address where the file can be read." }
              },
              "required": ["target", "mediaType"]
            },
            "compliance": { "type": "string", "description": "The standard that a PDF file follows." },
            "adjustments": { "type": "array", "items": { "type": "object" }, "description": "Options that the standard changed." },
            "diagnostics": { "type": "array", "items": { "type": "object" }, "description": "What could not be written exactly." },
            "diagnosticsOmitted": { "type": "integer", "description": "How many more diagnostics there are." },
            "statistics": { "type": "object", "description": "What is in a PDF file." },
            "preflight": { "type": "array", "items": { "type": "object" }, "description": "What the checks before the export found, with suggestedOps." }
            """,
            "\"format\",\"written\",\"pageCount\",\"bytesWritten\",\"adjustments\",\"diagnostics\",\"preflight\""),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: true, OpenWorld: false)));

    /// <summary>Gets the limit of the session, unless the host limits the time of an export itself.</summary>
    private protected override TimeSpan? TimeLimit => Options.ExportHost?.MaxDuration is null ? base.TimeLimit : null;

    /// <inheritdoc/>
    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        DeckHandle deck = ResolveDeck(DeckOf(arguments));
        JsonElement request = Rebuild(arguments, overwrite: null, version: null);
        var outputs = new RecordingOutputs(Options.ExportHost!.Outputs);
        ExportHostServices host = Options.ExportHost with { Outputs = outputs, Progress = Progress ?? Options.ExportHost.Progress };
        bool writes = !IsTrue(arguments, "dryRun");
        bool overwrites = arguments.TryGetProperty("output", out JsonElement output) && IsTrue(output, "overwrite");
        if (writes && (overwrites || (Approval is not null && Options.ApprovalScope == ApprovalScope.EveryChange)))
        {
            // Nobody is asked about a request that would fail. What is approved is the version that was checked, and only a file that was there then is replaced.
            (JsonElement check, long version) = await ExecuteAsync(deck, Rebuild(request, overwrite: null, version: null, dryRun: true), host, cancellationToken).ConfigureAwait(false);
            if (IsError(check))
            {
                return Outcome(deck, check);
            }

            if (outputs.Replaces || Options.ApprovalScope == ApprovalScope.EveryChange)
            {
                string target = output.ValueKind == JsonValueKind.Object ? output.GetProperty("target").GetString()! : string.Empty;
                ApprovalDecision decision = await RequireApprovalAsync(
                    new ApprovalRequest
                    {
                        Tool = Name,
                        Summary = (outputs.Replaces ? "Replace the file " : "Write the file ") + MessageText.Sanitize(target.Length > 200 ? target[..200] : target) + " with an export of the deck.",
                        Deck = deck,
                        DeckVersion = version,
                        Arguments = arguments,
                    },
                    cancellationToken).ConfigureAwait(false);
                version = decision.DeckVersion ?? version;
            }

            request = Rebuild(request, overwrite: outputs.Replaces, version);
        }

        (JsonElement result, _) = await ExecuteAsync(deck, request, host, cancellationToken).ConfigureAwait(false);
        return Outcome(deck, result);
    }

    private ValueTask<(JsonElement Result, long Version)> ExecuteAsync(DeckHandle deck, JsonElement request, ExportHostServices host, CancellationToken cancellationToken)
    {
        return Session.UseWhileAsync(
            deck,
            async open => (await Options.Exporter!.ExecuteAsync(open.Presentation, request, host, cancellationToken).ConfigureAwait(false), open.Presentation.Version),
            cancellationToken);
    }

    private static string? DeckOf(JsonElement arguments)
    {
        if (!arguments.TryGetProperty("deck", out JsonElement deck))
        {
            return null;
        }

        return deck.ValueKind == JsonValueKind.String ? deck.GetString() : throw new ToolFailureException(ToolError.Argument("/deck", "The deck is given by its handle, a string."));
    }

    private static bool IsTrue(JsonElement json, string name)
    {
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
    }

    private static bool IsError(JsonElement result)
    {
        return result.TryGetProperty("error", out _);
    }

    // The request without the deck, with the members that are given here in place of those of the caller. The exporter checks everything else.
    private static JsonElement Rebuild(JsonElement source, bool? overwrite, long? version, bool dryRun = false)
    {
        return JsonElement.Parse(ToolJson.Write(writer =>
        {
            foreach (JsonProperty member in source.EnumerateObject())
            {
                if (member.NameEquals("deck") || (version is not null && member.NameEquals("ifMatchVersion")) || (dryRun && member.NameEquals("dryRun")))
                {
                    continue;
                }

                if (overwrite is not { } replaces || !member.NameEquals("output") || member.Value.ValueKind != JsonValueKind.Object)
                {
                    member.WriteTo(writer);
                    continue;
                }

                writer.WriteStartObject("output");
                foreach (JsonProperty item in member.Value.EnumerateObject().Where(static item => !item.NameEquals("overwrite")))
                {
                    item.WriteTo(writer);
                }

                writer.WriteBoolean("overwrite", replaces);
                writer.WriteEndObject();
            }

            if (version is { } expected)
            {
                writer.WriteNumber("ifMatchVersion", expected);
            }

            if (dryRun)
            {
                writer.WriteBoolean("dryRun", true);
            }
        }));
    }

    private ToolOutcome Outcome(DeckHandle deck, JsonElement result)
    {
        string json = result.GetRawText();
        if (!result.TryGetProperty("error", out JsonElement error))
        {
            return new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(json, s_lists)) { Deck = deck };
        }

        string? code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return new ToolOutcome(json) { Deck = deck, IsError = true, IsStructured = false, ErrorCode = code };
    }

    // Remembers whether the target takes the place of a file, which only the host knows.
    private sealed class RecordingOutputs(IExportOutputResolver inner) : IExportOutputResolver
    {
        public bool Replaces { get; private set; }

        public async ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
        {
            ExportOutputTarget? resolved = await inner.ResolveAsync(target, overwrite, ct).ConfigureAwait(false);
            Replaces = resolved?.Replaces ?? false;
            return resolved;
        }
    }
}
