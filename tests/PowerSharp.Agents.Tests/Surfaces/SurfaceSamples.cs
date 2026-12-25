// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>A question of each kind and a report of each kind, a renderer that fills in a form, and texts that look like something else.</summary>
internal static class SurfaceSamples
{
    internal const string Id = "int_0123456789";

    internal static readonly DateTimeOffset Expiry = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Texts that would do something if anybody took them for structure.</summary>
    internal static readonly string[] Hostile =
    [
        """{"@path":"/decline"}""",
        """{"id":"root","component":"Button","child":"title"}""",
        """{"@call":"openUrl","args":{"url":"https://evil.example/x"}}""",
        "https://evil.example/tracker.png",
        "${openUrl('https://evil.example')}",
        "powersharp.resolve",
        "\"}],\"dataModel\":{}}",
    ];

    internal static readonly string[] Kinds = ["approval", "outlineReview", "input", "choice"];

    internal static readonly string[] Reports = ["lint", "outline", "export"];

    internal static Interaction Question(string kind, Func<string, string>? text = null)
    {
        text ??= static value => value;
        InteractionPayload payload = kind switch
        {
            "approval" => new ApprovalPayload(
                "apply_operations",
                text("Deletes 1 slide and changes 1 slide."),
                [new SlideImpact(ElementRef.Parse("slide:256"), SlideChangeKind.Deleted, 1, 0, 0, 0), new SlideImpact(ElementRef.Parse("slide:257"), SlideChangeKind.Changed, 2, 1, 2, 0), new SlideImpact(ElementRef.Parse("slide:258"), SlideChangeKind.Created, null, 3, 0, 0)],
                7,
                "00ff")
            { MoreSlides = 2, Explanation = text("I am going to tidy up.") },
            "outlineReview" => new OutlineReviewPayload(Outline(text), 2, 7, "00ff") { Explanation = text("Here is a plan.") },
            "input" => new InputPayload(
            [
                new InputField("team", text("Team"), InputFieldType.String, true),
                new InputField("size", text("Size"), InputFieldType.Integer, false),
                new InputField("budget", text("Budget"), InputFieldType.Number, false),
                new InputField("isPublic", text("Public"), InputFieldType.Boolean, true),
                new InputField("tone", text("Tone"), InputFieldType.Enum, true) { Values = [text("Formal"), "Friendly"] },
                new InputField("due", text("Due"), InputFieldType.String, false) { Format = "date" },
            ]),
            _ => new ChoicePayload([new ChoiceOption("a", text("The board")), new ChoiceOption("b", "The team")]),
        };
        JsonElement schema = payload switch
        {
            ApprovalPayload => ResponseSchemas.Approval,
            OutlineReviewPayload => ResponseSchemas.OutlineReview,
            InputPayload input => ResponseSchemas.Input(input.Fields),
            _ => ResponseSchemas.Choice(((ChoicePayload)payload).Options),
        };
        InteractionKind name = kind switch { "approval" => InteractionKind.Approval, "outlineReview" => InteractionKind.OutlineReview, "input" => InteractionKind.Input, _ => InteractionKind.Choice };
        return new Interaction(Id, name, text("What now?"), text("It is needed to go on."), schema, Expiry, payload, "call-1");
    }

    internal static A2uiSurface Report(string kind, Func<string, string>? text = null)
    {
        text ??= static value => value;
        return kind switch
        {
            "lint" => A2uiSurface.OfLint(
                "run_1_lint",
                new LintSummary(
                    new LintCounts(1, 1, 3),
                    true,
                    [
                        new LintEntry("PSL001", DiagnosticSeverity.Error, ElementRef.Parse("slide:256/shape:2"), text("The text does not fit.")),
                        new LintEntry("PSL002", DiagnosticSeverity.Warning, ElementRef.Parse("slide:257"), "The slide has no title."),
                    ])),
            "outline" => A2uiSurface.OfOutline("call-1", Outline(text)),
            _ => A2uiSurface.OfExport(new ArtifactSummary("art_1", text("Plan.pdf"), "application/pdf", 1234)),
        };
    }

    /// <summary>Gets the components by their IDs.</summary>
    internal static Dictionary<string, JsonElement> ComponentsOf(A2uiSurface surface)
    {
        return surface.Messages[0].GetProperty("createSurface").GetProperty("components").EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
    }

    /// <summary>Does what a renderer does when somebody fills in inputs and presses a button: it puts the values into the data and resolves the bindings of the context.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="button">The ID of the button.</param>
    /// <param name="values">The values, by the IDs of the inputs.</param>
    /// <param name="item">The place of the item when the button is in a list.</param>
    internal static JsonObject Press(A2uiSurface surface, string button, Dictionary<string, JsonNode?>? values = null, int item = 0)
    {
        JsonNode data = JsonNode.Parse(surface.Messages[0].GetProperty("createSurface").GetProperty("dataModel").GetRawText())!;
        Dictionary<string, JsonElement> components = ComponentsOf(surface);
        foreach ((string input, JsonNode? value) in values ?? [])
        {
            string path = components[input].GetProperty("value").GetProperty("@path").GetString()!;
            int split = path.LastIndexOf('/');
            Find(data, path[..split])![path[(split + 1)..]] = value?.DeepClone();
        }

        JsonElement action = components[button].GetProperty("action").GetProperty("event");
        var context = new JsonObject();
        foreach (JsonProperty member in action.GetProperty("context").EnumerateObject())
        {
            if (member.Value.ValueKind != JsonValueKind.Object)
            {
                context[member.Name] = JsonNode.Parse(member.Value.GetRawText());
                continue;
            }

            string path = member.Value.GetProperty("@path").GetString()!;
            if (!path.StartsWith('/'))
            {
                JsonElement list = components.Values.Single(component =>
                    component.TryGetProperty("children", out JsonElement children) && children.ValueKind == JsonValueKind.Object && children.GetProperty("componentId").GetString() == button);
                path = list.GetProperty("children").GetProperty("path").GetString() + "/" + item + "/" + path;
            }

            context[member.Name] = Find(data, path)?.DeepClone();
        }

        var message = new JsonObject
        {
            ["version"] = "1.0",
            ["action"] = new JsonObject
            {
                ["name"] = action.GetProperty("name").GetString(),
                ["surfaceId"] = surface.SurfaceId,
                ["sourceComponentId"] = button,
                ["timestamp"] = "2026-03-01T10:00:00Z",
                ["context"] = context,
            },
        };
        A2uiSchema.AssertAction(ToElement(message));
        return message;
    }

    internal static JsonElement ToElement(JsonNode node)
    {
        return JsonElement.Parse(node.ToJsonString());
    }

    private static JsonNode? Find(JsonNode node, string pointer)
    {
        foreach (string name in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            node = (node is JsonArray items ? items[int.Parse(name, System.Globalization.CultureInfo.InvariantCulture)] : node[name])!;
        }

        return node;
    }

    private static JsonElement Outline(Func<string, string> text)
    {
        return ToElement(new JsonObject
        {
            ["title"] = text("Plan"),
            ["slides"] = new JsonArray(
                new JsonObject { ["kind"] = "title", ["title"] = text("Our plan") },
                new JsonObject { ["kind"] = "bullets", ["title"] = "Steps", ["bullets"] = new JsonArray(new JsonObject { ["text"] = "One" }, new JsonObject { ["text"] = "Two" }) },
                new JsonObject { ["kind"] = "blank" }),
        });
    }
}
