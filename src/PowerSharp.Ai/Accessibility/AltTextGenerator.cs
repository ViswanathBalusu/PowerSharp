// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Disclosure;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai.Accessibility;

/// <summary>Has a model describe the elements that have no alternative text (FR-AIS-030, FR-AIS-170, T39.10.02).</summary>
internal static class AltTextGenerator
{
    internal const string Feature = "altText";

    private static readonly StructuredResponses s_responses = new("alt_text", JsonElement.Parse("""
        {
          "type": "object",
          "properties": {
            "altText": { "type": "string" },
            "decorative": { "type": "boolean" },
            "confidence": { "type": "number", "minimum": 0, "maximum": 1 }
          },
          "required": ["altText", "decorative", "confidence"],
          "additionalProperties": false
        }
        """));

    internal static Task<AltTextResult> RunAsync(Presentation presentation, AltTextOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(
            Feature, options, run => ApprovalPolicy.OnDeckAsync(presentation, options, deck => GenerateAsync(run, deck, options, cancellationToken), cancellationToken), cancellationToken);
    }

    private static async Task<AltTextResult> GenerateAsync(FeatureRun run, Presentation presentation, AltTextOptions options, CancellationToken cancellationToken)
    {
        long version = presentation.Version;
        IReadOnlyList<AltTextCandidate> candidates = AltTextCandidates.Find(presentation, cancellationToken);
        var operations = new List<DeckOperation>();
        var described = new List<ElementRef>();
        var decorative = new List<ElementRef>();
        run.MakePartialResult = () => operations.Count == 0 || !ApprovalPolicy.AllowsPartialChanges(options) ? null : Finish(isComplete: false);
        foreach (AltTextCandidate candidate in candidates)
        {
            JsonElement answer = run.Require(await RepairLoop.RunAsync(
                options, run.Meter, CreateMessages(candidate, options, cancellationToken), s_responses, value => Check(value, options), cancellationToken).ConfigureAwait(false));
            if (IsSurelyDecorative(answer, options))
            {
                operations.Add(new SetDecorativeOperation { Target = candidate.Ref.ToString(), Decorative = true });
                decorative.Add(candidate.Ref);
            }
            else
            {
                operations.Add(new SetAltTextOperation { Target = candidate.Ref.ToString(), AltText = TextOf(answer) });
                described.Add(candidate.Ref);
            }
        }

        run.MakePartialResult = null;
        await ApprovalPolicy.RequireAsync(
            run, presentation, options, operations, "Write alternative texts for " + FeatureSettings.Number(operations.Count) + " elements that have none.", version, cancellationToken).ConfigureAwait(false);
        return Finish(isComplete: true);

        AltTextResult Finish(bool isComplete)
        {
            IReadOnlyList<AiChangeRecord> changes = operations.Count == 0
                ? []
                : OperationGate.Apply(
                    presentation,
                    Feature,
                    run.Meter.ReportedModelId,
                    options,
                    operations,
                    static (deck, results) => OperationGate.Elements(deck, results, AiChangeKind.Generated),
                    version,
                    cancellationToken).Records;
            return new AltTextResult
            {
                IsComplete = isComplete,
                IsDryRun = options.DryRun,
                Changes = changes,
                Operations = operations,
                Usage = run.Meter.Summary,
                Described = described,
                MarkedDecorative = decorative,
                NotDescribed = [.. candidates.Skip(operations.Count).Select(static candidate => candidate.Ref)],
            };
        }
    }

    private static List<ChatMessage> CreateMessages(AltTextCandidate candidate, AltTextOptions options, CancellationToken cancellationToken)
    {
        VisionImage image = candidate.RenderCrop(cancellationToken);
        var content = new List<PromptContent> { new("Slide title", candidate.SlideTitle), new("Text near the element", candidate.NearbyText) };
        List<ChatMessage> messages =
        [
            .. PromptTemplate.AltText.Render(
                [
                    new("Language", options.Language ?? FeatureSettings.DeckLanguage),
                    new("Kind of element", candidate.Kind),
                    new("Most characters", options.MaxLength.ToString(CultureInfo.InvariantCulture)),
                ],
                content),
        ];
        messages[^1].Contents.Add(new DataContent(image.Data, image.MediaType));
        return messages;
    }

    private static bool IsSurelyDecorative(JsonElement answer, AltTextOptions options)
    {
        return answer.GetProperty("decorative").GetBoolean() && answer.GetProperty("confidence").GetDouble() >= options.DecorativeConfidence;
    }

    // One line, whatever the model writes.
    private static string TextOf(JsonElement answer)
    {
        return string.Join(' ', FeatureSettings.WithoutControls(answer.GetProperty("altText").GetString()!).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static IReadOnlyList<string> Check(JsonElement answer, AltTextOptions options)
    {
        if (IsSurelyDecorative(answer, options))
        {
            return [];
        }

        string text = TextOf(answer);
        return text.Length == 0
            ? ["/altText: The text is empty. Describe the element."]
            : text.Length > options.MaxLength
            ? [string.Create(CultureInfo.InvariantCulture, $"/altText: The text has {text.Length} characters. At most {options.MaxLength} are allowed.")]
            : [];
    }
}
