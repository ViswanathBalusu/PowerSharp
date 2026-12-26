// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Ai;

/// <summary><c>generate_alt_text</c>: <see cref="PresentationAssistant.GenerateAltTextAsync"/> on an open deck.</summary>
internal sealed class GenerateAltTextTool(ToolsetOptions options, FeatureToolSettings settings) : FeatureTool<AltTextArguments>(s_definition.Value, options, settings, ToolJsonContext.Default.AltTextArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.AltText,
        "Generate alt text",
        "Has the configured model look at every picture, chart and drawing without alternative text and write one. Texts that are there stay. Example: {\"language\":\"en-US\"}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "BCP 47 tag of the texts; the language of each slide when absent." },
            {{Enhancements.DryRunProperty}}
            """),
        ToolSchemas.Published("apply-result", $$"""
            "described": { "type": "array", "items": { "type": "string" }, "description": "Refs of the elements that got a text." },
            "decorative": { "type": "array", "items": { "type": "string" }, "description": "Refs of the elements that were marked as decoration." },
            {{UsageProperty}}
            """),
        new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: false, OpenWorld: true)));

    private protected override ValueTask<ToolOutcome> RunAsync(AltTextArguments arguments, CancellationToken cancellationToken)
    {
        RequireLanguage(arguments.Language);
        AltTextOptions run = Configure(new AltTextOptions { Language = arguments.Language });
        return ChangeAsync(
            ResolveDeck(arguments.Deck),
            arguments.DryRun,
            "describe",
            copy => PresentationAssistant.GenerateAltTextAsync(copy, run, cancellationToken),
            static result => new FeatureBatch(
                "Write alternative texts for " + MessageText.Invariant(result.Described.Count) + " elements and mark " + MessageText.Invariant(result.MarkedDecorative.Count) + " as decoration.",
                TakesAway: false,
                Lines([.. result.Operations.OfType<SetAltTextOperation>().Select(static item => item.Target + ": " + Line(item.AltText ?? string.Empty))]),
                root =>
                {
                    root["described"] = Refs(result.Described);
                    root["decorative"] = Refs(result.MarkedDecorative);
                }),
            cancellationToken);
    }
}

/// <summary><c>generate_notes</c>: <see cref="PresentationAssistant.GenerateNotesAsync"/> on an open deck.</summary>
internal sealed class GenerateNotesTool(ToolsetOptions options, FeatureToolSettings settings) : FeatureTool<NotesArguments>(s_definition.Value, options, settings, ToolJsonContext.Default.NotesArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.Notes,
        "Generate speaker notes",
        "Has the configured model write speaker notes for every slide without notes. With overwrite, notes that are there are replaced. Example: {\"targetWords\":80}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "BCP 47 tag of the notes; the language of each slide when absent." },
            "overwrite": { "type": "boolean", "default": false, "description": "Whether slides that have notes get new ones." },
            "targetWords": { "type": "integer", "minimum": 1, "maximum": 5000, "default": 120, "description": "About how many words the notes of a slide have." },
            {{Enhancements.DryRunProperty}}
            """),
        ToolSchemas.Published("apply-result", $$"""
            "written": { "type": "array", "items": { "type": "string" }, "description": "Refs of the slides that got notes." },
            "skipped": { "type": "array", "items": { "type": "string" }, "description": "Refs of the slides that have notes and kept them." },
            {{UsageProperty}}
            """),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: true)));

    private protected override ValueTask<ToolOutcome> RunAsync(NotesArguments arguments, CancellationToken cancellationToken)
    {
        RequireLanguage(arguments.Language);
        NotesOptions run = Configure(new NotesOptions { Language = arguments.Language, Overwrite = arguments.Overwrite, TargetWords = arguments.TargetWords });
        return ChangeAsync(
            ResolveDeck(arguments.Deck),
            arguments.DryRun,
            "write",
            copy => PresentationAssistant.GenerateNotesAsync(copy, run, cancellationToken),
            result => new FeatureBatch(
                "Write speaker notes for " + MessageText.Invariant(result.Written.Count) + " slides" + (arguments.Overwrite ? ", over the notes that they have." : "."),
                TakesAway: arguments.Overwrite,
                Lines([.. result.Operations.OfType<SetNotesOperation>().Select(static item => item.Slide + ": " + Line(item.Text ?? string.Empty))]),
                root =>
                {
                    root["written"] = Refs(result.Written);
                    root["skipped"] = Refs(result.Skipped);
                }),
            cancellationToken);
    }
}

