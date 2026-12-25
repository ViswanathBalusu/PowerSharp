// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Ai;
using PowerSharp.Mcp.Server;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Server;

/// <summary>The defaults that the session tools publish are those that they use; the tools of <c>PowerSharp.Ai</c> are checked there.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-101")]
public sealed class SessionToolSchemaTests
{
    [TestMethod]
    public async Task SessionTools_DefaultsOfTheSchemas_AreThoseOfTheContracts()
    {
        (string Tool, JsonTypeInfo Contract)[] contracts =
        [
            ("open_presentation", SessionToolJsonContext.Default.OpenArguments), ("create_presentation", SessionToolJsonContext.Default.CreateArguments),
            ("save_presentation", SessionToolJsonContext.Default.SaveArguments), ("close_presentation", SessionToolJsonContext.Default.CloseArguments),
            ("list_open_presentations", SessionToolJsonContext.Default.NoArguments),
        ];
        await using var client = TestClient.Create();
        JsonElement[] tools = [.. (await client.RequestAsync("tools/list")).GetProperty("tools").EnumerateArray()];
        using var session = new PresentationSession();
        CollectionAssert.AreEquivalent(
            PowerSharpTools.Create(EnhancementMcpTools.Include(new ToolsetOptions { Session = session })).Select(static tool => tool.Name).Concat(contracts.Select(static item => item.Tool)).Append("export_presentation").ToArray(),
            tools.Select(static tool => tool.GetProperty("name").GetString()).ToArray(),
            "Every tool of the server has a test of its defaults.");

        foreach ((string name, JsonTypeInfo contract) in contracts)
        {
            // Only the required members: the rest must come from the contract.
            string required = string.Join(',', contract.Properties.Where(static member => member.IsRequired).Select(static member => "\"" + member.Name + "\":\"x\""));
            object value = JsonSerializer.Deserialize("{" + required + "}", contract)!;
            JsonElement schema = tools.Single(tool => tool.GetProperty("name").ValueEquals(name)).GetProperty("inputSchema");
            foreach (JsonProperty member in schema.GetProperty("properties").EnumerateObject())
            {
                JsonPropertyInfo property = contract.Properties.Single(item => item.Name == member.Name);
                object? actual = property.Get!(value);
                if (member.Value.TryGetProperty("default", out JsonElement expected))
                {
                    Assert.AreEqual(expected.ToString(), Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture), true, name + "." + member.Name);
                }
                else
                {
                    Assert.IsTrue(actual is null || property.IsRequired, name + "." + member.Name + " has a default that its schema hides.");
                }
            }
        }
    }
}
