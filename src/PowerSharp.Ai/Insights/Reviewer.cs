// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai.Insights;

/// <summary>Has the linter and a model look at a presentation, and changes nothing (FR-AIS-050, T39.12.02).</summary>
internal static class Reviewer
{
    internal const string Feature = "review";

    private const int StandardViewTokens = 40_000;
    private const int MaxLintLines = 100;

    // On a sheet with more slides nobody can read a title. The view of the deck has the slides that the sheets leave out.
    private const int SlidesOfASheet = 40;
    private const int MaxSheets = 3;

    // The few operations that a critique needs. The engine checks them again.
    private static readonly StructuredResponses s_responses = new("review", JsonElement.Parse("""
        {
          "type": "object",
          "properties": {
            "findings": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "ref": { "type": "string" },
                  "refs": { "type": "array", "items": { "type": "string" } },
                  "severity": { "enum": ["info", "warning", "error"] },
                  "message": { "type": "string", "minLength": 1 },
                  "operations": {
                    "type": "array",
                    "items": {
                      "anyOf": [
                        {
                          "type": "object",
                          "properties": { "op": { "const": "setText" }, "target": { "type": "string" }, "text": { "type": "string" } },
                          "required": ["op", "target", "text"], "additionalProperties": false
                        },
                        {
                          "type": "object",
                          "properties": { "op": { "const": "replaceText" }, "target": { "type": "string" }, "find": { "type": "string" }, "replace": { "type": "string" } },
                          "required": ["op", "target", "find", "replace"], "additionalProperties": false
                        },
                        {
                          "type": "object",
                          "properties": { "op": { "const": "setNotes" }, "slide": { "type": "string" }, "text": { "type": "string" } },
                          "required": ["op", "slide", "text"], "additionalProperties": false
                        },
                        {
                          "type": "object",
                          "properties": { "op": { "const": "deleteElement" }, "targets": { "type": "array", "items": { "type": "string" } } },
                          "required": ["op", "targets"], "additionalProperties": false
                        },
                        {
                          "type": "object",
                          "properties": { "op": { "const": "moveSlide" }, "slides": { "type": "array", "items": { "type": "string" } }, "position": { "type": "integer" } },
                          "required": ["op", "slides", "position"], "additionalProperties": false
                        }
                      ]
                    }
                  }
                },
                "required": ["ref", "refs", "severity", "message", "operations"],
                "additionalProperties": false
              }
            }
          },
          "required": ["findings"],
          "additionalProperties": false
        }
        """));

    internal static Task<ReviewResult> RunAsync(Presentation presentation, ReviewOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(Feature, options, run => ReviewAsync(run, presentation, options, cancellationToken), cancellationToken);
    }

    private static async Task<ReviewResult> ReviewAsync(FeatureRun run, Presentation presentation, ReviewOptions options, CancellationToken cancellationToken)
    {
        IReadOnlyList<LintFinding> lint;
        using (var measurement = new LayoutMeasurement())
        {
            lint = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build()).Lint(presentation, null, cancellationToken).Findings;
        }

        List<ReviewFinding> findings = [.. lint.Select(static finding => new ReviewFinding(finding.Message)
        {
            RuleId = finding.RuleId,
            Severity = finding.Severity,
            Ref = finding.Ref,
            Citations = finding.Ref.Scope.Kind == RefScopeKind.Slide ? [new ElementRef(finding.Ref.Scope)] : [],
            SuggestedOperations = finding.SuggestedOps,
        })];
        run.MakePartialResult = () => Result(isComplete: false);
        if (presentation.Slides.Count > 0)
        {
            JsonElement answer = run.Require(await RepairLoop.RunAsync(options, run.Meter, CreateMessages(presentation, lint, options, cancellationToken), s_responses, cancellationToken).ConfigureAwait(false));
            JsonElement[] opinions = [.. answer.GetProperty("findings").EnumerateArray().Take(options.MaxFindings)];

            // The operations are tried on a copy, so that the presentation never changes, not even for a moment.
            using Presentation? copy = opinions.Any(static opinion => opinion.GetProperty("operations").GetArrayLength() > 0)
                ? await PresentationAssistant.CopyAsync(presentation, cancellationToken).ConfigureAwait(false)
                : null;
            findings.AddRange(opinions.Select(opinion => Read(opinion, presentation, copy, cancellationToken)));
        }