/// <summary><c>translate_presentation</c>: <see cref="PresentationAssistant.TranslateAsync"/> into a new deck, or in the deck. The host of a run has one deck only, so there it is always that one.</summary>
internal sealed class TranslatePresentationTool(ToolsetOptions options, FeatureToolSettings settings)
    : FeatureTool<TranslateArguments>(options.Session!.BuildTarget is null ? s_definition.Value : s_replacing.Value, options, settings, ToolJsonContext.Default.TranslateArguments)
{
    private const string Members = $$"""
        "deck": { "type": "string", "description": "Handle of the new deck; missing when the deck itself was translated." },
        "version": { "type": "integer", "description": "The version of the new deck." },
        "language": { "type": "string" },
        "translated": { "type": "integer", "description": "How many texts were translated." },
        "notTranslated": { "type": "array", "items": { "type": "string" }, "description": "Refs of the charts and diagrams whose text stays as it is." },
        "isComplete": { "type": "boolean", "description": "Whether every text was translated. When not, the new deck has the texts that were, and usage says how far the budget went." },
        {{FindingsProperty}},
        {{UsageProperty}}
        """;

    private const string Included = """
        "includeNotes": { "type": "boolean", "default": true, "description": "Whether speaker notes are translated." },
        "includeAltText": { "type": "boolean", "default": true, "description": "Whether alternative texts are translated." }
        """;

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        FeatureTools.Translate,
        "Translate presentation",
        "Has the configured model translate a deck into a new one, with its formatting. The original stays unless inPlace is set. Charts and diagrams keep their text. Example: {\"language\":\"de-DE\"}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            "language": { "type": "string", "description": "BCP 47 tag of the language to translate into, such as de-DE." },
            "inPlace": { "type": "boolean", "default": false, "description": "Whether the deck itself is changed instead of a copy." },
            {{Included}},
            {{Enhancements.DryRunProperty}}
            """,
            "\"language\""),
        Enhancements.Either("apply-result", Members, "deck", "language", "translated"),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: true)));

    private static readonly Lazy<ToolDefinition> s_replacing = new(() => new ToolDefinition(
        FeatureTools.Translate,
        "Translate presentation",
        "Translates the texts of the deck, with its formatting. Charts and diagrams keep their text. Example: {\"language\":\"de-DE\"}",
        ToolSchemas.Input(
            $$"""
            "language": { "type": "string", "description": "BCP 47 tag of the language to translate into, such as de-DE." },
            {{Included}},
            {{Enhancements.DryRunProperty}}
            """,
            "\"language\""),
        ToolSchemas.Published("apply-result", Members),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: true)));

    private protected override async ValueTask<ToolOutcome> RunAsync(TranslateArguments arguments, CancellationToken cancellationToken)
    {
        RequireLanguage(arguments.Language);
        TranslateOptions run = Configure(new TranslateOptions { IncludeNotes = arguments.IncludeNotes, IncludeAltText = arguments.IncludeAltText });
        DeckHandle deck = Session.BuildTarget ?? ResolveDeck(arguments.Deck);
        if (arguments.InPlace || arguments.DryRun || Session.BuildTarget is not null)
        {
            return await ChangeAsync(
                deck,
                arguments.DryRun,
                "translate",
                async copy =>
                {
                    // The translation of the copy is only there to try the operations: they are made again on the deck.
                    TranslationResult result = await TranslateAsync(copy, arguments.Language, run, cancellationToken).ConfigureAwait(false);
                    result.Presentation.Dispose();
                    return result;
                },
                static result => new FeatureBatch(
                    "Write the translation of " + MessageText.Invariant(result.TranslatedCount) + " texts into " + MessageText.Sanitize(result.Language) + " over the texts of the deck.",
                    TakesAway: true,
                    Written: null,
                    root => Report(root, result)),
                cancellationToken).ConfigureAwait(false);
        }

        RequireRoom();
        if (Approval is not null && Options.ApprovalScope == ApprovalScope.EveryChange)
        {
            // The new deck takes nothing away, so what is asked is whether there may be one. That is asked before the model works.
            _ = await RequireApprovalAsync(
                new ApprovalRequest { Tool = Name, Summary = "Make a new deck with the translation into " + MessageText.Sanitize(arguments.Language) + ".", Deck = deck },
                cancellationToken).ConfigureAwait(false);
        }

        (Presentation original, _) = await CopyAsync(deck, willChange: false, cancellationToken).ConfigureAwait(false);
        TranslationResult translated;
        using (original)
        {
            try
            {
                translated = await StepAsync(
                    "translate", 0.1, ProgressPhase.Reading, async () => await TranslateAsync(original, arguments.Language, run, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            }
            catch (PowerSharpAiException exception) when (exception is { Cause: not AiFailureCause.Feature, PartialResult: TranslationResult part } && exception.InnerException is not ToolInterruptedException)
            {
                translated = part;
            }
        }

        (DeckHandle handle, long version) = Keep(translated.Presentation);
        var root = new JsonObject { ["deck"] = handle.ToString(), ["version"] = version };
        Report(root, translated);
        AddUsage(root, translated.Usage);
        return Finish(root, handle, TrimmableList.Of("findings", "ref"), TrimmableList.Plain("notTranslated"));
    }

    private static Task<TranslationResult> TranslateAsync(Presentation deck, string language, TranslateOptions options, CancellationToken cancellationToken)
    {
        return PresentationAssistant.TranslateAsync(deck, language, options, cancellationToken);
    }

    private static void Report(JsonObject root, TranslationResult result)
    {
        root["language"] = result.Language;
        root["translated"] = result.TranslatedCount;
        root["notTranslated"] = Refs(result.NotTranslated);
        root["isComplete"] = result.IsComplete;
        root["findings"] = Findings(result.Findings);
    }
}
