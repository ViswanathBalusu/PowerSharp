// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diffing;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tests.Diff;

/// <summary>Compares the diff of each fixture pair with a committed snapshot and with the published schema (T40.01.07, TR-ENH-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-001")]
[Requirement("FR-ENH-001")]
public sealed class DiffFixtureTests
{
    public static IEnumerable<string> Names => DiffFixtureBuilder.All.Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void TheDiff_IsTheOneOfTheSnapshot_AndFollowsTheSchema(string name)
    {
        string json = DiffFixtureBuilder.All.Single(fixture => fixture.Name == name).Diff().ToJson();

        Assert.IsTrue(AgentSchemas.TryGetText(DeckDiffContract.SchemaName, out string? text));
        using var schema = JsonDocument.Parse(text);
        using var document = JsonDocument.Parse(json);
        Assert.IsTrue(JsonSchemaValidator.Create(schema.RootElement).Validate(document.RootElement).IsValid, json);
        Snapshot.Match(json, name, ".json");
    }
}