        run.MakePartialResult = null;
        return Result(isComplete: true);

        ReviewResult Result(bool isComplete)
        {
            return new ReviewResult { IsComplete = isComplete, Usage = run.Meter.Summary, Findings = [.. findings.OrderByDescending(static finding => finding.Severity)] };
        }
    }

    private static List<ChatMessage> CreateMessages(Presentation presentation, IReadOnlyList<LintFinding> lint, ReviewOptions options, CancellationToken cancellationToken)
    {
        string view = presentation.Describe(options.Profile.View with
        {
            MaxTokens = options.Profile.View.MaxTokens ?? StandardViewTokens,
            Tokens = options.Profile.View.Tokens ?? options.Tokens,
            IncludeHidden = true,
        }).ToJson();
        List<ChatMessage> messages =
        [
            .. PromptTemplate.Review.Render(
                [new("Language", options.Language ?? FeatureSettings.DeckLanguage), new("Most findings", FeatureSettings.Number(options.MaxFindings))],
                [
                    new("Findings of the checker", string.Join('\n', lint.Take(MaxLintLines).Select(static finding => finding.RuleId + " " + finding.Ref + ": " + finding.Message))),
                    new("Presentation", view),
                ]),
        ];
        if (options.IncludeImage)
        {
            int[] visible = [.. presentation.Slides.Where(static slide => !slide.Hidden).Select(static slide => slide.Index)];
            foreach (int[] slides in visible.Chunk(SlidesOfASheet).Take(MaxSheets))
            {
                VisionImage image = presentation.RenderContactSheet(new ContactSheetOptions { Slides = PageSelection.Slides(slides) }, cancellationToken).Image;
                messages[^1].Contents.Add(new DataContent(image.Data, image.MediaType));
            }
        }

        return messages;
    }

    private static ReviewFinding Read(JsonElement opinion, Presentation presentation, Presentation? copy, CancellationToken cancellationToken)
    {
        string text = opinion.GetProperty("ref").GetString()!;
        ElementRef? reference = ElementRef.TryParse(text.Trim(), out ElementRef? parsed) && parsed.Resolve(presentation).Node is not null ? parsed : null;
        var slides = presentation.Slides.Select(static slide => ElementRef.Of(slide)).ToHashSet();
        var operations = new List<DeckOperation>();
        var rejected = new List<string>();
        if (copy is not null && opinion.GetProperty("operations") is var proposed && proposed.GetArrayLength() > 0)
        {
            operations.AddRange(proposed.EnumerateArray().Select(static item => item.Deserialize(OperationRegistry.Core.OperationTypeInfo)!));
            var trial = new ApplyOptions(Atomic: true, DryRun: true, IfMatchVersion: null, ReturnDiff: false, Lint: false) { Layout = RenderingLayoutServices.Default };
            ApplyResult result = copy.Apply(operations, trial, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!result.Succeeded)
            {
                // They belong together, so a part of them could do harm.
                rejected.AddRange(result.Errors.Select(static error => error.Code + ": " + error.Message));
                operations.Clear();
            }
        }

        return new ReviewFinding(opinion.GetProperty("message").GetString()!.Trim())
        {
            Severity = opinion.GetProperty("severity").GetString() switch { "error" => DiagnosticSeverity.Error, "warning" => DiagnosticSeverity.Warning, _ => DiagnosticSeverity.Info },
            Ref = reference,
            Citations = FeatureSettings.ReadSlides([text, .. opinion.GetProperty("refs").EnumerateArray().Select(static item => item.GetString())], slides),
            SuggestedOperations = operations,
            RejectedOperations = rejected,
        };
    }
}
