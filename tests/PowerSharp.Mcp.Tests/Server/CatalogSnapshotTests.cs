// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

/// <summary>
/// docs/mcp/tool-catalog.md is the snapshot: it has every name, title, description and argument that a client sees. A renamed or removed tool is a
/// breaking change (FR-AIS-119). Set POWERSHARP_UPDATE_CATALOG to 1 to write the document again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-119")]
public sealed class CatalogSnapshotTests
{
    [TestMethod]
    public async Task Catalog_OfTheServer_IsTheDocumentedOne()
    {
        string path = Path.Join(RepositoryRoot(), "docs", "mcp", "tool-catalog.md");
        string actual = await WriteAsync();
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_CATALOG") == "1")
        {
            await File.WriteAllTextAsync(path, actual);
        }

        Assert.AreEqual((await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n"), actual, "The catalog changed. When that is wanted, write docs/mcp/tool-catalog.md again.");
    }

    [TestMethod]
    public async Task Descriptions_OfTools_AreShortAndTheirExamplesFitTheSchemas()
    {
        using ScriptedChatClient model = new ChatScript().CreateClient();
        await using var client = TestClient.Create(WithModel(model));
        foreach (JsonElement tool in (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray())
        {
            string name = tool.GetProperty("name").GetString()!;
            string description = tool.GetProperty("description").GetString()!;
            Assert.IsLessThanOrEqualTo(400, description.Length, name);
            int example = description.IndexOf("Example: ", StringComparison.Ordinal);
            Assert.IsGreaterThan(0, example, name);
            Schemas.AssertValid(tool.GetProperty("inputSchema"), JsonElement.Parse(description[(example + 9)..]), name);
        }
    }

    // With a model, so that the tools that need one are in the catalog, too.
    private static PowerSharpMcpServerOptions WithModel(ScriptedChatClient model)
    {
        return new PowerSharpMcpServerOptions { Model = new McpModelOptions { Client = model, AcceptsImages = true } };
    }

    private static async Task<string> WriteAsync()
    {
        using ScriptedChatClient model = new ChatScript().CreateClient();
        await using var client = TestClient.Create(WithModel(model));
        var text = new StringBuilder();
        _ = text.Append("# Tools, resources and prompts of the MCP server\n\nWritten by `CatalogSnapshotTests` from the running server; do not change it by hand. The names are part of the public contract (FR-AIS-119).\n\n");
        _ = text.Append("## Instructions\n\n").Append((await client.RequestAsync("server/discover")).GetProperty("instructions").GetString()).Append("\n\n## Tools\n");
        foreach (JsonElement tool in (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray())
        {
            JsonElement hints = tool.GetProperty("annotations");
            _ = text.Append("\n### `").Append(tool.GetProperty("name").GetString()).Append("`: ").Append(tool.GetProperty("title").GetString()).Append("\n\n")
                .Append(tool.GetProperty("description").GetString()).Append("\n\n")
                .Append(PowerSharp.Ai.FeatureTools.Names.Contains(tool.GetProperty("name").GetString(), StringComparer.Ordinal) ? "Listed only when the host has configured a model. " : string.Empty)
                .Append("Read-only: ").Append(YesNo(hints, "readOnlyHint")).Append(". Destructive: ").Append(YesNo(hints, "destructiveHint")).Append(". Idempotent: ").Append(YesNo(hints, "idempotentHint")).Append(".\n");
            JsonElement schema = tool.GetProperty("inputSchema");
            string?[] required = schema.TryGetProperty("required", out JsonElement names) ? [.. names.EnumerateArray().Select(static item => item.GetString())] : [];
            if (schema.GetProperty("properties").EnumerateObject().Any())
            {
                _ = text.Append("\n| Argument | Needed | Meaning |\n|---|---|---|\n");
            }

            foreach (JsonProperty property in schema.GetProperty("properties").EnumerateObject())
            {
                string meaning = property.Value.TryGetProperty("description", out JsonElement description) ? description.GetString()! : string.Empty;
                _ = text.Append("| `").Append(property.Name).Append("` | ").Append(required.Contains(property.Name) ? "yes" : "no").Append(" | ")
                    .Append(meaning.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ")).Append(" |\n");
            }
        }

        _ = text.Append("\n## Resource templates\n\n| URI template | Title | Media type | Description |\n|---|---|---|---|\n");
        foreach (JsonElement item in (await client.RequestAsync("resources/templates/list")).GetProperty("resourceTemplates").EnumerateArray())
        {
            _ = text.Append("| `").Append(item.GetProperty("uriTemplate").GetString()).Append("` | ").Append(item.GetProperty("title").GetString()).Append(" | ")
                .Append(item.GetProperty("mimeType").GetString()).Append(" | ").Append(item.GetProperty("description").GetString()).Append(" |\n");
        }

        _ = text.Append("\n## Prompts\n");
        foreach (JsonElement prompt in (await client.RequestAsync("prompts/list")).GetProperty("prompts").EnumerateArray())
        {
            _ = text.Append("\n### `").Append(prompt.GetProperty("name").GetString()).Append("`: ").Append(prompt.GetProperty("title").GetString()).Append("\n\n")
                .Append(prompt.GetProperty("description").GetString()).Append("\n\n| Argument | Needed | Meaning |\n|---|---|---|\n");
            foreach (JsonElement argument in prompt.GetProperty("arguments").EnumerateArray())
            {
                _ = text.Append("| `").Append(argument.GetProperty("name").GetString()).Append("` | ").Append(YesNo(argument, "required")).Append(" | ")
                    .Append(argument.GetProperty("description").GetString()).Append(" |\n");
            }
        }

        return text.ToString();
    }

    private static string YesNo(JsonElement item, string name)
    {
        return item.TryGetProperty(name, out JsonElement value) && value.GetBoolean() ? "yes" : "no";
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Join(folder.FullName, "PowerSharp.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository was not found.");
    }
}
