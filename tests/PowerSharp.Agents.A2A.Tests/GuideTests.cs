// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Agents.A2A.Tests;

/// <summary>The guide for those who write a client has the media types and the schemas that the door really uses.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-261")]
public sealed partial class GuideTests
{
    [TestMethod]
    public void Guide_HasTheSchemasOfTheHost()
    {
        string guide = File.ReadAllText(Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "docs", "guides", "agent-protocols.md")).ReplaceLineEndings("\n");
        Assert.Contains("### " + InteractionParts.QuestionType + "\n", guide);
        Assert.Contains("### " + InteractionParts.ResponseType + "\n", guide);
        var shown = SchemaBlock().Matches(guide).ToDictionary(match => match.Groups[1].Value, match => JsonNode.Parse(match.Groups[2].Value)!, StringComparer.Ordinal);
        Assert.IsTrue(shown.Remove("interaction-response"));
        var schemas = AgentHostSchemas.GetAll().Where(schema => !schema.Key.StartsWith("agent-", StringComparison.Ordinal))
            .ToDictionary(schema => schema.Key, schema => JsonNode.Parse(schema.Value.GetRawText())!, StringComparer.Ordinal);

        // The guide says that it leaves the form of an outline out.
        schemas["outline-review-response"]["properties"]!["editedArgs"]!["properties"]!["outline"] = new JsonObject { ["type"] = "object" };
        CollectionAssert.AreEquivalent(schemas.Keys, shown.Keys);
        foreach ((string name, JsonNode schema) in schemas)
        {
            Assert.IsTrue(JsonNode.DeepEquals(schema, shown[name]), name + " is now " + schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    [GeneratedRegex("schema `([a-z-]+)`(?:(?!schema `).)*?\n```json\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex SchemaBlock();
}
