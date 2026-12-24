// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Ai;

/// <summary><c>build_from_outline</c>: a new deck from a <see cref="DeckOutline"/>. It never changes a deck that is open, which spec 39 SAF3 asks of generation.</summary>
internal sealed class BuildFromOutlineTool(ToolsetOptions options) : Tool<BuildArguments>(options.Session!.BuildTarget is null ? s_definition : s_replacing.Value, options, ToolJsonContext.Default.BuildArguments)
{
    internal const string ToolName = "build_from_outline";

    private const string OutlineProperty = """
        "outline": {
          "type": "object",
          "description": "The outline; its schema is deck-outline.",
          "properties": {
            "title": { "type": "string", "description": "The title of the deck." },
            "theme": { "type": "string", "description": "The name of a built-in theme." },
            "slides": { "type": "array", "items": { "type": "object" }, "description": "The slides: kind (title, section, bullets, twoColumn, comparison, picture, chart, table, quote, blank, closing), title and the content of the kind." },
            "sections": { "type": "array", "items": { "type": "object" }, "description": "Named groups of slides, after slides." }
          }
        }
        """;

    private static readonly ToolDefinition s_definition = new(
        ToolName,
        "Build from outline",
        "Makes a new deck from an outline and returns its handle and a report. get_schema with deck-outline has all members. Example: {\"outline\":{\"title\":\"Plan\",\"slides\":[{\"kind\":\"title\",\"title\":\"Plan\"},{\"kind\":\"bullets\",\"title\":\"Goals\",\"bullets\":[{\"text\":\"Grow\"}]}]}}",
        ToolSchemas.Input(
            $$"""
            {{OutlineProperty}},
            "template": { "type": "string", "description": "Handle of an open deck whose masters and layouts the new deck uses." },
            "name": { "type": "string", "maxLength": 200, "description": "A name for lists of open decks; the title by default." },
            "dryRun": { "type": "boolean", "default": false, "description": "Whether to build and report without keeping the deck." }
            """,
            "\"outline\""),
        ToolSchemas.Published(
            "build-report",
            """
            "deck": { "type": "string", "description": "Handle of the new deck. It is missing after a dry run, or when errors kept the deck from being built." },
            "version": { "type": "integer", "description": "The version of the new deck." },
            "isDryRun": { "type": "boolean", "description": "Whether the deck was only tried." }
            """,
            ["isDryRun"]),
        new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: false, OpenWorld: false));

    // Where a host has one deck for the model, the outline takes the place of its slides.
    private static readonly Lazy<ToolDefinition> s_replacing = new(() => new ToolDefinition(
        ToolName,
        "Build from outline",
        "Builds the deck from an outline: new slides take the place of all slides that the deck has, and its masters and layouts stay. Use it for a new deck, not for a change of some slides. get_schema with deck-outline has all members. Example: {\"outline\":{\"title\":\"Plan\",\"slides\":[{\"kind\":\"title\",\"title\":\"Plan\"},{\"kind\":\"bullets\",\"title\":\"Goals\",\"bullets\":[{\"text\":\"Grow\"}]}]}}",
        ToolSchemas.Input(
            $$"""
            {{OutlineProperty}},
            "dryRun": { "type": "boolean", "default": false, "description": "Whether to build and report without changing the deck." }
            """,
            "\"outline\""),
        s_definition.OutputSchema,
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: false)));

    private protected override async ValueTask<ToolOutcome> RunAsync(BuildArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle? target = Session.BuildTarget;
        (DeckOutline outline, DeckHandle? template) = Resolve(arguments.Outline, arguments.Template);
        using var images = new ImageReader(Session.Options, cancellationToken);
        BuildOptions build = OptionsFor(images);
        long? version = null;
        if (Approval is not null && Options.ApprovalScope == ApprovalScope.EveryChange && !arguments.DryRun)
        {
            if (target is { } present)
            {
                // Nobody is asked about an outline that cannot be built, or about a deck that has moved on.
                (long now, bool isCurrent) = await Session.CheckVersionAsync(present, cancellationToken).ConfigureAwait(false);
                if (!isCurrent)
                {
                    throw Stale(now);
                }

                version = now;
                DeckBuildResult plan = await Session.BuildCoreAsync(outline, present, build, cancellationToken).ConfigureAwait(false);
                if (plan.Presentation is null)
                {
                    return Outcome(plan.Report, null, null, isDryRun: false, isBuilt: false);
                }

                plan.Presentation.Dispose();
            }

            ApprovalDecision decision = await RequireApprovalAsync(
                new ApprovalRequest
                {
                    Tool = Name,
                    Summary = target is null ? "Make a new deck from an outline." : "Build the deck from an outline, in the place of all its slides.",
                    Deck = target,
                    DeckVersion = version ?? 0,
                    Arguments = json,
                },
                cancellationToken).ConfigureAwait(false);
            version = target is null ? null : decision.DeckVersion ?? version;
            if (decision.Outline is { } edited)
            {
                (outline, _) = Resolve(edited, null);
            }
        }

        if (arguments.DryRun)
        {
            DeckBuildResult tried = await Session.BuildCoreAsync(outline, target ?? template, build, cancellationToken).ConfigureAwait(false);
            tried.Presentation?.Dispose();
            return Outcome(tried.Report, null, null, isDryRun: true, isBuilt: tried.Presentation is not null);
        }

        SessionBuildResult built = target is { } deck
            ? await Session.RebuildAsync(deck, outline, build, version, cancellationToken).ConfigureAwait(false)
            : await Session.BuildAsync(outline, template, build, arguments.Name, Options.Origin, cancellationToken).ConfigureAwait(false);
        if (built.StaleVersion is { } other)
        {
            throw Stale(other);
        }

        version = built.Deck is { } made ? await Session.ReadAsync(made, static presentation => presentation.Version, cancellationToken).ConfigureAwait(false) : null;
        return Outcome(built.Report, built.Deck, version, isDryRun: false, isBuilt: built.Deck is not null);
    }

    /// <summary>Checks an outline that a person wrote in the place of the one of the model: its form, its size and whether it can be built (FR-AGT-138).</summary>
    /// <returns>What is wrong with it, or <see langword="null"/>.</returns>
    internal async ValueTask<ToolError?> CheckOutlineAsync(JsonElement edited, CancellationToken cancellationToken)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(edited.GetRawText()) > Options.RequestLimits.MaxRequestBytes)
            {
                throw ToolJson.TooLarge(Options.RequestLimits.MaxRequestBytes);
            }

            (DeckOutline outline, DeckHandle? template) = Resolve(edited, null);
            using var images = new ImageReader(Session.Options, cancellationToken);
            DeckBuildResult tried = await Session.BuildCoreAsync(outline, Session.BuildTarget ?? template, OptionsFor(images), cancellationToken).ConfigureAwait(false);
            tried.Presentation?.Dispose();
            return tried.Presentation is not null || tried.Report.Errors.Count == 0
                ? null
                : new ToolError(tried.Report.Errors[0].Code, tried.Report.Errors[0].Message) { Pointer = "/outline" + tried.Report.Errors[0].JsonPointer };
        }
        catch (ToolFailureException failure)
        {
            return failure.Error;
        }
    }

    private static ToolFailureException Stale(long found)
    {
        return new ToolFailureException(ToolError.Of(PsaCodes.StaleRead) with { Found = MessageText.Invariant(found) });
    }

    private (DeckOutline Outline, DeckHandle? Template) Resolve(JsonElement json, string? handle)
    {
        DeckOutline outline = ReadOutline(json);
        DeckHandle? template = handle is { } text ? ResolveTemplate(text, "/template") : null;
        if (template is null && outline.Template is { } name)
        {
            template = ResolveTemplate(name, "/outline/template");
        }

        // Validated here as a handle; the builder would look for a template of that name once more.
        return (outline with { Template = null }, template);
    }

    private BuildOptions OptionsFor(ImageReader images)
    {
        return new BuildOptions { Layout = Session.Options.Layout, Capacity = new LayoutCapacityEstimator(), ResolveImage = images.Read, Progress = Progress };
    }

    private static DeckOutline ReadOutline(JsonElement element)
    {
        try
        {
            return DeckOutline.FromJson(element.GetRawText());
        }
        catch (JsonException exception)
        {
            string path = exception.Path is { Length: > 1 } found && found.StartsWith("$.", StringComparison.Ordinal)
                ? "/" + found[2..].Replace("[", "/", StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal).Replace('.', '/')
                : string.Empty;
            throw new ToolFailureException(ToolError.Argument("/outline" + path, "The outline has a member that it does not take, or a value of the wrong type.") with
            {
                Hint = "Read the schema deck-outline with get_schema and correct the outline.",
            });
        }
    }

    private DeckHandle ResolveTemplate(string text, string pointer)
    {
        return DeckHandle.TryParse(text, out DeckHandle deck) && Session.Contains(deck)
            ? deck
            : throw new ToolFailureException(ToolError.NoDeck(text) with { Pointer = pointer, Hint = "Name an open deck by its handle, or leave template out for the built-in one." });
    }

    private ToolOutcome Outcome(BuildReport report, DeckHandle? deck, long? version, bool isDryRun, bool isBuilt)
    {
        JsonObject root = ToolJson.Read(report.ToJson());
        if (deck is { } handle)
        {
            root["deck"] = handle.ToString();
        }

        if (version is { } number)
        {
            root["version"] = number;
        }

        root["isDryRun"] = isDryRun;
        string json = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(
            ToolJson.Write(root),
            TrimmableList.Of("lint.notes", "ref"),
            TrimmableList.Of("lint.findings", "ref"),
            new TrimmableList(["slides"], RefsOfSlides),
            TrimmableList.Plain("warnings"),
            TrimmableList.Plain("errors"));
        return new ToolOutcome(json) { Deck = deck, IsError = !isBuilt };
    }

    private static System.Collections.Generic.IEnumerable<string> RefsOfSlides(JsonNode item)
    {
        foreach (JsonNode? slide in item["slides"] as JsonArray ?? [])
        {
            if (slide?["ref"] is JsonValue value)
            {
                yield return value.GetValue<string>();
            }
        }
    }

    // Reads the images that an outline names through the resolver of the host, within the limits of the session. Without a resolver there are none.
    private sealed class ImageReader(PresentationSessionOptions options, CancellationToken cancellationToken) : IDisposable
    {
        private readonly BlobStore _blobs = new();
        private readonly ResourceCache _cache = new();

        public void Dispose()
        {
            _cache.Dispose();
            _blobs.Dispose();
        }

        internal ReadOnlyMemory<byte>? Read(string source)
        {
            if (options.Resources is not { } resolver)
            {
                return null;
            }

            using var scope = new OperationScope(options.Limits, DiagnosticsOptions.Default.CreateReporter(), cancellation: cancellationToken);
            var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = resolver }, scope, _blobs, _cache);
            ResourceOutcome outcome;
            try
            {
                // The builder is synchronous, as the operations are.
                outcome = service.ResolveAsync(new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, source), cancellationToken).AsTask().GetAwaiter().GetResult();
            }
            catch (ArgumentException)
            {
                return null;
            }

            if (!outcome.IsResolved)
            {
                return null;
            }

            using Stream content = _blobs.Get(outcome.Blob!.Value).OpenRead();
            byte[] bytes = new byte[content.Length];
            content.ReadExactly(bytes);
            return bytes;
        }
    }
}
