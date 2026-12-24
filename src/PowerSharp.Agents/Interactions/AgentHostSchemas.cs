// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The JSON Schemas of what the host and a front end tell each other (FR-AGT-362): the shared state, the questions to a person and the answers. An application exports them, so
/// that its front end can be checked against the host that it was built for.
/// </summary>
public static class AgentHostSchemas
{
    /// <summary>
    /// Gets the schemas by their names: <c>agent-ui-state</c>, <c>agent-client-state</c>, <c>interaction</c>, <c>approval-response</c>, <c>outline-review-response</c>,
    /// <c>choice-response</c> and <c>input-response</c>.
    /// </summary>
    /// <returns>The schemas in the order of their names. They are the same for each call.</returns>
    /// <remarks>
    /// The last two say what every answer of their kind has. Which options and which fields there are is in <see cref="Interaction.ResponseSchema"/> of the question, and an answer
    /// is checked with that one.
    /// </remarks>
    public static IReadOnlyList<KeyValuePair<string, JsonElement>> GetAll()
    {
        var schemas = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [AgentUiStateJson.StateSchemaName] = Published(AgentUiStateJson.StateSchemaName),
            [AgentUiStateJson.ClientSchemaName] = Published(AgentUiStateJson.ClientSchemaName),
            ["interaction"] = JsonElement.Parse(CreateInteraction().ToJsonString()),
            ["approval-response"] = ResponseSchemas.Approval,
            ["outline-review-response"] = ResponseSchemas.OutlineReview,
            ["choice-response"] = JsonElement.Parse(
                """{"type":"object","properties":{"choice":{"type":"string","description":"The ID of an option."}},"required":["choice"],"additionalProperties":false}"""),
            ["input-response"] = JsonElement.Parse(
                """{"type":"object","description":"A member for each field, by its name.","additionalProperties":{"type":["string","number","integer","boolean"]}}"""),
        };
        return [.. schemas];
    }

    private static JsonElement Published(string name)
    {
        return JsonElement.Parse(ToolSchemas.Document(name).ToJsonString());
    }

    private static JsonNode CreateInteraction()
    {
        return InteractionJson.SchemaContract.GetJsonSchemaAsNode(new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true, TransformSchemaNode = Complete });
    }

    // The exporter knows neither the types with a converter of their own nor that a member without a value can be left out.
    private static JsonNode Complete(JsonSchemaExporterContext context, JsonNode node)
    {
        Type type = Nullable.GetUnderlyingType(context.TypeInfo.Type) ?? context.TypeInfo.Type;
        if (type == typeof(ElementRef))
        {
            return new JsonObject { ["type"] = "string", ["description"] = "The ref of an element, such as slide:256/shape:2." };
        }

        if (type == typeof(DateTimeOffset))
        {
            return new JsonObject { ["type"] = "string", ["format"] = "date-time" };
        }

        if (node is JsonObject schema && schema["required"] is JsonArray required && context.TypeInfo.Kind == JsonTypeInfoKind.Object)
        {
            string[] optional = [.. context.TypeInfo.Properties.Where(member => member.IsGetNullable).Select(member => member.Name)];
            JsonNode?[] rest = [.. required.Where(name => !optional.Contains(name!.GetValue<string>(), StringComparer.Ordinal)).Select(name => name!.DeepClone())];
            schema["required"] = new JsonArray(rest);
        }

        return node;
    }
}
