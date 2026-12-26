// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary><c>get_schema</c>: a published schema by its name.</summary>
internal sealed class GetSchemaTool(ToolsetOptions options) : Tool<GetSchemaArguments>(s_definition.Value, options, ToolJsonContext.Default.GetSchemaArguments)
{
    private const string OperationPrefix = "operations/";

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "get_schema",
        "Get schema",
        "Returns a JSON Schema by name, or the list of names without one. Read operations/<name> before you use an operation of apply_operations for the first time. Example: {\"name\":\"operations/setText\"}",
        ToolSchemas.Input("""
            "name": { "type": "string", "maxLength": 200, "description": "Name of the schema, such as deck-outline or operations/addSlide. The name of an operation alone works too." }
            """),
        ToolSchemas.Output(
            """
            "names": { "type": "array", "items": { "type": "string" }, "description": "The names of all schemas, when no name was given." },
            "name": { "type": "string", "description": "The name of the schema." },
            "schema": { "type": "object", "description": "The JSON Schema." }
            """,
            string.Empty),
        ToolAnnotations.Reads));

    private protected override ValueTask<ToolOutcome> RunAsync(GetSchemaArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        var budget = new ResultBudget(Options.MaxResultTokens, Options.Tokens);
        if (arguments.Name is not { } name)
        {
            IReadOnlyList<string> all = [.. AgentSchemas.Names, .. AddedOperations().Select(static operation => OperationPrefix + operation.Name)];
            string names = ToolJson.Write(writer => WriteNames(writer, all));
            return ValueTask.FromResult(new ToolOutcome(budget.Fit(names, TrimmableList.Plain("names"))));
        }

        if (AddedOperations().FirstOrDefault(operation => name == operation.Name || name == OperationPrefix + operation.Name) is { } added)
        {
            string own = ToolJson.Write(new JsonObject { ["name"] = OperationPrefix + added.Name, ["schema"] = JsonNode.Parse(added.GetSchema().GetRawText()) });
            return ValueTask.FromResult(new ToolOutcome(budget.Fit(own)));
        }

        if (!AgentSchemas.Names.Contains(name))
        {
            string operation = OperationPrefix + name;
            name = AgentSchemas.Names.Contains(operation)
                ? operation
                : throw new ToolFailureException(ToolError.Of(PsaCodes.UnknownTarget, "No schema has the name.") with
                {
                    Pointer = "/name",
                    Target = MessageText.Sanitize(name),
                    Expected = ClosestNames(name),
                    Hint = "Call get_schema without a name for the list.",
                });
        }

        _ = AgentSchemas.TryGetText(name, out string? text);
        var root = new JsonObject { ["name"] = name, ["schema"] = JsonNode.Parse(text!) };
        string result = ToolJson.Write(root);
        if (!budget.Fits(result))
        {
            // Only the schema of all operations together is that large, and each of them has a document of its own.
            _ = root.Remove("schema");
            string[] parts = [.. AgentSchemas.Names.Where(static item => item.StartsWith(OperationPrefix, StringComparison.Ordinal))];
            root["names"] = new JsonArray([.. parts.Select(static item => (JsonNode)item)]);
            root["truncated"] = true;
            result = budget.Fit(ToolJson.Write(root), TrimmableList.Plain("names"));
        }

        return ValueTask.FromResult(new ToolOutcome(result));
    }

    // The host can add operations of its own to a session. They are in no published file.
    private IEnumerable<OperationDescriptor> AddedOperations()
    {
        return Session.Options.Operations.Operations.Where(static operation => !AgentSchemas.Names.Contains(OperationPrefix + operation.Name));
    }

    private static string[] ClosestNames(string name)
    {
        int slash = name.LastIndexOf('/');
        return [.. OperationRegistry.Core.GetClosestNames(name[(slash + 1)..]).Select(static item => OperationPrefix + item)];
    }

    private static void WriteNames(Utf8JsonWriter writer, IReadOnlyList<string> names)
    {
        writer.WriteStartArray("names");
        foreach (string item in names)
        {
            writer.WriteStringValue(item);
        }

        writer.WriteEndArray();
    }
}
