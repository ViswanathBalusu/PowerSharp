// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace PowerSharp.Agents;

/// <summary>Makes the form for each kind of question (FR-AGT-300, FR-AGT-301). What a button sends has the shape of <see cref="Interaction.ResponseSchema"/>.</summary>
internal static class InteractionSurfaces
{
    /// <summary>What the value of an option of an enum begins with; its place in the list follows. The value itself is a word of the model.</summary>
    internal const string OptionPrefix = "v";

    private const int MaxArguments = 2_000;

    internal static A2uiSurface Create(Interaction interaction)
    {
        var builder = new SurfaceBuilder(interaction.Id);
        builder.Say("title", interaction.Title);
        if (!string.IsNullOrEmpty(interaction.Message))
        {
            builder.Say("message", interaction.Message);
        }

        switch (interaction.Payload)
        {
            case ApprovalPayload approval:
                Describe(builder, approval);
                Decide(builder, interaction, "Approve", "Decline");
                break;
            case OutlineReviewPayload review:
                Describe(builder, review);
                Decide(builder, interaction, "Build the deck", "Decline");
                break;
            case InputPayload input:
                AskFields(builder, interaction, input.Fields);
                break;
            case ChoicePayload choice:
                AskOptions(builder, interaction, choice.Options);
                break;
            default:
                throw new ArgumentException("The interaction is of no known kind.", nameof(interaction));
        }

        return builder.Build(interaction.Id);
    }

    private static void Describe(SurfaceBuilder builder, ApprovalPayload approval)
    {
        builder.Say("summary", approval.Summary);
        List<string> slides = [.. approval.Slides.Select(Describe)];
        if (approval.MoreSlides > 0)
        {
            slides.Add(string.Create(CultureInfo.InvariantCulture, $"{approval.MoreSlides} more"));
        }

        builder.SayLines("slides", slides);
        if (approval.Arguments is { } arguments)
        {
            builder.Say("arguments", "The agent calls " + approval.Tool + " with: " + HostText.ToPlainText(arguments.GetRawText(), MaxArguments), isCaption: true);
        }

        SayExplanation(builder, approval.Explanation);
    }

    private static void Describe(SurfaceBuilder builder, OutlineReviewPayload review)
    {
        if (review.ReplacedSlides > 0)
        {
            builder.Say("replaced", string.Create(CultureInfo.InvariantCulture, $"The new slides replace all slides of the deck ({review.ReplacedSlides})."));
        }

        builder.SayLines("outline", ReportSurfaces.DescribeOutline(review.Outline));
        SayExplanation(builder, review.Explanation);
    }

    private static string Describe(SlideImpact slide)
    {
        string name = slide.Index is { } index ? string.Create(CultureInfo.InvariantCulture, $"Slide {index}") : "New slide";
        return slide.Change == SlideChangeKind.Deleted
            ? name + ": deleted"
            : string.Create(CultureInfo.InvariantCulture, $"{name}: {slide.Created} new, {slide.Changed} changed, {slide.Deleted} deleted");
    }

    // The host stands for the summary, and not for this.
    private static void SayExplanation(SurfaceBuilder builder, string? explanation)
    {
        if (!string.IsNullOrEmpty(explanation))
        {
            builder.Say("explanation", "The agent says: " + explanation, isCaption: true);
        }
    }

    // Two answers are in the data, one for each button. The comment belongs to the second: whoever declines can say what should be different.
    private static void Decide(SurfaceBuilder builder, Interaction interaction, string approve, string decline)
    {
        builder.Keep("approve", new JsonObject { ["approved"] = true });
        builder.Keep("decline", new JsonObject { ["approved"] = false });
        builder.Input("comment", "TextField", "What should be different, if you decline", "/decline/comment")["variant"] = "longText";
        builder.Explain(approve + ", or decline and say what should be different.");
        builder.Buttons(interaction.Id, ("approveButton", approve, "/approve"), ("declineButton", decline, "/decline"));
    }

    private static void AskFields(SurfaceBuilder builder, Interaction interaction, IReadOnlyList<InputField> fields)
    {
        // The names of the fields are letters, digits and underscores, so they need no escape in a pointer. They are names in the answer and in no component.
        const string Answer = "/" + A2uiMessage.Response;
        var response = new JsonObject();
        var labels = new JsonArray();
        var lines = new List<string>();
        for (int i = 0; i < fields.Count; i++)
        {
            InputField field = fields[i];
            string number = i.ToString(CultureInfo.InvariantCulture);
            string id = "field" + number;
            string label = field.Required ? field.Label + " (required)" : field.Label;
            string path = Answer + "/" + field.Name;
            JsonObject bound = SurfaceBuilder.Bind("/fields/" + number + "/label");
            var data = new JsonObject { ["label"] = label };
            switch (field.Type)
            {
                case InputFieldType.Boolean:
                    // An empty box is an answer.
                    response[field.Name] = false;
                    _ = builder.Input(id, "CheckBox", bound, path);
                    break;
                case InputFieldType.Enum:
                    IReadOnlyList<string> values = field.Values ?? [];
                    data["values"] = new JsonArray([.. values.Select(value => (JsonNode)value)]);
                    JsonObject picker = builder.Input(id, "ChoicePicker", bound, path);
                    picker["variant"] = "mutuallyExclusive";
                    picker["options"] = new JsonArray([.. Enumerable.Range(0, values.Count).Select(place => ToOption(number, place))]);
                    label += ": " + string.Join(", ", values);
                    break;
                case InputFieldType.Number or InputFieldType.Integer:
                    builder.Input(id, "TextField", bound, path)["variant"] = "number";
                    break;
                default:
                    _ = builder.Input(id, "TextField", bound, path);
                    break;
            }

            labels.Add((JsonNode)data);
            lines.Add("- " + label);
        }

        builder.Keep("fields", labels);
        builder.Keep(A2uiMessage.Response, response);
        builder.Explain(string.Join('\n', lines));
        builder.Buttons(interaction.Id, ("sendButton", "Send", Answer), ("cancelButton", "Cancel", null));
    }

    private static JsonObject ToOption(string field, int place)
    {
        string number = place.ToString(CultureInfo.InvariantCulture);
        return new JsonObject { ["label"] = SurfaceBuilder.Bind("/fields/" + field + "/values/" + number), ["value"] = OptionPrefix + number };
    }

    private static void AskOptions(SurfaceBuilder builder, Interaction interaction, IReadOnlyList<ChoiceOption> options)
    {
        builder.Keep(
            "options",
            new JsonArray([.. options.Select(option => new JsonObject { ["label"] = option.Label, [A2uiMessage.Response] = new JsonObject { ["choice"] = option.Id } })]));
        builder.Options("choices", "/options", interaction.Id);
        builder.Explain(string.Join('\n', options.Select(option => "- " + option.Label)));
        builder.Buttons(interaction.Id, ("cancelButton", "Cancel", null));
    }
}
