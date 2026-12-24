// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai;

/// <summary>What a tool says about itself. The texts are part of the contract (FR-AIS-119): a snapshot test of the MCP server freezes them.</summary>
internal sealed class ToolDefinition
{
    private readonly Lazy<JsonSchemaValidator> _validator;

    internal ToolDefinition(string name, string title, string description, JsonElement inputSchema, JsonElement outputSchema, ToolAnnotations annotations)
    {
        Name = name;
        Title = title;
        Description = description;
        InputSchema = inputSchema;
        OutputSchema = outputSchema;
        Annotations = annotations;
        _validator = new(() => JsonSchemaValidator.Create(InputSchema));
    }

    internal string Name { get; }

    internal string Title { get; }

    internal string Description { get; }

    internal JsonElement InputSchema { get; }

    internal JsonElement OutputSchema { get; }

    internal ToolAnnotations Annotations { get; }

    internal JsonSchemaValidator Validator => _validator.Value;
}

/// <summary>Makes the schemas of the tools: arguments written here, results from the published schemas of spec 38 section 11.</summary>
internal static class ToolSchemas
{
    internal const string DeckProperty = """
        "deck": { "type": "string", "description": "Handle of the deck, such as deck-0123456789abcdef0123456789abcdef. May be left out when exactly one deck is open." }
        """;

    private const string BudgetProperties = """
        "truncated": { "type": "boolean", "description": "true when the size budget left something out." },
        "omitted": {
          "type": "object",
          "description": "What the size budget left out: how much, and where to read on.",
          "properties": {
            "count": { "type": "integer", "minimum": 1 },
            "refs": { "type": "array", "items": { "type": "string" }, "description": "Refs of the first left out parts." }
          },
          "required": ["count"]
        }
        """;

    /// <summary>The schema of the arguments of a tool: an object that takes nothing but the given properties.</summary>
    internal static JsonElement Input(string properties, string required = "")
    {
        return JsonElement.Parse("{\"type\":\"object\",\"properties\":{" + properties + "},\"required\":[" + required + "],\"additionalProperties\":false}");
    }

    /// <summary>The schema of a result that only a tool has.</summary>
    internal static JsonElement Output(string properties, string required)
    {
        return JsonElement.Parse("{\"type\":\"object\",\"properties\":{" + properties + "," + BudgetProperties + "},\"required\":[" + required + "]}");
    }

    /// <summary>A published schema with the members that a tool adds to the root of the document.</summary>
    internal static JsonElement Published(string name, string properties = "", string[]? required = null)
    {
        JsonObject schema = Document(name);
        JsonObject members = schema["properties"]!.AsObject();
        foreach ((string key, JsonNode? value) in JsonNode.Parse("{" + (properties.Length == 0 ? string.Empty : properties + ",") + BudgetProperties + "}")!.AsObject())
        {
            members[key] = value!.DeepClone();
        }

        foreach (string item in required ?? [])
        {
            schema["required"]!.AsArray().Add((JsonNode)item);
        }

        return JsonElement.Parse(schema.ToJsonString());
    }

    /// <summary>A published schema as a part for another document. It does not go by the identity of the published one, because its user changes it.</summary>
    internal static JsonObject Document(string name)
    {
        if (!AgentSchemas.TryGetText(name, out string? text))
        {
            throw new InvalidOperationException("The schema '" + name + "' is not part of the library.");
        }

        JsonObject schema = JsonNode.Parse(text)!.AsObject();
        _ = schema.Remove("$id");
        _ = schema.Remove("$schema");
        return schema;
    }
}
