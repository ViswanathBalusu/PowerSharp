// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Api;

namespace PowerSharp.AgentServer.Cli;

/// <summary>
/// Writes the JSON Schemas of what the server and the web app tell each other (FR-AGT-362): the REST contracts, the shared state, and the questions with their answers. The copies
/// in <c>apps/web/src/lib/schemas</c> are made with it, and a test compares them.
/// </summary>
internal static class ExportSchemasCommand
{
    internal const string Switch = "--export-schemas";
    internal const string Suffix = ".schema.json";

    private static readonly (string Name, JsonTypeInfo Contract)[] s_contracts =
    [
        ("artifact", ApiJsonContext.Default.ArtifactResource),
        ("artifact-list", ApiJsonContext.Default.ArtifactList),
        ("change-list", ApiJsonContext.Default.ChangeListResource),
        ("checkpoint", ApiJsonContext.Default.CheckpointResource),
        ("checkpoint-request", ApiJsonContext.Default.CheckpointRequest),
        ("config", ApiJsonContext.Default.ConfigResource),
        ("create-workspace-request", ApiJsonContext.Default.CreateWorkspaceRequest),
        ("export", ApiJsonContext.Default.ExportResource),
        ("history-request", ApiJsonContext.Default.HistoryRequest),
        ("history-result", ApiJsonContext.Default.HistoryResult),
        ("lint", ApiJsonContext.Default.LintResource),
        ("problem", ApiJsonContext.Default.ProblemDocument),
        ("rename-workspace-request", ApiJsonContext.Default.RenameWorkspaceRequest),
        ("restore-request", ApiJsonContext.Default.RestoreRequest),
        ("slide-diff", ApiJsonContext.Default.SlideDiffResource),
        ("snapshot-list", ApiJsonContext.Default.SnapshotList),
        ("template-list", ApiJsonContext.Default.TemplateList),
        ("thread", ApiJsonContext.Default.ThreadResource),
        ("thread-content", ApiJsonContext.Default.ThreadContent),
        ("thread-list", ApiJsonContext.Default.ThreadList),
        ("upload", ApiJsonContext.Default.UploadResource),
        ("workspace", ApiJsonContext.Default.WorkspaceResource),
        ("workspace-list", ApiJsonContext.Default.WorkspaceList),
    ];

    /// <summary>Gets the contracts of the REST API that have a schema.</summary>
    internal static IEnumerable<Type> Contracts => s_contracts.Select(item => item.Contract.Type);

    /// <summary>Writes a file for each schema into a directory, which is made when it is not there.</summary>
    internal static void Run(string directory)
    {
        _ = Directory.CreateDirectory(directory);
        foreach ((string name, string text) in Create())
        {
            File.WriteAllText(Path.Combine(directory, name + Suffix), text, new UTF8Encoding(false));
        }
    }

    /// <summary>Makes the text of every schema, by its name. It is the same on every machine.</summary>
    internal static SortedDictionary<string, string> Create()
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, JsonTypeInfo contract) in s_contracts)
        {
            result.Add(name, Write(contract.GetJsonSchemaAsNode(new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true, TransformSchemaNode = Complete })));
        }

        foreach ((string name, JsonElement schema) in AgentHostSchemas.GetAll())
        {
            result.Add(name, Write(JsonNode.Parse(schema.GetRawText())!));
        }

        return result;
    }

    // A member that has no value is left out, which the exporter does not know, and a time has a converter of its own.
    private static JsonNode Complete(JsonSchemaExporterContext context, JsonNode node)
    {
        if (context.TypeInfo.Type == typeof(DateTimeOffset))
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

    private static string Write(JsonNode schema)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            schema.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }
}
