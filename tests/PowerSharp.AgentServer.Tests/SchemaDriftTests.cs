// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentServer.Api;
using PowerSharp.AgentServer.Cli;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-362")]
[Requirement("TR-AGT-015")]
public sealed class SchemaDriftTests
{
    [TestMethod]
    public void CopiesOfTheWebApp_AreThoseOfAFreshExport()
    {
        string directory = Path.Combine(TestRepository.Root, "apps", "web", "src", "lib", "schemas");
        const string Help = "Run the server with '--export-schemas apps/web/src/lib/schemas' and look at what has changed.";
        SortedDictionary<string, string> fresh = ExportSchemasCommand.Create();
        string[] files = [.. Directory.EnumerateFiles(directory, "*" + ExportSchemasCommand.Suffix).Select(file => Path.GetFileName(file)[..^ExportSchemasCommand.Suffix.Length]).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(fresh.Keys, files, Help);
        foreach ((string name, string text) in fresh)
        {
            Assert.AreEqual(text, File.ReadAllText(Path.Combine(directory, name + ExportSchemasCommand.Suffix)), name + ": " + Help);
        }
    }

    [TestMethod]
    public void EveryContractOfTheApi_HasASchema()
    {
        Type[] contracts = [.. typeof(ApiJsonContext).GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType == typeof(JsonSerializableAttribute)).Select(attribute => (Type)attribute.ConstructorArguments[0].Value!)];
        CollectionAssert.AreEquivalent(contracts, ExportSchemasCommand.Contracts.ToArray());
    }

    [TestMethod]
    public void Command_WritesTheFiles()
    {
        using var root = new TestTempDirectory();
        ExportSchemasCommand.Run(root.GetPath("out/schemas"));
        Assert.HasCount(ExportSchemasCommand.Create().Count, Directory.GetFiles(root.GetPath("out/schemas")));
        Assert.DoesNotContain("\r", File.ReadAllText(root.GetPath("out/schemas/workspace.schema.json")));
    }

    [TestMethod]
    public async Task Answers_OfARunningServer_MatchTheSchemas()
    {
        await using TestServer server = await TestServer.StartAsync(EndpointCases.AskScript().CreateClient());
        World world = await World.CreateAsync(server);
        string path = "/api/v1/workspaces/" + world.Workspace;
        long version = await server.VersionAsync(world.Workspace);
        (string Name, JsonElement Json)[] answers =
        [
            ("config", await server.CallAsync(HttpMethod.Get, "/api/v1/config")),
            ("template-list", await server.CallAsync(HttpMethod.Get, "/api/v1/templates")),
            ("workspace-list", await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces")),
            ("workspace", await server.CallAsync(HttpMethod.Get, path)),
            ("agent-ui-state", await server.CallAsync(HttpMethod.Get, path + "/state")),
            ("thread-list", await server.CallAsync(HttpMethod.Get, path + "/threads")),
            ("thread-content", await server.CallAsync(HttpMethod.Get, path + "/threads/" + world.Thread)),
            ("artifact-list", await server.CallAsync(HttpMethod.Get, path + "/artifacts")),
            ("interaction", await server.CallAsync(HttpMethod.Get, path + "/interactions/" + world.Interaction)),
            ("problem", await server.CallAsync(HttpMethod.Get, path + "x", expected: System.Net.HttpStatusCode.NotFound)),
            ("problem", await server.CallAsync(
                HttpMethod.Post, path + "/operations", TestServer.Envelope(version, """{"op":"setText","target":7}"""), System.Net.HttpStatusCode.BadRequest)),
        ];
        SortedDictionary<string, string> schemas = ExportSchemasCommand.Create();
        foreach ((string name, JsonElement json) in answers)
        {
            JsonSchemaValidationResult result = JsonSchemaValidator.Create(JsonElement.Parse(schemas[name])).Validate(json);
            Assert.IsTrue(result.IsValid, name + ": " + string.Join("; ", result.Violations) + "\n" + json.GetRawText());
        }

        // The schemas say something: an object without its members does not match.
        Assert.IsFalse(JsonSchemaValidator.Create(JsonElement.Parse(schemas["interaction"])).Validate(JsonElement.Parse("""{"id":"i"}""")).IsValid);
        Assert.IsFalse(JsonSchemaValidator.Create(JsonElement.Parse(schemas["workspace"])).Validate(JsonElement.Parse("{}")).IsValid);
    }
}
