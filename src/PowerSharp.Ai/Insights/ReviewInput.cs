// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai.Insights;

/// <summary>What a model gets that looks at a whole presentation: the findings of the linter, the view and the images. A review and the last rounds of a generation share it.</summary>
internal static class ReviewInput
{
    /// <summary>The JSON Schema of the few operations that a critique needs. The engine checks them again.</summary>
    internal const string OperationSchema = """
        {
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
        """;

    private const int StandardViewTokens = 40_000;
    private const int MaxLintLines = 100;

    // On a sheet with more slides nobody can read a title. The view of the deck has the slides that the sheets leave out.
    private const int SlidesOfASheet = 40;
    private const int MaxSheets = 3;

    /// <summary>Runs the linter with the rules that need text layout.</summary>
    internal static IReadOnlyList<LintFinding> Lint(Presentation presentation, CancellationToken cancellationToken)
    {
        using var measurement = new LayoutMeasurement();
        return CreateLinter(measurement).Lint(presentation, null, cancellationToken).Findings;
    }

    /// <summary>Makes a linter with the rules that need text layout.</summary>
    internal static DeckLinter CreateLinter(LayoutMeasurement measurement)
    {
        return new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());
    }

    /// <summary>Makes the messages of a call.</summary>
    /// <param name="template">The prompt.</param>
    /// <param name="settings">Its settings.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="findings">The findings of the linter, one in each line.</param>
    /// <param name="options">The options of the feature.</param>
    /// <param name="includeImage">Whether the model gets images of the slides.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The messages.</returns>
    internal static List<ChatMessage> CreateMessages(
        PromptTemplate template,
        IReadOnlyList<KeyValuePair<string, string>> settings,
        Presentation presentation,
        IReadOnlyList<string> findings,
        AiFeatureOptions options,
        bool includeImage,
        CancellationToken cancellationToken)
    {
        string view = presentation.Describe(options.Profile.View with
        {
            MaxTokens = options.Profile.View.MaxTokens ?? StandardViewTokens,
            Tokens = options.Profile.View.Tokens ?? options.Tokens,
            IncludeHidden = true,
        }).ToJson();
        List<ChatMessage> messages = [.. template.Render(settings, [new("Findings of the checker", string.Join('\n', findings.Take(MaxLintLines))), new("Presentation", view)])];
        if (includeImage)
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
}
