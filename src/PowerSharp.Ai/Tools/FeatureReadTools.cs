// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.Embeddings;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Ai;

/// <summary><c>summarize_presentation</c>: <see cref="PresentationAssistant.SummarizeAsync"/> on an open deck.</summary>
internal sealed class SummarizePresentationTool(ToolsetOptions options, FeatureToolSettings settings)
    : FeatureTool<SummarizeArguments>(s_definition.Value, options, settings, ToolJsonContext.Default.SummarizeArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.Summarize,
        "Summarize presentation",
        "Has the configured model summarize a deck in statements that name their slides. Do not rely on a statement without refs. Example: {\"includeSections\":true}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "BCP 47 tag of the summary; the language of the deck when absent." },
            "maxStatements": { "type": "integer", "minimum": 1, "maximum": 50, "default": 5, "description": "The most statements." },
            "includeSections": { "type": "boolean", "default": false, "description": "Whether every section gets a summary of its own." }
            """),
        ToolSchemas.Output(
            $$"""
            "deck": { "type": "string", "description": "Handle of the deck." },
            "statements": {{StatementsSchema}},
            "sections": {
              "type": "array",
              "items": { "type": "object", "properties": { "name": { "type": "string" }, "statements": {{StatementsSchema}} }, "required": ["name", "statements"] }
            },
            {{UsageProperty}}
            """,
            "\"deck\",\"statements\",\"usage\""),
        FeatureReads.Annotations));

    private protected override async ValueTask<ToolOutcome> RunAsync(SummarizeArguments arguments, CancellationToken cancellationToken)
    {
        RequireLanguage(arguments.Language);
        SummaryOptions run = Configure(new SummaryOptions { Language = arguments.Language, MaxStatements = arguments.MaxStatements, IncludeSections = arguments.IncludeSections });
        DeckHandle deck = ResolveDeck(arguments.Deck);
        (Presentation copy, _) = await CopyAsync(deck, willChange: false, cancellationToken).ConfigureAwait(false);
        using (copy)
        {
            SummaryResult result = await StepAsync(
                "read", 0.1, ProgressPhase.Reading, async () => await PresentationAssistant.SummarizeAsync(copy, run, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            var root = new JsonObject { ["deck"] = deck.ToString(), ["statements"] = Statements(result.Statements) };
            if (arguments.IncludeSections)
            {
                root["sections"] = new JsonArray([.. result.Sections.Select(static item => (JsonNode)new JsonObject { ["name"] = item.Name, ["statements"] = Statements(item.Statements) })]);
            }

            AddUsage(root, result.Usage);
            return Finish(root, deck, TrimmableList.Plain("sections"), TrimmableList.OfMany("statements", "refs"));
        }
    }
}

/// <summary><c>review_presentation</c>: <see cref="PresentationAssistant.ReviewAsync"/> on an open deck.</summary>
internal sealed class ReviewPresentationTool(ToolsetOptions options, FeatureToolSettings settings) : FeatureTool<ReviewArguments>(s_definition.Value, options, settings, ToolJsonContext.Default.ReviewArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.Review,
        "Review presentation",
        "Has the configured model look at a deck next to the linter. It changes nothing: a finding can have operations for apply_operations. For the linter alone, use lint_presentation. Example: {\"maxFindings\":5}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "BCP 47 tag of the findings of the model; the language of the deck when absent." },
            "maxFindings": { "type": "integer", "minimum": 1, "maximum": 100, "default": 10, "description": "The most findings of the model. Those of the linter are not counted." }
            """),
        ToolSchemas.Output(
            $$"""
            "deck": { "type": "string", "description": "Handle of the deck." },
            "findings": {
              "type": "array",
              "description": "The findings, the most severe first.",
              "items": {
                "type": "object",
                "properties": {
                  "message": { "type": "string" },
                  "severity": { "type": "string" },
                  "ruleId": { "type": "string", "description": "The lint rule; missing for an opinion of the model." },
                  "ref": { "type": "string" },
                  "refs": { "type": "array", "items": { "type": "string" }, "description": "The slides that it is about." },
                  "ops": { "type": "array", "items": { "type": "object" }, "description": "Operations that solve it. Nothing is applied." }
                },
                "required": ["message", "severity", "refs"]
              }
            },
            {{UsageProperty}}
            """,
            "\"deck\",\"findings\",\"usage\""),
        FeatureReads.Annotations));

    private protected override async ValueTask<ToolOutcome> RunAsync(ReviewArguments arguments, CancellationToken cancellationToken)
    {
        RequireLanguage(arguments.Language);
        ReviewOptions run = Configure(new ReviewOptions { Language = arguments.Language, MaxFindings = arguments.MaxFindings, IncludeImage = Settings.AcceptsImages });
        DeckHandle deck = ResolveDeck(arguments.Deck);
        (Presentation copy, _) = await CopyAsync(deck, willChange: false, cancellationToken).ConfigureAwait(false);
        using (copy)
        {
            ReviewResult result = await StepAsync(
                "review", 0.1, ProgressPhase.Linting, async () => await PresentationAssistant.ReviewAsync(copy, run, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            OperationRegistry registry = Session.Options.Operations;
            var root = new JsonObject { ["deck"] = deck.ToString(), ["findings"] = new JsonArray([.. result.Findings.Select(item => (JsonNode)Describe(item, registry))]) };
            AddUsage(root, result.Usage);
            return Finish(root, deck, TrimmableList.Of("findings", "ref"));
        }
    }

    private static JsonObject Describe(ReviewFinding finding, OperationRegistry registry)
    {
        var item = new JsonObject { ["message"] = finding.Message, ["severity"] = NameOf(finding.Severity) };
        if (finding.RuleId is { } rule)
        {
            item["ruleId"] = rule;
        }

        if (finding.Ref is { } reference)
        {
            item["ref"] = reference.ToString();
        }

        item["refs"] = Refs(finding.Citations);
        if (finding.SuggestedOperations.Count > 0)
        {
            item["ops"] = new JsonArray([.. finding.SuggestedOperations.Select(operation => JsonSerializer.SerializeToNode(operation, registry.OperationTypeInfo))]);
        }

        return item;
    }
}

/// <summary><c>ask_presentation</c>: <see cref="PresentationAssistant.AskAsync"/> on an open deck. Without a generator for vectors the slides that share words with the question are read.</summary>
internal sealed class AskPresentationTool(ToolsetOptions options, FeatureToolSettings settings) : FeatureTool<AskArguments>(s_definition.Value, options, settings, ToolJsonContext.Default.AskArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.Ask,
        "Ask presentation",
        "Has the configured model answer a question from the slides of a deck that match it, with the slides that it took the answer from. found is false when the deck does not say. Example: {\"question\":\"When does the second shop open?\"}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            "question": { "type": "string", "minLength": 1, "maxLength": 4000, "description": "The question." }
            """,
            "\"question\""),
        ToolSchemas.Output(
            $$"""
            "deck": { "type": "string", "description": "Handle of the deck." },
            "found": { "type": "boolean", "description": "Whether the deck has the answer." },
            "statements": {{StatementsSchema}},
            {{UsageProperty}}
            """,
            "\"deck\",\"found\",\"statements\",\"usage\""),
        FeatureReads.Annotations));

    private protected override async ValueTask<ToolOutcome> RunAsync(AskArguments arguments, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(arguments.Question))
        {
            throw new ToolFailureException(ToolError.Argument("/question", "The question is empty."));
        }

        AskOptions run = Configure(new AskOptions { EmbeddingGenerator = Settings.EmbeddingGenerator ?? LexicalEmbeddingGenerator.Instance });
        DeckHandle deck = ResolveDeck(arguments.Deck);
        (Presentation copy, _) = await CopyAsync(deck, willChange: false, cancellationToken).ConfigureAwait(false);
        using (copy)
        {
            AnswerResult result = await StepAsync(
                "answer", 0.1, ProgressPhase.Reading, async () => await PresentationAssistant.AskAsync(copy, arguments.Question, run, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            var root = new JsonObject { ["deck"] = deck.ToString(), ["found"] = result.IsFound, ["statements"] = Statements(result.Statements) };
            AddUsage(root, result.Usage);
            return Finish(root, deck, TrimmableList.OfMany("statements", "refs"));
        }
    }
}

/// <summary>What the features that only read say about themselves: the content of the deck goes to the model, so they reach beyond the open decks, and no two answers are the same.</summary>
internal static class FeatureReads
{
    internal static ToolAnnotations Annotations { get; } = new(ReadOnly: true, Destructive: false, Idempotent: false, OpenWorld: true);
}
