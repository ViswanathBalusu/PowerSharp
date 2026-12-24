// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The JSON Schemas of the answers (SR-AGT-011). They are flat, so that every front end can make a form of them; only the outline of a review is not (FR-AGT-130). None of them
/// takes a member that it does not name: an approval cannot carry other arguments (FR-AGT-137).
/// </summary>
internal static class ResponseSchemas
{
    /// <summary>The most characters of a comment.</summary>
    internal const int MaxCommentLength = 2_000;

    /// <summary>The most characters of the text of a field.</summary>
    internal const int MaxTextLength = 10_000;

    private const string OutlinePointer = "#/properties/editedArgs/properties/outline";

    private static readonly Lazy<JsonElement> s_outlineReview = new(CreateOutlineReview);

    internal static JsonElement Approval { get; } = ToElement(Decision());

    internal static JsonElement OutlineReview => s_outlineReview.Value;

    internal static JsonElement Choice(IEnumerable<ChoiceOption> options)
    {
        var ids = new JsonArray();
        foreach (ChoiceOption option in options)
        {
            ids.Add((JsonNode)option.Id);
        }

        return ToElement(Object(new JsonObject { ["choice"] = new JsonObject { ["type"] = "string", ["enum"] = ids } }, "choice"));
    }

    internal static JsonElement Input(IEnumerable<InputField> fields)
    {
        var properties = new JsonObject();
        var required = new List<string>();
        foreach (InputField field in fields)
        {
            var member = new JsonObject { ["type"] = field.Type == InputFieldType.Enum ? "string" : StateNames.Of(field.Type), ["title"] = field.Label };
            if (field.Values is { } values)
            {
                var items = new JsonArray();
                foreach (string value in values)
                {
                    items.Add((JsonNode)value);
                }

                member["enum"] = items;
            }
            else if (field.Type == InputFieldType.String)
            {
                member["maxLength"] = MaxTextLength;
                if (field.Format is { } format)
                {
                    member["format"] = format;
                }
            }

            properties[field.Name] = member;
            if (field.Required)
            {
                required.Add(field.Name);
            }
        }

        return ToElement(Object(properties, [.. required]));
    }

    private static JsonObject Decision()
    {
        return Object(
            new JsonObject
            {
                ["approved"] = new JsonObject { ["type"] = "boolean" },
                ["comment"] = new JsonObject { ["type"] = "string", ["maxLength"] = MaxCommentLength },
            },
            "approved");
    }

    private static JsonElement CreateOutlineReview()
    {
        JsonObject outline = ToolSchemas.Document("deck-outline");
        MoveRefs(outline);
        JsonObject schema = Decision();
        schema["properties"]!["editedArgs"] = Object(new JsonObject { ["outline"] = outline }, "outline");
        return ToElement(schema);
    }

    // A pointer of the published schema begins at its root, which is further down here.
    private static void MoveRefs(JsonNode? node)
    {
        if (node is JsonObject members)
        {
            if (members["$ref"] is JsonValue value && value.TryGetValue(out string? pointer) && pointer.StartsWith('#'))
            {
                members["$ref"] = OutlinePointer + pointer[1..];
            }

            foreach ((_, JsonNode? member) in members)
            {
                MoveRefs(member);
            }
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
            {
                MoveRefs(item);
            }
        }
    }

    private static JsonObject Object(JsonObject properties, params string[] required)
    {
        var names = new JsonArray();
        foreach (string name in required)
        {
            names.Add((JsonNode)name);
        }

        return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = names, ["additionalProperties"] = false };
    }

    private static JsonElement ToElement(JsonObject schema)
    {
        return JsonElement.Parse(schema.ToJsonString());
    }
}
