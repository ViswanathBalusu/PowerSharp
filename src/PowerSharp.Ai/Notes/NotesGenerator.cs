// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Disclosure;

namespace PowerSharp.Ai.Notes;

/// <summary>Has a model write speaker notes (FR-AIS-171, T39.10.03).</summary>
internal static class NotesGenerator
{
    internal const string Feature = "notes";

    private static readonly StructuredResponses s_responses = new("speaker_notes", JsonElement.Parse("""
        { "type": "object", "properties": { "notes": { "type": "string", "minLength": 1 } }, "required": ["notes"], "additionalProperties": false }
        """));

    internal static Task<NotesResult> RunAsync(Presentation presentation, NotesOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(
            Feature, options, run => ApprovalPolicy.OnDeckAsync(presentation, options, deck => GenerateAsync(run, deck, options, cancellationToken), cancellationToken), cancellationToken);
    }

    /// <summary>Counts words as a speaker does: a sign of Chinese or Japanese counts half, because these have no spaces.</summary>
    internal static int CountWords(string text)
    {
        int words = 0;
        int signs = 0;
        bool isInWord = false;
        foreach (char c in text)
        {
            bool isSign = c is (>= '\u3040' and <= '\u30FF') or (>= '\u3400' and <= '\u9FFF');
            bool isWord = !isSign && !char.IsWhiteSpace(c);
            words += isWord && !isInWord ? 1 : 0;
            signs += isSign ? 1 : 0;
            isInWord = isWord;
        }

        return words + (signs / 2);
    }

    private static async Task<NotesResult> GenerateAsync(FeatureRun run, Presentation presentation, NotesOptions options, CancellationToken cancellationToken)
    {
        long version = presentation.Version;
        var slides = new List<Slide>();
        var skipped = new List<ElementRef>();
        foreach (Slide slide in presentation.Slides.Where(slide => (options.IncludeHidden || !slide.Hidden) && slide.Shapes.Shapes.Count > 0))
        {
            if (!options.Overwrite && !string.IsNullOrWhiteSpace(slide.Notes?.Text))
            {
                skipped.Add(ElementRef.Of(slide));
            }
            else
            {
                slides.Add(slide);
            }
        }

        var operations = new List<DeckOperation>();
        var written = new List<Slide>();
        run.MakePartialResult = () => operations.Count == 0 || !ApprovalPolicy.AllowsPartialChanges(options) ? null : Finish(isComplete: false);
        foreach (Slide slide in slides)
        {
            var reference = ElementRef.Of(slide);
            string view = presentation.Describe(options.Profile.View with { Scope = [reference], IncludeNotes = false, IncludeHidden = true }).ToJson();
            JsonElement answer = run.Require(await RepairLoop.RunAsync(
                options,
                run.Meter,
                PromptTemplate.Notes.Render(
                    [new("Language", options.Language ?? FeatureSettings.DeckLanguage), new("Number of words", FeatureSettings.Number(options.TargetWords))],
                    [.. options.Sources.Select(static (text, i) => new PromptContent("Source " + FeatureSettings.Number(i + 1), text)), new("Slide", view)]),
                s_responses,
                value => Check(value, options),
                cancellationToken).ConfigureAwait(false));
            operations.Add(new SetNotesOperation { Slide = reference.ToString(), Text = TextOf(answer), Mode = NotesMode.Replace });
            written.Add(slide);
        }

        run.MakePartialResult = null;
        int overwritten = written.Count(static slide => !string.IsNullOrWhiteSpace(slide.Notes?.Text));
        await ApprovalPolicy.RequireAsync(
            run,
            presentation,
            options,
            operations,
            "Write speaker notes for " + FeatureSettings.Number(written.Count) + " slides, over the notes of " + FeatureSettings.Number(overwritten) + " of them.",
            version,
            cancellationToken).ConfigureAwait(false);
        return Finish(isComplete: true);

        NotesResult Finish(bool isComplete)
        {
            IReadOnlyList<AiChangeRecord> changes = operations.Count == 0
                ? []
                : OperationGate.Apply(
                    presentation,
                    Feature,
                    run.Meter.ReportedModelId,
                    options,
                    operations,
                    (_, _) => written.Select(static slide => new AiChange(ElementRef.Of(slide.Notes!), AiChangeKind.Generated)),
                    version,
                    cancellationToken).Records;
            return new NotesResult
            {
                IsComplete = isComplete,
                IsDryRun = options.DryRun,
                Changes = changes,
                Operations = operations,
                Usage = run.Meter.Summary,
                Written = [.. written.Select(static slide => ElementRef.Of(slide))],
                Skipped = skipped,
            };
        }
    }

    // A line is a paragraph, and an empty one is none.
    private static string TextOf(JsonElement answer)
    {
        return string.Join('\n', FeatureSettings.WithoutControls(answer.GetProperty("notes").GetString()!).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static IReadOnlyList<string> Check(JsonElement answer, NotesOptions options)
    {
        int words = CountWords(TextOf(answer));
        return words == 0
            ? ["/notes: The notes are empty."]
            : words > 2 * options.TargetWords
            ? [string.Create(CultureInfo.InvariantCulture, $"/notes: The notes have {words} words. Write about {options.TargetWords}.")]
            : [];
    }
}
