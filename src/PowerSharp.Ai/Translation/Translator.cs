// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Disclosure;

namespace PowerSharp.Ai.Translation;

/// <summary>Runs a translation: segments, calls, checks, and the changes at the end (FR-AIS-040).</summary>
internal static class Translator
{
    internal const string Feature = "translate";

    // How much text goes into one call. A model loses count of the marks when there are many.
    private const int StandardTokens = 2_000;
    private const int CompactTokens = 600;
    private const int MaxSegments = 60;

    private static readonly StructuredResponses s_responses = new("translation", JsonElement.Parse("""
        {
          "type": "object",
          "properties": {
            "segments": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": { "id": { "type": "integer", "minimum": 1, "maximum": 2147483647 }, "text": { "type": "string" } },
                "required": ["id", "text"],
                "additionalProperties": false
              }
            }
          },
          "required": ["segments"],
          "additionalProperties": false
        }
        """));

    internal static Task<TranslationResult> RunAsync(Presentation presentation, string language, TranslateOptions options, CancellationToken cancellationToken)
    {
        options = options.InPlace ? options : ApprovalPolicy.ForNewPresentation(options);
        return FeatureRun.RunAsync(Feature, options, run => TranslateAsync(run, presentation, language, options, cancellationToken), cancellationToken);
    }

    private static async Task<TranslationResult> TranslateAsync(FeatureRun run, Presentation original, string language, TranslateOptions options, CancellationToken cancellationToken)
    {
        // The copy comes first: its text is what the model gets, so a change of the original in the meantime does no harm.
        Presentation target = original;
        if (!options.InPlace)
        {
            target = await PresentationAssistant.CopyAsync(original, cancellationToken).ConfigureAwait(false);
            run.Owned = target;
        }

        var applier = new TranslationApplier(target, language, options);
        var translated = new List<(TranslationSegment Segment, IReadOnlyList<TranslatedMark> Marks)>();
        run.MakePartialResult = () => options.InPlace || translated.Count == 0 ? null : Finish(run, target, applier, language, options, isComplete: false, cancellationToken);
        foreach (List<TranslationSegment> segments in Batches(applier.Segments, options))
        {
            IReadOnlyList<IReadOnlyList<TranslatedMark>> translations = [];
            StructuredAnswer answer = await RepairLoop.RunAsync(
                options,
                run.Meter,
                PromptTemplate.Translate.Render([new("Target language", language)], [new("Segments", string.Join('\n', segments.Select(LineOf)), IsMarkup: true)]),
                s_responses,
                value => Check(segments, value, run.Meter.Redaction, out translations),
                cancellationToken).ConfigureAwait(false);
            _ = run.Require(answer);
            for (int i = 0; i < segments.Count; i++)
            {
                translated.Add((segments[i], translations[i]));
                applier.Add(segments[i], translations[i]);
            }
        }

        run.MakePartialResult = null;
        if (options.InPlace && translated.Count > 0)
        {
            // The changes are several batches. They are tried on a copy, so that one that fails leaves nothing behind.
            using Presentation trial = await PresentationAssistant.CopyAsync(original, cancellationToken).ConfigureAwait(false);
            var trialApplier = new TranslationApplier(trial, language, options);
            foreach ((TranslationSegment segment, IReadOnlyList<TranslatedMark> marks) in translated)
            {
                trialApplier.Add(segment, marks);
            }

            TranslationResult tried = Finish(run, trial, trialApplier, language, options with { Disclosure = null }, isComplete: true, cancellationToken);
            if (options.DryRun)
            {
                return tried with { Presentation = original };
            }

            await ApprovalPolicy.RequireAsync(
                run,
                original,
                options,
                applier.CreateOperations(),
                "Write the translation of " + FeatureSettings.Number(translated.Count) + " texts over the texts of the presentation.",
                applier.Version,
                cancellationToken).ConfigureAwait(false);
            cancellationToken = CancellationToken.None;
        }

        return Finish(run, target, applier, language, options, isComplete: true, cancellationToken);
    }

    private static IReadOnlyList<string> Check(
        List<TranslationSegment> segments, JsonElement answer, RedactionMap redaction, out IReadOnlyList<IReadOnlyList<TranslatedMark>> translations)
    {
        IReadOnlyList<string> errors = RunIdValidator.Read(segments, answer, out translations);
        if (errors.Count > 0)
        {
            return errors;
        }

        // A placeholder that the model left out would take the value out of the deck.
        var lost = new List<string>();
        for (int i = 0; i < segments.Count; i++)
        {
            if (!redaction.HasAllOf(string.Concat(segments[i].Marks.Select(static mark => mark.Text)), string.Concat(translations[i].Select(static mark => mark.Text))))
            {
                lost.Add("segment " + FeatureSettings.Number(segments[i].Id) + ": a placeholder in square brackets is missing. Keep each one as it is.");
            }
        }

        return lost;
    }

    private static string LineOf(TranslationSegment segment)
    {
        return segment.Id.ToString(CultureInfo.InvariantCulture) + ": " + segment.Markup;
    }

    private static IEnumerable<List<TranslationSegment>> Batches(IReadOnlyList<TranslationSegment> segments, TranslateOptions options)
    {
        int room = options.Profile.View.MaxTokens is null ? StandardTokens : CompactTokens;
        var batch = new List<TranslationSegment>();
        int used = 0;
        foreach (TranslationSegment segment in segments)
        {
            int tokens = options.Tokens.Count(LineOf(segment));
            if (batch.Count > 0 && (used + tokens > room || batch.Count == MaxSegments))
            {
                yield return batch;
                batch = [];
                used = 0;
            }

            batch.Add(segment);
            used += tokens;
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    private static TranslationResult Finish(
        FeatureRun run, Presentation target, TranslationApplier applier, string language, TranslateOptions options, bool isComplete, CancellationToken cancellationToken)
    {
        var changes = new List<AiChangeRecord>();
        var made = new List<DeckOperation>();
        IReadOnlyList<LintFinding> findings = [];
        IReadOnlyList<DeckOperation> operations = applier.CreateOperations();
        if (operations.Count > 0)
        {
            Apply(operations, applier.Version, applier.RequireAll);
            findings = new OverflowFixer(target, options.Overflow, fixes => Apply(fixes, null, null), cancellationToken).Fix([.. changes.Select(static change => change.Ref)]);
        }

        return new TranslationResult(target, !options.InPlace, language)
        {
            IsComplete = isComplete,
            IsDryRun = options.DryRun,

            // A shape whose text was made to fit has changed twice, at two times.
            Changes = [.. changes.DistinctBy(static change => (change.Ref, change.Kind))],
            Operations = made,
            Usage = run.Meter.Summary,
            Findings = findings,
            SegmentCount = applier.Segments.Count,
            TranslatedCount = applier.Count,
            NotTranslated = applier.NotTranslated,
        };

        void Apply(IReadOnlyList<DeckOperation> batch, long? version, Action<IReadOnlyList<OperationResult>>? check)
        {
            (IReadOnlyList<AiChangeRecord> records, ApplyResult result) = OperationGate.Apply(
                target,
                Feature,
                run.Meter.ReportedModelId,
                options,
                batch,
                static (deck, results) => OperationGate.Elements(deck, results, AiChangeKind.Edited),
                version,
                cancellationToken);
            check?.Invoke(result.Operations);
            made.AddRange(batch);
            changes.AddRange(records);
        }
    }
}
