// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Ai;

/// <summary><c>describe_presentation</c>: the <see cref="DeckView"/> of a deck.</summary>
internal sealed class DescribePresentationTool(ToolsetOptions options)
    : Tool<DescribePresentationArguments>(s_definition.Value, options, ToolJsonContext.Default.DescribePresentationArguments)
{
    internal const string Detail = """
        "detail": { "type": "string", "enum": ["outline", "content", "layout", "style", "full"], "default": "content", "description": "outline: titles. content: all text. layout: also positions. style: also formatting. full: everything." }
        """;

    internal const string MaxTokens = """
        "maxTokens": { "type": "integer", "minimum": 256, "description": "Size budget of the result. The host sets an upper limit." }
        """;

    internal const string UnicodeMath = """
        "unicodeMath": { "type": "boolean", "default": false, "description": "Whether equations also have their UnicodeMath text beside the LaTeX." }
        """;

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "describe_presentation",
        "Describe presentation",
        "Reads a deck: slides, shapes and text with the refs that other tools take, and the version. Start here. Example: {\"detail\":\"outline\"}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            {{Detail}},
            "scope": { "type": "array", "items": { "type": "string" }, "description": "Refs to describe, such as slide:256; the whole deck by default." },
            "includeNotes": { "type": "boolean", "default": true, "description": "Whether speaker notes are included." },
            "includeHidden": { "type": "boolean", "default": false, "description": "Whether hidden slides and shapes are included." },
            {{UnicodeMath}},
            {{MaxTokens}}
            """),
        ToolSchemas.Published("deck-view"),
        ToolAnnotations.Reads));

    /// <summary>Describes a deck within the budget, and names the slides that found no room.</summary>
    internal static ToolOutcome Describe(OpenDeck deck, DescribeOptions describe, ToolsetOptions options, int? maxTokens)
    {
        var budget = new ResultBudget(Math.Min(maxTokens ?? options.MaxResultTokens, options.MaxResultTokens), options.Tokens);
        describe = describe with
        {
            Tokens = options.Tokens,
            Layout = describe.Detail >= DetailLevel.Layout ? new RenderingLayoutProvider(deck.Measurement) : null,
        };

        string json = deck.Presentation.Describe(describe).ToJson();
        if (!budget.Fits(json))
        {
            JsonObject root = ToolJson.Read(deck.Presentation.Describe(describe with { MaxTokens = budget.MaxTokens - budget.Reserve }).ToJson());
            var shown = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonNode? slide in root["deck"]?["slides"] as JsonArray ?? [])
            {
                _ = shown.Add(slide!["ref"]!.GetValue<string>());
            }

            string[] missing = [.. SlidesOf(deck.Presentation, describe).Where(slide => !shown.Contains(slide))];
            budget.AddOmitted(root, missing.Length, missing);
            json = budget.Fit(ToolJson.Write(root));
        }

        return new ToolOutcome(json) { Deck = deck.Handle };
    }

    private protected override async ValueTask<ToolOutcome> RunAsync(DescribePresentationArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck => Describe(
                deck,
                new DescribeOptions(arguments.Detail, ResolveRefs(deck.Presentation, arguments.Scope, "/scope"), arguments.IncludeNotes, arguments.IncludeHidden) { UnicodeMath = arguments.UnicodeMath },
                Options,
                arguments.MaxTokens),
            cancellationToken).ConfigureAwait(false);
    }

    // The slides that a view without a budget has.
    private static IEnumerable<string> SlidesOf(Presentation presentation, DescribeOptions describe)
    {
        HashSet<string>? scope = describe.Scope is { } refs && !refs.Contains(ElementRef.Deck)
            ? [.. refs.Where(static item => item.Scope.Kind == RefScopeKind.Slide).Select(static item => item.Scope.ToString())]
            : null;
        return presentation.Slides
            .Where(slide => describe.IncludeHidden || scope is not null || !slide.Hidden)
            .Select(static slide => ElementRef.Of(slide).ToString())
            .Where(slide => scope is null || scope.Contains(slide));
    }
}

/// <summary><c>describe_slide</c>: the part of the view for one slide.</summary>
internal sealed class DescribeSlideTool(ToolsetOptions options)
    : Tool<DescribeSlideArguments>(s_definition.Value, options, ToolJsonContext.Default.DescribeSlideArguments)
{
    internal const string SlideProperty = """
        "slide": { "type": "string", "description": "Ref of the slide, such as slide:256, or slide#1 for the first slide." }
        """;

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "describe_slide",
        "Describe slide",
        "Reads one slide: its shapes, text and refs. Use detail layout before you move or resize shapes. Example: {\"slide\":\"slide:256\",\"detail\":\"layout\"}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            {{SlideProperty}},
            {{DescribePresentationTool.Detail}},
            "includeNotes": { "type": "boolean", "default": true, "description": "Whether the speaker notes are included." },
            {{DescribePresentationTool.UnicodeMath}},
            {{DescribePresentationTool.MaxTokens}}
            """,
            "\"slide\""),
        ToolSchemas.Published("deck-view"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DescribeSlideArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck =>
            {
                var slide = ElementRef.Of(ResolveSlide(deck.Presentation, arguments.Slide, "/slide"));
                ToolOutcome outcome = DescribePresentationTool.Describe(
                    deck, new DescribeOptions(arguments.Detail, [slide], arguments.IncludeNotes, IncludeHidden: true) { UnicodeMath = arguments.UnicodeMath }, Options, arguments.MaxTokens);
                return outcome with { Slide = slide };
            },
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary><c>describe_template</c>: the <see cref="TemplateView"/> of a deck.</summary>
internal sealed class DescribeTemplateTool(ToolsetOptions options) : Tool<DeckArguments>(s_definition.Value, options, ToolJsonContext.Default.DeckArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "describe_template",
        "Describe template",
        "Reads what a deck offers for new slides: slide size, theme colors and fonts, and the layouts with their placeholders and how much text fits. Example: {}",
        ToolSchemas.Input(ToolSchemas.DeckProperty),
        ToolSchemas.Published("template-view"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(DeckArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        string view = await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck => TemplateViewWriter.ToJson(deck.Presentation.DescribeTemplate(new LayoutCapacityEstimator(), cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(view, TrimmableList.Of("layouts", "ref"), TrimmableList.Of("themes", "master")));
    }
}
