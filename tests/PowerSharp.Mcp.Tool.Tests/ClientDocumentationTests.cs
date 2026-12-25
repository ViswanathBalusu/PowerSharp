// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>The examples of docs/mcp/clients.md and docs/mcp/container.md (FR-AIS-142): what they tell the program is what it takes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-142")]
public sealed partial class ClientDocumentationTests
{
    /// <summary>The shape that the settings files of the clients have in common: a list of servers, each a program with arguments or an address.</summary>
    private const string ClientSchema =
        """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "minProperties": 1,
          "maxProperties": 1,
          "properties": { "mcpServers": { "$ref": "#/$defs/servers" }, "servers": { "$ref": "#/$defs/servers" } },
          "additionalProperties": false,
          "$defs": {
            "servers": { "type": "object", "minProperties": 1, "additionalProperties": { "anyOf": [{ "$ref": "#/$defs/program" }, { "$ref": "#/$defs/address" }] } },
            "program": {
              "type": "object",
              "properties": { "type": { "const": "stdio" }, "command": { "type": "string", "minLength": 1 }, "args": { "type": "array", "items": { "type": "string", "minLength": 1 } } },
              "required": ["command", "args"],
              "additionalProperties": false
            },
            "address": {
              "type": "object",
              "properties": { "type": { "const": "http" }, "url": { "type": "string", "minLength": 1 } },
              "required": ["type", "url"],
              "additionalProperties": false
            }
          }
        }
        """;

    [GeneratedRegex(@"^```(?<kind>[^\r\n]*)\r?\n(?<text>.*?)^```\s*$", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Block();

    [TestMethod]
    [DataRow("clients.md", 5, 1)]
    [DataRow("container.md", 1, 1)]
    public void JsonExamples_AreValid(string page, int clients, int configurations)
    {
        string[] client = Blocks(page, "json client");
        string[] configuration = Blocks(page, "json config");
        Assert.HasCount(clients, client);
        Assert.HasCount(configurations, configuration);
        Assert.IsEmpty(Blocks(page, "json"), "Each JSON example says what it is, so that it is checked.");
        foreach (string text in client)
        {
            AssertValid(JsonElement.Parse(ClientSchema), text);
        }

        foreach (string text in configuration)
        {
            AssertValid(ConfigurationFile.Schema(), text);
        }
    }

    [TestMethod]
    [DataRow("clients.md")]
    [DataRow("container.md")]
    public void ClientExamples_StartTheServerOrNameItsDefaultAddress(string page)
    {
        foreach (string text in Blocks(page, "json client"))
        {
            foreach (JsonProperty server in JsonElement.Parse(text).EnumerateObject().First().Value.EnumerateObject())
            {
                if (server.Value.TryGetProperty("url", out JsonElement url))
                {
                    McpHttpOptions http = McpHttpOptions.Default;
                    Assert.AreEqual("http://" + http.Endpoint + http.Path, url.GetString());
                    continue;
                }

                string[] args = [.. server.Value.GetProperty("args").EnumerateArray().Select(static item => item.GetString()!)];
                string command = server.Value.GetProperty("command").GetString()!;
                if (command != "powersharp-mcp")
                {
                    Assert.AreEqual("docker", command);
                    args = args[(Array.LastIndexOf(args, "powersharp-mcp") + 1)..];
                }

                ToolSettings settings = CommandLine.Parse(args).Read(Path.GetTempPath());
                Assert.AreEqual(TransportKind.Stdio, settings.Transport);
                Assert.HasCount(1, settings.AllowedRoots!);
            }
        }
    }

    [TestMethod]
    [DataRow("clients.md")]
    [DataRow("container.md")]
    public void ConfigurationExamples_MakeAServer(string page)
    {
        using var directory = new TestTempDirectory();
        _ = Fixtures.WriteRemoteConfiguration(directory, "password", passwordFile: true);
        File.Move(directory.GetPath("password.txt"), directory.GetPath("certificate-password.txt"));
        File.Move(directory.GetPath("keys.json"), directory.GetPath("issuer-keys.json"));
        string text = Blocks(page, "json config").Single().Replace("\"/decks\"", "\"decks\"", StringComparison.Ordinal);
        string file = directory.WriteAllText("documented.json", text);
        var host = new ToolHost(TextWriter.Null, TextWriter.Null, directory.Path, string.Empty, static _ => null);
        using var server = ToolServer.Create(CommandLine.Parse(["--config", file]).Read(directory.Path), host);
        Assert.IsNotNull(server.Http!.Authorization);
        Assert.IsNotNull(server.Http.Certificate);
        Assert.AreEqual(8931, server.Http.Endpoint.Port);
    }

    [TestMethod]
    [DataRow("clients.md")]
    [DataRow("container.md")]
    public void Options_OnThePage_AreInTheHelp(string page)
    {
        foreach (string line in Blocks(page, "shell").SelectMany(static text => text.Split('\n')).Where(static line => line.TrimStart().StartsWith("powersharp-mcp ", StringComparison.Ordinal)))
        {
            string[] args = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[1..];
            _ = CommandLine.Parse(args);
        }
    }

    private static string[] Blocks(string page, string kind)
    {
        string text = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "mcp", page));
        return [.. Block().Matches(text).Where(block => block.Groups["kind"].Value == kind).Select(static block => block.Groups["text"].Value)];
    }

    internal static string RepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Join(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new InvalidOperationException("The repository was not found.");
    }

    private static void AssertValid(JsonElement schema, string text)
    {
        JsonSchemaValidationResult result = JsonSchemaValidator.Create(schema).Validate(JsonElement.Parse(text));
        Assert.IsTrue(result.IsValid, string.Join("; ", result.Violations) + "\n" + text);
    }
}
