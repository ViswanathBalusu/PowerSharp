// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.Insights;
using PowerSharp.Disclosure;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai.Generation;

/// <summary>
/// Has a model look at the slides that were built from its outline and correct them (FR-AIS-163, T39.09.05). It answers with operations and with the numbers of findings whose own solution
/// it wants; the engine checks both before anything changes.
/// </summary>
internal static class ReviewLoop
{
    private static readonly StructuredResponses s_responses = new("deck_fixes", JsonElement.Parse($$"""
        {
          "type": "object",
          "properties": {
            "fixes": { "type": "array", "items": { "type": "integer", "minimum": 1, "maximum": 10000 } },
            "operations": {
              "type": "array",
              "items": {
                "anyOf": [
                  {
                    "type": "object",
                    "properties": { "op": { "const": "setAltText" }, "target": { "type": "string" }, "altText": { "type": "string" } },
                    "required": ["op", "target", "altText"], "additionalProperties": false
                  },
                  {{ReviewInput.OperationSchema}}
                ]
              }
            }
          },
          "required": ["fixes", "operations"],
          "additionalProperties": false
        }
        """));

    /// <summary>Runs the rounds.</summary>
    /// <param name="run">The run.</param>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="presentation">The presentation that was built.</param>
    /// <param name="findings">What the linter finds in it.</param>
    /// <param name="options">The options.</param>
    /// <param name="applied">Is told of each round: the findings after it and the records of its changes.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A task that ends with the last round.</returns>
    internal static async Task RunAsync(
        FeatureRun run,
        string feature,
        Presentation presentation,
        IReadOnlyList<LintFinding> findings,
        GenerateOptions options,
        Action<IReadOnlyList<LintFinding>, IReadOnlyList<AiChangeRecord>> applied,
        CancellationToken cancellationToken)
    {
        for (int round = 1; round <= options.MaxReviewRounds; round++)
        {
            IReadOnlyList<DeckOperation> operations = [];
            _ = run.Require(await RepairLoop.RunAsync(
                options,
                run.Meter,
                CreateMessages(presentation, findings, options, cancellationToken),
                s_responses,
                value => Check(value, presentation, findings, out operations, cancellationToken),
                cancellationToken).ConfigureAwait(false));

            IReadOnlyList<AiChangeRecord> records = operations.Count == 0
                ? []
                : OperationGate.Apply(
                    presentation,
                    feature,
                    run.Meter.ReportedModelId,
                    options,
                    operations,
                    static (deck, results) => OperationGate.Elements(deck, results, AiChangeKind.Edited),
                    presentation.Version,
                    cancellationToken).Records;
            findings = operations.Count == 0 ? findings : ReviewInput.Lint(presentation, cancellationToken);
            applied(findings, records);

            // The first round is for the eye, also when the linter has nothing to say. A further one needs a reason.
            if (operations.Count == 0 || findings.All(static finding => finding.Severity < DiagnosticSeverity.Warning))
            {
                break;
            }
        }
    }

    private static List<ChatMessage> CreateMessages(Presentation presentation, IReadOnlyList<LintFinding> findings, GenerateOptions options, CancellationToken cancellationToken)
    {
        return ReviewInput.CreateMessages(
            PromptTemplate.Revise,
            [new("Language", options.Language ?? FeatureSettings.DeckLanguage)],
            presentation,
            [.. findings.Select(static (finding, i) =>
                FeatureSettings.Number(i + 1) + (finding.SuggestedOps.Count > 0 ? " (has a solution) " : " ") + finding.RuleId + " " + finding.Ref + ": " + finding.Message)],
            options,
            options.IncludeImage,
            cancellationToken);
    }

    private static IReadOnlyList<string> Check(
        JsonElement answer, Presentation presentation, IReadOnlyList<LintFinding> findings, out IReadOnlyList<DeckOperation> operations, CancellationToken cancellationToken)
    {
        operations = [];
        var made = new List<DeckOperation>();
        foreach (int number in answer.GetProperty("fixes").EnumerateArray().Select(static item => item.GetInt32()).Distinct())
        {
            if (number > findings.Count || findings[number - 1].SuggestedOps.Count == 0)
            {
                return ["/fixes: The finding " + FeatureSettings.Number(number) + " has no solution. Name only findings that have one."];
            }

            made.AddRange(findings[number - 1].SuggestedOps);
        }

        made.AddRange(answer.GetProperty("operations").EnumerateArray().Select(static item => item.Deserialize(OperationRegistry.Core.OperationTypeInfo)!));
        if (made.Count == 0)
        {
            return [];
        }

        ApplyResult tried = OperationGate.Try(presentation, made, presentation.Version, cancellationToken);
        if (!tried.Succeeded)
        {
            return [.. tried.Errors.Select(static error => (string.IsNullOrEmpty(error.JsonPointer) ? "/operations" : error.JsonPointer) + ": " + error.Code + " " + error.Message)];
        }

        operations = made;
        return [];
    }
}
